using System.Text.Json;
using SimDash.Input;
using SimDash.Web;

namespace SimDash.Tests;

/// <summary>
/// Grupos y tamaños de los botones (los layouts de volante del móvil): de fábrica para AC y Forza, cambiables en
/// simdash.json con "grupo" y "tamano", y sin tocar el fichero de quien no los tenga. El reparto en pantalla se prueba
/// con node: tools/botonera.test.mjs.
/// </summary>
public class ButtonLayoutTests
{
    private static readonly string[] ForzaMenu = ["menu_esc", "menu_espacio", "menu_arriba", "menu_abajo", "menu_izq", "menu_der", "activar", "opcion_1", "opcion_2", "opcion_3", "opcion_4", "mapa"];

    [Fact]
    public void Every_stock_action_has_a_known_group()
    {
        foreach (var a in SimDashConfig.DefaultActions().Concat(SimDashConfig.DefaultForzaActions()))
            Assert.Contains(a.Group, SimDashConfig.KnownGroups);
    }

    [Fact]
    public void Forza_stock_groups_split_menu_and_car()
    {
        var byId = SimDashConfig.DefaultForzaActions().ToDictionary(a => a.Id, a => a.Group);
        foreach (var id in ForzaMenu) Assert.Equal("menu", byId[id]);
        foreach (var id in new[] { "claxon", "rebobinar", "freno_mano" }) Assert.Equal("coche", byId[id]);
        foreach (var id in new[] { "camara", "mirar_atras", "mirar_izq", "mirar_der" }) Assert.Equal("vista", byId[id]);
        foreach (var id in new[] { "personalizado_1", "personalizado_2", "personalizado_3" }) Assert.Equal("personalizado", byId[id]);
        Assert.Equal(ForzaMenu.Order(), byId.Where(kv => kv.Value == "menu").Select(kv => kv.Key).Order());
    }

    [Fact]
    public void Ac_stock_groups_put_lights_and_indicators_in_the_car_zone()
    {
        var byId = SimDashConfig.DefaultActions().ToDictionary(a => a.Id, a => a.Group);
        foreach (var id in new[] { "luces", "largas", "rafagas", "intermitente_izq", "intermitente_der", "warning", "claxon", "limitador" }) Assert.Equal("coche", byId[id]);
        foreach (var id in new[] { "tc_mas", "tc_menos", "abs_mas", "abs_menos" }) Assert.Equal("ayudas", byId[id]);
        Assert.Equal("obs", byId["guardar_clip"]);
        Assert.DoesNotContain("menu", byId.Values); // AC no tiene menú en la botonera
    }

    [Fact]
    public void Ids_shared_by_both_lists_are_in_the_same_group()
    {
        var ac = SimDashConfig.DefaultActions().ToDictionary(a => a.Id, a => a.Group);
        foreach (var a in SimDashConfig.DefaultForzaActions().Where(a => ac.ContainsKey(a.Id))) Assert.Equal(ac[a.Id], a.Group);
    }

    [Theory]
    [InlineData("mapa", null, "menu")]             // simdash.json de antes: el de fábrica de su id
    [InlineData("mapa", "", "menu")]
    [InlineData("mapa", "  COCHE ", "coche")]     // los conocidos, en minúsculas
    [InlineData("mapa", "Menu", "menu")]
    [InlineData("extra_b", null, "personalizado")] // acción añadida a mano sin grupo
    [InlineData("extra_b", " Rally ", "Rally")]    // un grupo propio, tal cual
    public void Group_comes_from_the_config_or_the_stock_one(string id, string? group, string expected) =>
        Assert.Equal(expected, SimDashConfig.GroupOf(id, group));

    [Fact]
    public void An_own_group_name_is_cut_to_a_sensible_length() =>
        Assert.Equal(24, SimDashConfig.GroupOf("x", new string('a', 80)).Length);

    [Theory]
    [InlineData("claxon", null, true)]
    [InlineData("menu_esc", null, true)]
    [InlineData("luces", null, false)]
    [InlineData("luces", "grande", true)]
    [InlineData("claxon", "Normal", false)]
    [InlineData("claxon", "enorme", true)] // un valor desconocido no cuenta: el de fábrica
    public void Size_comes_from_the_config_or_the_stock_one(string id, string? size, bool big) =>
        Assert.Equal(big, SimDashConfig.IsBig(id, size));

    [Fact]
    public void Parsed_actions_carry_group_and_size()
    {
        var (list, errors) = ActionDef.FromConfig([
            new ActionConfig("claxon", "Claxon", "H"),
            new ActionConfig("extra_b", "Extra B", "F16") { Group = "Rally", Size = "grande" },
        ]);
        Assert.Empty(errors);
        Assert.Equal(("coche", true), (list[0].Group, list[0].Big));
        Assert.Equal(("Rally", true), (list[1].Group, list[1].Big));
    }

    [Fact]
    public void Group_is_written_for_new_files_and_an_old_file_is_not_rewritten_for_it()
    {
        var json = JsonSerializer.Serialize(new SimDashConfig(), SimDashConfig.JsonOptions);
        Assert.Contains("\"grupo\": \"menu\"", json);
        Assert.DoesNotContain("\"tamano\"", json); // el tamaño solo si alguien lo pone

        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        try
        {
            // Un simdash.json de antes de los grupos, con todo lo de Forza: se lee y no se reescribe.
            var old = new SimDashConfig();
            foreach (var a in old.Actions.Concat(old.ForzaActions)) a.Group = null;
            File.WriteAllText(path, JsonSerializer.Serialize(old, SimDashConfig.JsonOptions) + Environment.NewLine + "// mío");
            var cfg = SimDashConfig.LoadOrCreate(path, out _, out bool added);
            Assert.False(added);
            Assert.EndsWith("// mío", File.ReadAllText(path).TrimEnd());
            Assert.All(cfg.ForzaActions, a => Assert.Null(a.Group));
            var (parsed, _) = ActionDef.FromConfig(cfg.ForzaActions);
            Assert.Equal("menu", parsed.Single(a => a.Id == "menu_arriba").Group);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Layouts_and_groups_have_texts_in_every_language()
    {
        foreach (var lang in new[] { "en", "es", "de", "fr" })
        {
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(WebPath($"lang/{lang}.json")))!;
            foreach (var g in SimDashConfig.KnownGroups) Assert.True(d.ContainsKey($"group.{g}"), $"{lang}: falta group.{g}");
            foreach (var l in DevicePairing.Layouts) Assert.True(d.ContainsKey($"layout.{l}"), $"{lang}: falta layout.{l}");
        }
    }

    [Fact]
    public void The_phone_knows_the_same_layouts_and_groups_as_the_pc()
    {
        var js = File.ReadAllText(WebPath("botonera.js"));
        Assert.Contains($"const LAYOUTS = [{string.Join(", ", DevicePairing.Layouts.Select(l => $"'{l}'"))}];", js);
        Assert.Contains($"const GROUPS = [{string.Join(", ", SimDashConfig.KnownGroups.Select(g => $"'{g}'"))}];", js);
    }

    private static string WebPath(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "SimDash", "web"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "SimDash", "web", file);
    }
}
