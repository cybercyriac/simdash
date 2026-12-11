using System.Text;
using System.Text.Json;
using SimDash.Telemetry;
using SimDash.Themes;
using SimDash.Web;

namespace SimDash.Tests;

public class ThemeCatalogTests
{
    internal static ThemeCatalog Builtin()
    {
        var warnings = new List<string>();
        var catalog = ThemeCatalog.Load(null, warnings);
        Assert.Empty(warnings);
        return catalog;
    }

    [Fact]
    public void All_builtin_themes_load_without_warnings()
    {
        var c = Builtin();
        string[] expected =
        [
            "defecto", "honda", "honda_civic_type_r", "bmw", "bmw_m", "audi", "audi_rs", "mitsubishi", "mitsubishi_lancer_evo",
            "toyota", "toyota_supra_mkiv", "nissan", "mazda", "subaru", "porsche", "ferrari", "mercedes", "ford", "lamborghini",
        ];
        foreach (var id in expected) Assert.NotNull(c.Find(id));
        Assert.Equal("defecto", c.All[0].Id);
        // Cada tema de coche cuelga de una marca con tema.
        Assert.All(c.Cars, car => Assert.NotNull(c.BrandTheme(car.Brand)));
    }

    [Fact]
    public void Wire_message_carries_the_visual_part()
    {
        using var doc = JsonDocument.Parse(Builtin().ToWire());
        Assert.Equal("temas", doc.RootElement.GetProperty("t").GetString());
        var typeR = doc.RootElement.GetProperty("lista").EnumerateArray().Single(t => t.GetProperty("id").GetString() == "honda_civic_type_r");
        Assert.Equal("TYPE R", typeR.GetProperty("insignia").GetString());
        Assert.Equal("#e60012", typeR.GetProperty("variables").GetProperty("--accent").GetString());
        Assert.True(typeR.GetProperty("luces").GetProperty("zonas").GetArrayLength() > 0);
    }

    [Fact]
    public void A_user_theme_replaces_the_builtin_one_and_a_broken_one_is_reported()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "honda.json"), """
                { "id": "honda", "nombre": "Mi Honda", "tipo": "marca", "marca": "honda", "alias": ["honda*"],
                  "variables": { "--accent": "#00ff00" }, }
                """);
            File.WriteAllText(Path.Combine(dir, "lexus.json"), """{ "id": "lexus", "nombre": "Lexus", "tipo": "marca", "marca": "lexus", "alias": ["lexus"] }""");
            File.WriteAllText(Path.Combine(dir, "roto.json"), """{ "id": "roto", "nombre": "Roto", "tipo": "marca", "marca": "x", "alias": ["x"], "variables": { "accent": "red" } }""");
            var warnings = new List<string>();
            var c = ThemeCatalog.Load(dir, warnings);

            Assert.Equal("Mi Honda", c.Find("honda")!.Name);
            Assert.Equal("lexus", new ThemeResolver(c).Resolve("ks_lexus_lfa", null).Theme.Id);
            Assert.Null(c.Find("roto"));
            Assert.Contains(warnings, w => w.Contains("roto.json") && w.Contains("accent"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("""{ "id": "Mayus", "nombre": "x", "tipo": "defecto" }""", "\"id\"")]
    [InlineData("""{ "id": "a", "nombre": "x", "tipo": "coche", "marca": "honda" }""", "coincide")]
    [InlineData("""{ "id": "a", "nombre": "x", "tipo": "marca", "marca": "honda" }""", "alias")]
    [InlineData("""{ "id": "a", "nombre": "x", "tipo": "marca", "marca": "h", "alias": ["h"], "luces": { "forma": "estrella" } }""", "forma")]
    [InlineData("""{ "id": "a", "nombre": "x", "tipo": "marca", "marca": "h", "alias": ["h"], "variables": { "--bg": "red; color: blue" } }""", "--bg")]
    [InlineData("""{ "id": "a", "nombre": "x", "tipo": "otro" }""", "tipo")]
    public void Invalid_themes_are_rejected_with_a_reason(string json, string mention)
    {
        var into = new List<ThemeDef>();
        var warnings = new List<string>();
        ThemeCatalog.Add(into, json, "t.json", warnings);
        Assert.Empty(into);
        Assert.Contains(mention, Assert.Single(warnings));
    }
}

