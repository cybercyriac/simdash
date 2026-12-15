using System.Text.Json;
using System.Text.RegularExpressions;
using SimDash.Themes;
using SimDash.Web;

namespace SimDash.Tests;

/// <summary>
/// Idiomas: los cuatro diccionarios de la web (web/lang/*.json, embebidos en el exe) tienen las mismas claves y los
/// mismos huecos {…}; todo lo que el PC manda con código (avisos, porqués de los temas) tiene texto; los nombres de
/// fábrica de las acciones se reconocen; y la elección de idioma de las páginas del PC cae en inglés si hace falta.
/// La elección de idioma del móvil (web/i18n.js) se prueba con node: tools/i18n.test.mjs.
/// </summary>
public partial class I18nTests
{
    private static readonly string[] Langs = ["en", "es", "de", "fr"];

    /// <summary>Un fichero de la web tal cual va dentro del exe (en Windows el recurso se llama «web/lang\en.json»).</summary>
    internal static Stream Resource(string path)
    {
        var asm = typeof(SimDashConfig).Assembly;
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.Replace('\\', '/') == path)
            ?? throw new InvalidOperationException($"falta {path} en el exe");
        return asm.GetManifestResourceStream(name)!;
    }

    internal static Dictionary<string, string> Dict(string lang)
    {
        using var s = Resource($"web/lang/{lang}.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(s)!;
    }

    internal static string WebFile(string name)
    {
        using var s = Resource($"web/{name}");
        return new StreamReader(s).ReadToEnd();
    }

    private static SortedSet<string> Placeholders(string text) => new(PlaceholderRe().Matches(text).Select(m => m.Value));

    [Fact]
    public void Every_language_has_the_same_keys_and_placeholders_as_english()
    {
        var en = Dict("en");
        Assert.True(en.Count > 100);
        foreach (var lang in Langs.Skip(1))
        {
            var d = Dict(lang);
            Assert.Equal(en.Keys.Order(), d.Keys.Order());
            foreach (var (key, text) in en)
            {
                Assert.False(string.IsNullOrWhiteSpace(d[key]), $"{lang}: «{key}» vacío");
                Assert.True(Placeholders(text).SetEquals(Placeholders(d[key])), $"{lang}: «{key}» no tiene los mismos huecos que en inglés");
            }
        }
    }

    [Fact]
    public void Every_built_in_action_has_a_translated_name()
    {
        foreach (var lang in Langs)
        {
            var d = Dict(lang);
            foreach (var a in SimDashConfig.DefaultActions().Concat(SimDashConfig.DefaultForzaActions())) Assert.True(d.ContainsKey($"action.{a.Id}"), $"{lang}: falta action.{a.Id}");
        }
        // En español, el nombre traducido es el mismo de simdash.json: quien tenga el móvil en español ve lo de siempre.
        var es = Dict("es");
        foreach (var a in SimDashConfig.DefaultActions().Concat(SimDashConfig.DefaultForzaActions())) Assert.Equal(a.Name, es[$"action.{a.Id}"]);
    }

    [Theory]
    [InlineData("luces", "Luces", true)]
    [InlineData("luces", " Luces ", true)]
    [InlineData("luces", "Faros", false)] // cambiado por el usuario: se respeta
    [InlineData("limpias_menos", "Limpias −", true)]
    [InlineData("extra_b", "Extra B", false)] // acción añadida por el usuario
    [InlineData("rafagas", "Luces", false)]
    public void Default_action_names_are_recognised_by_id(string id, string name, bool builtin) =>
        Assert.Equal(builtin, SimDashConfig.IsDefaultName(id, name));

    [Fact]
    public void Codes_sent_by_the_pc_all_have_texts()
    {
        var en = Dict("en");
        string[] whyCodes = [ThemeWhy.ManualCode, ThemeWhy.PinnedCode, ThemeWhy.NoCarCode, ThemeWhy.CarCode, ThemeWhy.BrandCode, ThemeWhy.UnknownBrandCode, ThemeWhy.NoBrandCode, ThemeWhy.ForzaCode];
        foreach (var c in whyCodes) Assert.Contains($"why.{c}", en.Keys);
        foreach (var f in new[] { ThemeWhy.FromUi, ThemeWhy.FromId }) Assert.Contains($"from.{f}", en.Keys);
        foreach (var r in new[] { ThemeResolver.Manual, ThemeResolver.Pinned, ThemeResolver.Car, ThemeResolver.Brand, ThemeResolver.Default }) Assert.Contains($"reason.{r}", en.Keys);
        foreach (var k in new[] { ThemeDef.KindDefault, ThemeDef.KindBrand, ThemeDef.KindCar }) Assert.Contains($"kind.{k}", en.Keys);
        foreach (var n in new[] { "musicUnavailable", "themesUnavailable", "noKey", "unknownAction", "noTheme", "noCarToPin" }) Assert.Contains($"notice.{n}", en.Keys);
    }

    [Fact]
    public void Every_key_used_by_the_page_exists_in_english()
    {
        var en = Dict("en");
        var html = WebFile("index.html");
        var js = WebFile("app.js");
        var used = new SortedSet<string>();
        foreach (Match m in HtmlKeyRe().Matches(html)) used.Add(m.Groups[1].Value);
        foreach (Match m in JsKeyRe().Matches(js)) used.Add(m.Groups[1].Value);
        Assert.NotEmpty(used);
        Assert.All(used, k => Assert.True(en.ContainsKey(k), $"falta «{k}» en lang/en.json"));
    }

    [Fact]
    public void Notices_carry_a_code_and_the_spanish_text_for_old_pages()
    {
        using var doc = JsonDocument.Parse(ClientHub.Notice("«vacia» no tiene tecla en simdash.json", "noKey", "vacia"));
        var r = doc.RootElement;
        Assert.Equal("aviso", r.GetProperty("t").GetString());
        Assert.Equal("noKey", r.GetProperty("code").GetString());
        Assert.Equal("vacia", r.GetProperty("args").GetProperty("id").GetString());
        Assert.Contains("simdash.json", r.GetProperty("msg").GetString());
    }

    [Theory]
    [InlineData(null, "en")]
    [InlineData("", "en")]
    [InlineData("it-IT,it;q=0.9", "en")]
    [InlineData("de-AT,de;q=0.9,en;q=0.5", "de")]
    [InlineData("es-ES", "es")]
    [InlineData("pt-BR,fr;q=0.8,es;q=0.6", "fr")]
    [InlineData("en;q=0.3,es;q=0.9", "es")]
    [InlineData("FR_ca", "fr")]
    [InlineData("de;q=0,es", "es")]
    public void Pc_pages_pick_the_browser_language_or_english(string? header, string expected) =>
        Assert.Equal(expected, UiLanguage.Pick(header));

    [Fact]
    public void Qr_page_is_translated_and_escapes_the_url()
    {
        var de = QrPage.Html("http://192.168.1.5:8080/", "<svg></svg>", "de-DE");
        Assert.Contains("lang=\"de\"", de);
        Assert.Contains("Handy", de);
        var en = QrPage.Html("http://x/?a=<b>", "<svg></svg>", null);
        Assert.Contains("lang=\"en\"", en);
        Assert.Contains("&lt;b&gt;", en);
        Assert.DoesNotContain("a=<b>", en);
    }

    [GeneratedRegex(@"\{\w+\}")]
    private static partial Regex PlaceholderRe();

    [GeneratedRegex(@"(?:data-i18n(?:-aria|-title)?|data-tab)=""([\w.]+)""")]
    private static partial Regex HtmlKeyRe();

    [GeneratedRegex(@"\btr\('([\w.]+)'")]
    private static partial Regex JsKeyRe();
}
