using System.Text.Json;
using SimDash.Themes;

namespace SimDash.Tests;

/// <summary>
/// Lo nuevo de los temas: el porqué sin idioma (ThemeWhy) que el móvil traduce, y los campos opcionales
/// "reloj", "luces.parpadeoMs" y "luces.porZonas", que no pueden romper los temas que ya tiene la gente.
/// </summary>
public class ThemeLookTests
{
    private static readonly ThemeResolver Resolver = new(ThemeCatalogTests.Builtin());

    [Fact]
    public void The_reason_is_sent_as_a_code_with_its_pieces()
    {
        var car = Resolver.Resolve("nohesi_car_042", new CarUiInfo("Honda", "Honda Civic Type R (FK8)"));
        Assert.Equal(new ThemeWhy(ThemeWhy.CarCode, "Civic Type R", "Honda", ThemeWhy.FromUi, "nohesi_car_042"), car.Why);

        var brand = Resolver.Resolve("ks_toyota_ae86", null);
        Assert.Equal(ThemeWhy.BrandCode, brand.Why.Code);
        Assert.Equal(ThemeWhy.FromId, brand.Why.From);
        Assert.Equal("Toyota", brand.Why.Brand);

        Assert.Equal(ThemeWhy.UnknownBrandCode, Resolver.Resolve("ks_lexus_lfa", new CarUiInfo("Lexus", null)).Why.Code);
        Assert.Equal(ThemeWhy.NoBrandCode, Resolver.Resolve("tatuusfa1", null).Why.Code);
        Assert.Equal(ThemeWhy.NoCarCode, Resolver.Resolve("", null).Why.Code);
    }

    [Fact]
    public void Manual_and_pinned_keep_the_automatic_reason_for_the_explanation()
    {
        var pinned = Resolver.Resolve("ks_toyota_supra_mkiv", null, pinnedId: "ferrari");
        Assert.Equal(ThemeWhy.PinnedCode, pinned.Why.Code);
        Assert.Equal(ThemeWhy.CarCode, pinned.AutoWhy.Code);
        var manual = Resolver.Resolve("ks_toyota_supra_mkiv", null, pinnedId: "ferrari", manualId: "bmw_m");
        Assert.Equal(ThemeWhy.ManualCode, manual.Why.Code);
        Assert.Equal("Supra MKIV", manual.AutoWhy.Car);
    }

    [Fact]
    public void The_spanish_text_for_the_console_is_the_same_as_before()
    {
        Assert.Equal("Coche reconocido: Supra MKIV (marca Toyota, según ui_car.json).",
            new ThemeWhy(ThemeWhy.CarCode, "Supra MKIV", "Toyota", ThemeWhy.FromUi, "x").Spanish());
        Assert.Equal("Marca Toyota (deducida del id «ks_toyota_ae86»).",
            Resolver.Resolve("ks_toyota_ae86", null).Detail);
        Assert.Equal("No reconozco la marca de «tatuusfa1».", Resolver.Resolve("tatuusfa1", null).Detail);
        Assert.Equal("Dura hasta que cambies de coche.", Resolver.Resolve("x", null, manualId: "bmw").Detail);
    }

    [Fact]
    public void The_reason_goes_to_the_phone_without_empty_fields()
    {
        var wire = ThemeService.WhyWire(new ThemeWhy(ThemeWhy.BrandCode, null, "Toyota", ThemeWhy.FromId, "ks_toyota_ae86"));
        Assert.Equal(["brand", "carId", "code", "from"], wire.Keys.Order());
        Assert.Equal("brand", wire["code"]);
    }

    [Fact]
    public void An_old_theme_without_the_new_fields_still_loads_and_keeps_its_wire_format()
    {
        // Un tema como los de antes, tal cual lo puede tener alguien en simdash-temas.
        const string old = """
            { "id": "mio", "nombre": "Mío", "tipo": "marca", "marca": "mio", "alias": ["mio"],
              "luces": { "zonas": [{ "color": "#ff0000", "n": 10 }], "cambio": "#ffffff", "forma": "pastilla" },
              "variables": { "--accent": "#ff0000", "--panel-radius": "16px", "--app-bg": "radial-gradient(circle, #111, #000)" } }
            """;
        var list = new List<ThemeDef>();
        var warnings = new List<string>();
        ThemeCatalog.Add(list, old, "mio.json", warnings);
        Assert.Empty(warnings);
        var t = Assert.Single(list);
        Assert.Null(t.Gauge);
        Assert.Null(t.Leds.BlinkMs);
        Assert.Null(t.Leds.ByZone);

        var all = ThemeCatalogTests.Builtin().All.Append(t);
        using var doc = JsonDocument.Parse(new ThemeCatalog(all).ToWire());
        var mio = doc.RootElement.GetProperty("lista").EnumerateArray().Single(x => x.GetProperty("id").GetString() == "mio");
        Assert.False(mio.TryGetProperty("reloj", out _)); // sin reloj = esfera en el móvil, como antes
        Assert.False(mio.GetProperty("luces").TryGetProperty("parpadeoMs", out _));
    }

    [Theory]
    [InlineData("\"reloj\": \"barra\",", null)]
    [InlineData("\"reloj\": \"esfera\",", null)]
    [InlineData("\"reloj\": \"digital\",", "reloj")]
    [InlineData("\"luces\": { \"parpadeoMs\": 0 },", null)]
    [InlineData("\"luces\": { \"parpadeoMs\": 1001 },", "parpadeoMs")]
    [InlineData("\"luces\": { \"parpadeoMs\": -5 },", "parpadeoMs")]
    [InlineData("\"luces\": { \"porZonas\": true, \"zonas\": [{ \"color\": \"#fff\", \"n\": 4 }] },", null)]
    public void New_optional_fields_are_validated(string field, string? error)
    {
        var json = $$"""{ "id": "t", "nombre": "T", "tipo": "marca", "marca": "t", "alias": ["t"], {{field}} "variables": {} }""";
        var list = new List<ThemeDef>();
        var warnings = new List<string>();
        ThemeCatalog.Add(list, json, "t.json", warnings);
        if (error is null)
        {
            Assert.Empty(warnings);
            Assert.Single(list);
        }
        else
        {
            Assert.Contains(error, Assert.Single(warnings));
            Assert.Empty(list);
        }
    }

    [Fact]
    public void Builtin_themes_use_the_new_look()
    {
        var c = ThemeCatalogTests.Builtin();
        Assert.All(c.All, t => Assert.Contains(t.Gauge, ThemeCatalog.Gauges));
        Assert.Equal("barra", c.Default.Gauge);
        Assert.Equal("esfera", c.Find("ferrari")!.Gauge); // el cuentavueltas amarillo central
        // Porsche GT3: luces amarillas a los dos lados que parpadean en azul.
        var porsche = c.Find("porsche")!;
        Assert.Equal("centro", porsche.Leds.Order);
        Assert.Equal("#2f6bff", porsche.Leds.Shift);
        // Sin logos: el distintivo es texto corto.
        Assert.All(c.All.Where(t => t.Badge is not null), t => Assert.Matches("^[A-Z0-9 ]{1,12}$", t.Badge!));
        // Ningún tema de los incluidos usa variables que el CSS no conoce.
        var root = I18nTests.WebFile("app.css");
        Assert.All(c.All.SelectMany(t => t.Vars.Keys).Distinct(), k => Assert.Contains($"  {k}:", root));
    }
}