public class ThemeResolverTests
{
    private static readonly ThemeResolver Resolver = new(ThemeCatalogTests.Builtin());

    // Ids de Kunos (ks_…) y al estilo de los mods que se ven en No Hesi/Shuto (WDTS, VDC, SRP…): con y sin la marca en el id.
    [Theory]
    [InlineData("ks_toyota_supra_mkiv", "toyota_supra_mkiv", "coche")]
    [InlineData("ks_toyota_supra_mkiv_tuned", "toyota_supra_mkiv", "coche")]
    [InlineData("srp_supra_jza80_rz", "toyota_supra_mkiv", "coche")]
    [InlineData("toyota_gr_supra_a90", "toyota", "marca")]
    [InlineData("ks_toyota_ae86_drift", "toyota", "marca")]
    [InlineData("wdts_toyota_chaser_jzx100", "toyota", "marca")]
    [InlineData("honda_civic_fk8_type_r", "honda_civic_type_r", "coche")]
    [InlineData("honda_civic_typer_fl5", "honda_civic_type_r", "coche")]
    [InlineData("civic_ek9_spoon", "honda_civic_type_r", "coche")]
    [InlineData("ks_honda_s2000", "honda", "marca")]
    [InlineData("honda_civic_eg_hatch", "honda", "marca")]
    [InlineData("hondafk8", "honda", "marca")]
    [InlineData("bmw_m3_e30", "bmw_m", "coche")]
    [InlineData("bmw_m3_e46", "bmw_m", "coche")]
    [InlineData("ks_bmw_m4_akrapovic", "bmw_m", "coche")]
    [InlineData("wdts_e46_m3_csl", "bmw_m", "coche")]
    [InlineData("bmw_z4", "bmw", "marca")]
    [InlineData("vdc_bmw_e36_public", "bmw", "marca")]
    [InlineData("ks_audi_r8_plus", "audi_rs", "coche")]
    [InlineData("audi_rs6_avant_c8", "audi_rs", "coche")]
    [InlineData("audi_rs3_sportback_8v", "audi_rs", "coche")]
    [InlineData("ks_audi_sport_quattro", "audi", "marca")]
    [InlineData("ks_audi_a1s1", "audi", "marca")]
    [InlineData("wdts_lancer_evo9_mr", "mitsubishi_lancer_evo", "coche")]
    [InlineData("mitsubishi_lancer_evo_x", "mitsubishi_lancer_evo", "coche")]
    [InlineData("lancer_evolution_vi_tme", "mitsubishi_lancer_evo", "coche")]
    [InlineData("mitsubishi_3000gt_vr4", "mitsubishi", "marca")]
    [InlineData("ks_nissan_skyline_r34", "nissan", "marca")]
    [InlineData("wdts_nissan_silvia_s15", "nissan", "marca")]
    [InlineData("ks_mazda_rx7_spirit_r", "mazda", "marca")]
    [InlineData("ks_mazda_mx5_nd", "mazda", "marca")]
    [InlineData("subaru_impreza_22b_sti", "subaru", "marca")]
    [InlineData("ks_porsche_911_gt3_rs", "porsche", "marca")]
    [InlineData("ks_ferrari_488_gtb", "ferrari", "marca")]
    [InlineData("ks_mercedes_amg_gt3", "mercedes", "marca")]
    [InlineData("ks_mercedes_190_evo2", "mercedes", "marca")]
    [InlineData("mercedes_amg_gtr_pro", "mercedes", "marca")]
    [InlineData("ks_ford_mustang_2015", "ford", "marca")]
    [InlineData("ks_ford_escort_mk1", "ford", "marca")]
    [InlineData("ks_lamborghini_huracan_performante", "lamborghini", "marca")]
    [InlineData("lamborghini_huracan_evo", "lamborghini", "marca")]
    [InlineData("lotus_evora_gte", "defecto", "defecto")]
    [InlineData("ks_alfa_romeo_giulia_qv", "defecto", "defecto")]
    [InlineData("rss_formula_hybrid_2021", "defecto", "defecto")]
    public void Theme_from_the_car_id_alone(string carId, string theme, string reason)
    {
        var c = Resolver.Resolve(carId, null);
        Assert.Equal(theme, c.Theme.Id);
        Assert.Equal(reason, c.Reason);
    }

    [Fact]
    public void Ui_car_json_brand_and_name_beat_an_opaque_id()
    {
        var c = Resolver.Resolve("nohesi_car_042", new CarUiInfo("Honda", "Honda Civic Type R (FK8)"));
        Assert.Equal("honda_civic_type_r", c.Theme.Id);
        Assert.Equal(BrandMatch.FromUi, c.Brand.Source);
        Assert.Contains("ui_car.json", c.Detail);

        Assert.Equal("mercedes", Resolver.Resolve("sls_black_series", new CarUiInfo("Mercedes-Benz", null)).Theme.Id);
        Assert.Equal("toyota_supra_mkiv", Resolver.Resolve("my_car", new CarUiInfo(" TOYOTA ", "Toyota Supra RZ")).Theme.Id);
    }

    [Fact]
    public void A_tuner_brand_falls_back_to_the_id_and_an_unknown_brand_is_explained()
    {
        // ui_car.json dice el preparador (Pandem), pero el id dice Toyota.
        var tuner = Resolver.Resolve("pandem_toyota_gt86", new CarUiInfo("Pandem", "Pandem GT86"));
        Assert.Equal("toyota", tuner.Theme.Id);
        Assert.Equal(BrandMatch.FromId, tuner.Brand.Source);

        var lexus = Resolver.Resolve("ks_lexus_lfa", new CarUiInfo("Lexus", "Lexus LFA"));
        Assert.Equal("defecto", lexus.Theme.Id);
        Assert.Contains("Lexus", lexus.Detail);
    }

    [Fact]
    public void Priority_is_manual_then_pinned_then_car_then_brand_then_default()
    {
        const string supra = "ks_toyota_supra_mkiv";
        Assert.Equal(("toyota_supra_mkiv", ThemeResolver.Car), Pick(Resolver.Resolve(supra, null)));
        Assert.Equal(("ferrari", ThemeResolver.Pinned), Pick(Resolver.Resolve(supra, null, pinnedId: "ferrari")));
        Assert.Equal(("bmw_m", ThemeResolver.Manual), Pick(Resolver.Resolve(supra, null, pinnedId: "ferrari", manualId: "bmw_m")));
        // Un fijado que ya no existe no rompe nada: vuelve al automático.
        Assert.Equal(("toyota_supra_mkiv", ThemeResolver.Car), Pick(Resolver.Resolve(supra, null, pinnedId: "borrado")));
        // El automático sigue a mano para explicar «automático sería…».
        var pinned = Resolver.Resolve(supra, null, pinnedId: "ferrari");
        Assert.Equal("toyota_supra_mkiv", pinned.Auto.Id);

        Assert.Equal(("toyota", ThemeResolver.Brand), Pick(Resolver.Resolve("ks_toyota_ae86", null)));
        Assert.Equal(("defecto", ThemeResolver.Default), Pick(Resolver.Resolve("tatuusfa1", null)));
        Assert.Equal(("defecto", ThemeResolver.Default), Pick(Resolver.Resolve("", null)));

        static (string, string) Pick(ThemeChoice c) => (c.Theme.Id, c.Reason);
    }

    [Theory]
    [InlineData("type r", new[] { "honda", "civic", "type", "r" }, true)]
    [InlineData("type r", new[] { "type", "x", "r" }, false)]
    [InlineData("integra*", new[] { "integra2" }, true)]
    [InlineData("evo", new[] { "evora" }, false)]
    [InlineData("m3", new[] { "m3" }, true)]
    public void Pattern_matching(string pattern, string[] tokens, bool expected) =>
        Assert.Equal(expected, BrandDetector.Matches(BrandDetector.NormalizePattern(pattern), tokens));
}

public class ThemeServiceTests
{
    [Fact]
    public void Pinning_is_saved_to_simdash_json_and_survives_a_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        try
        {
            var config = SimDashConfig.LoadOrCreate(path, out _);
            var demo = new DemoSource();
            var svc = new ThemeService(ThemeCatalogTests.Builtin(), demo, config, path, new ClientHub(), demo: true);

            svc.OnCarChanged("honda_civic_fk8_type_r");
            Assert.Equal("honda_civic_type_r", svc.Current.Theme.Id);
            Assert.Equal("Honda Civic Type R (FK8)", svc.CarName);

            // Elegir a mano: solo hasta cambiar de coche.
            Assert.Null(svc.HandleCommand("elegir", "lamborghini"));
            Assert.Equal(("lamborghini", ThemeResolver.Manual), (svc.Current.Theme.Id, svc.Current.Reason));
            Assert.NotNull(svc.HandleCommand("elegir", "no_existe"));

            // Fijar el elegido para este coche: se guarda.
            Assert.Null(svc.HandleCommand("fijar", null));
            Assert.Equal(("lamborghini", ThemeResolver.Pinned), (svc.Current.Theme.Id, svc.Current.Reason));
            Assert.Contains("\"honda_civic_fk8_type_r\": \"lamborghini\"", File.ReadAllText(path));

            svc.OnCarChanged("bmw_m3_e46");
            Assert.Equal(("bmw_m", ThemeResolver.Car), (svc.Current.Theme.Id, svc.Current.Reason));
            svc.HandleCommand("elegir", "ford");
            svc.OnCarChanged("ks_toyota_supra_mkiv");
            Assert.Equal("toyota_supra_mkiv", svc.Current.Theme.Id); // lo elegido a mano no se arrastra

            // Otro arranque con el simdash.json guardado.
            var reloaded = SimDashConfig.LoadOrCreate(path, out _);
            var svc2 = new ThemeService(ThemeCatalogTests.Builtin(), demo, reloaded, path, new ClientHub(), demo: true);
            svc2.OnCarChanged("HONDA_CIVIC_FK8_TYPE_R".ToLowerInvariant());
            Assert.Equal(("lamborghini", ThemeResolver.Pinned), (svc2.Current.Theme.Id, svc2.Current.Reason));

            Assert.Null(svc2.HandleCommand("soltar", null));
            Assert.Equal(("honda_civic_type_r", ThemeResolver.Car), (svc2.Current.Theme.Id, svc2.Current.Reason));
            Assert.DoesNotContain("lamborghini", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Cannot_pin_without_a_car()
    {
        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        try
        {
            var config = SimDashConfig.LoadOrCreate(path, out _);
            var svc = new ThemeService(ThemeCatalogTests.Builtin(), new DemoSource(), config, path, new ClientHub(), demo: true);
            Assert.NotNull(svc.HandleCommand("fijar", null));
            Assert.Empty(config.Themes.PerCar);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Hub_routes_theme_and_demo_messages()
    {
        await using var svc = new SimDash.Input.ActionService([], new NullKeys(), null, 70, 8000);
        (string?, string?) got = default;
        string? car = "sin llamar";
        Assert.Null(ClientHub.HandleMessage("""{"t":"tema","cmd":"elegir","id":"bmw_m"}"""u8, 1, svc, null, (c, i) => { got = (c, i); return null; }));
        Assert.Equal(("elegir", "bmw_m"), got);
        Assert.NotNull(ClientHub.HandleMessage("""{"t":"tema","cmd":"auto"}"""u8, 1, svc));
        Assert.Null(ClientHub.HandleMessage("""{"t":"demo","cmd":"coche"}"""u8, 1, svc, null, null, id => car = id));
        Assert.Null(car);
    }

    private sealed class NullKeys : SimDash.Input.IKeySender
    {
        public void Send(IReadOnlyList<SimDash.Input.KeyStroke> strokes) { }
    }
}

public class CarInfoTests
{
    [Fact]
    public void Kunos_style_ui_car_json()
    {
        var info = UiCarJson.Parse("""
            {
              "name": "Toyota Supra MKIV",
              "brand": "Toyota",
              "description": "Toyota\u0027s legend",
              "tags": ["#Street", "rwd"],
              "specs": { "bhp": "330bhp" },
            }
            """);
        Assert.Equal(new CarUiInfo("Toyota", "Toyota Supra MKIV"), info);
    }

    [Fact]
    public void Broken_ui_car_json_from_a_mod_still_gives_brand_and_name()
    {
        // Salto de línea y tabulador sin escapar dentro de la descripción: JSON inválido, como muchos mods.
        var text = "{\n\t\"name\": \"Civic Type R \\\"FK8\\\"\",\n\t\"brand\": \"Honda\",\n\t\"description\": \"línea 1\nlínea\t2\",\n}";
        Assert.Equal(new CarUiInfo("Honda", "Civic Type R \"FK8\""), UiCarJson.Parse(text));
        Assert.Null(UiCarJson.Parse("{ \"brand\": \"\" }"));
        Assert.Null(UiCarJson.Parse("basura"));
    }

    [Fact]
    public void Reads_ui_car_json_from_the_configured_ac_folder()
    {
        var ac = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(ac, "acs.exe"), "");
            var ui = Path.Combine(ac, "content", "cars", "nohesi_evo", "ui");
            Directory.CreateDirectory(ui);
            File.WriteAllText(Path.Combine(ui, "ui_car.json"), "\uFEFF{ \"name\": \"Lancer Evolution IX MR\", \"brand\": \"Mitsubishi\" }", Encoding.UTF8);

            var src = new AcCarInfoSource(ac);
            Assert.Equal(new CarUiInfo("Mitsubishi", "Lancer Evolution IX MR"), src.Get("nohesi_evo"));
            Assert.Null(src.Get("no_instalado"));
            Assert.Null(src.Get("../../evil"));
            Assert.Null(src.Get(@"..\x"));
        }
        finally { Directory.Delete(ac, true); }
    }
}

public class DemoCarsTests
{
    [Fact]
    public void Demo_rotates_through_the_five_cars_with_their_own_rev_range()
    {
        var demo = new DemoSource();
        var seen = new List<(string, int)>();
        var frame = new RawFrame();
        for (int i = 0; i < DemoSource.Cars.Length; i++)
        {
            demo.TryRead(ref frame);
            seen.Add((AcText.Read(frame.Static.CarModel), frame.Static.MaxRpm));
            demo.NextCar(null);
        }
        Assert.Equal(DemoSource.Cars.Select(c => (c.Id, c.MaxRpm)), seen);
        demo.NextCar("evo9");
        demo.TryRead(ref frame);
        Assert.Equal("wdts_lancer_evo9_mr", AcText.Read(frame.Static.CarModel));
        Assert.Equal(7500, (int)frame.Csp.RpmLimiter);
    }

    [Fact]
    public void Each_demo_car_gets_its_own_theme()
    {
        var resolver = new ThemeResolver(ThemeCatalogTests.Builtin());
        var demo = new DemoSource();
        Assert.Equal(
            ["toyota_supra_mkiv", "honda_civic_type_r", "bmw_m", "audi_rs", "mitsubishi_lancer_evo"],
            DemoSource.Cars.Select(c => resolver.Resolve(c.Id, demo.Get(c.Id)).Theme.Id));
    }
}
