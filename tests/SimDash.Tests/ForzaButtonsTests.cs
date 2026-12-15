using System.Text.Json;
using SimDash.Input;
using SimDash.Telemetry;
using SimDash.Themes;
using SimDash.Web;

namespace SimDash.Tests;

/// <summary>Botonera de Forza: su lista en simdash.json, las teclas de fábrica de FH6 y el cambio de lista por juego.</summary>
public class ForzaButtonsTests
{
    private sealed class Recorder : IKeySender
    {
        public List<string> Log { get; } = [];
        public void Send(IReadOnlyList<KeyStroke> strokes)
        {
            lock (Log) Log.AddRange(strokes.Select(s => s.Key.Name + (s.Up ? "↑" : "↓")));
        }
    }

    private static List<ActionDef> Parse(IEnumerable<ActionConfig> configs)
    {
        var (actions, errors) = ActionDef.FromConfig(configs);
        Assert.Empty(errors);
        return actions;
    }

    [Fact]
    public void Forza_defaults_are_the_fh6_stock_keyboard_keys()
    {
        var byId = SimDashConfig.DefaultForzaActions().ToDictionary(a => a.Id);
        // techwiser.com/forza-horizon-6-controls (mayo de 2026).
        var expected = new Dictionary<string, (string Keys, ActionMode Mode)>
        {
            ["claxon"] = ("H", ActionMode.Hold),
            ["rebobinar"] = ("R", ActionMode.Hold),
            ["ping"] = ("R", ActionMode.Tap),
            ["camara"] = ("Tab", ActionMode.Tap),
            ["mirar_atras"] = ("Down", ActionMode.Hold),
            ["mirar_izq"] = ("Left", ActionMode.Hold),
            ["mirar_der"] = ("Right", ActionMode.Hold),
            ["freno_mano"] = ("Space", ActionMode.Hold),
            ["modo_foto"] = ("P", ActionMode.Tap),
            ["mapa"] = ("M", ActionMode.Tap),
            ["mini_clasificacion"] = ("L", ActionMode.Tap),
            ["telemetria"] = ("T", ActionMode.Tap),
            ["telemetria_ant"] = ("PageDown", ActionMode.Tap),
            ["telemetria_sig"] = ("PageUp", ActionMode.Tap),
            ["anna"] = ("C", ActionMode.Tap),
            ["forza_link"] = ("V", ActionMode.Tap),
            ["opcion_1"] = ("1", ActionMode.Tap),
            ["opcion_2"] = ("2", ActionMode.Tap),
            ["opcion_3"] = ("3", ActionMode.Tap),
            ["opcion_4"] = ("4", ActionMode.Tap),
            ["capota"] = ("G", ActionMode.Tap),
            ["radio_sig"] = ("Oemplus", ActionMode.Tap),
            ["radio_ant"] = ("OemMinus", ActionMode.Tap),
            ["activar"] = ("Enter", ActionMode.Tap),
            ["menu_esc"] = ("Escape", ActionMode.Tap),
            ["menu_espacio"] = ("Space", ActionMode.Tap),
            ["menu_arriba"] = ("Up", ActionMode.Tap),
            ["menu_abajo"] = ("Down", ActionMode.Tap),
            ["menu_izq"] = ("Left", ActionMode.Tap),
            ["menu_der"] = ("Right", ActionMode.Tap),
            ["personalizado_1"] = ("", ActionMode.Tap),
            ["personalizado_2"] = ("", ActionMode.Tap),
            ["personalizado_3"] = ("", ActionMode.Tap),
        };
        Assert.Equal(expected.Keys.Order(), byId.Keys.Order());
        foreach (var (id, (keys, mode)) in expected)
            Assert.Equal((id, keys, mode), (id, byId[id].Keys, byId[id].Mode));

        // FH6 no trae tecla de luces ni de GPS; y por defecto nada va al mando virtual (con volante, Forza cambiaría de dispositivo).
        Assert.DoesNotContain(byId.Keys, id => id.Contains("luces") || id.Contains("gps"));
        Assert.All(byId.Values, a => Assert.Null(a.PadButton));

        // Todas se entienden; las tres «Personalizado» quedan sin tecla.
        var parsed = Parse(SimDashConfig.DefaultForzaActions());
        Assert.Equal(3, parsed.Count(a => a.Combo is null));
        Assert.Equal("Oemplus", parsed.Single(a => a.Id == "radio_sig").Combo!.Key.Name);
        Assert.Equal("D1", parsed.Single(a => a.Id == "opcion_1").Combo!.Key.Name);
    }

    [Fact]
    public void Ids_shared_with_ac_keep_the_same_stock_name()
    {
        var ac = SimDashConfig.DefaultActions().ToDictionary(a => a.Id, a => a.Name);
        var shared = SimDashConfig.DefaultForzaActions().Where(a => ac.ContainsKey(a.Id)).ToList();
        Assert.Equal(["claxon", "camara", "mirar_atras"], shared.Select(a => a.Id));
        foreach (var a in shared) Assert.Equal(ac[a.Id], a.Name);
        foreach (var a in SimDashConfig.DefaultForzaActions()) Assert.True(SimDashConfig.IsDefaultName(a.Id, a.Name), a.Id);
        Assert.False(SimDashConfig.IsDefaultName("mapa", "Mi mapa"));
    }

    [Fact]
    public void Config_picks_the_list_of_the_game()
    {
        var cfg = new SimDashConfig();
        Assert.Same(cfg.Actions, cfg.ActionsFor(Game.Ac));
        Assert.Same(cfg.ForzaActions, cfg.ActionsFor(Game.Forza));
        var json = JsonSerializer.Serialize(cfg, SimDashConfig.JsonOptions);
        Assert.Contains("\"accionesForza\": [", json);
        Assert.Contains("\"teclas\": \"PageDown\"", json);
    }

    [Fact]
    public void An_old_config_gets_the_forza_list_written_in()
    {
        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{ "puerto": 9000, "acciones": [ { "id": "luces", "nombre": "Luces", "teclas": "L" } ] }""");
            var cfg = SimDashConfig.LoadOrCreate(path, out bool created, out bool added);
            Assert.False(created);
            Assert.True(added);
            Assert.Equal(9000, cfg.Port);
            Assert.Single(cfg.Actions);
            Assert.Equal(SimDashConfig.DefaultForzaActions().Count, cfg.ForzaActions.Count);

            // Ya está en el fichero: la próxima vez no se toca.
            Assert.Contains("\"accionesForza\"", File.ReadAllText(path));
            var again = SimDashConfig.LoadOrCreate(path, out _, out bool addedAgain);
            Assert.False(addedAgain);
            Assert.Equal(9000, again.Port);
            Assert.Single(again.Actions);

            // Un fichero nuevo ya la trae y no cuenta como «añadida».
            File.Delete(path);
            SimDashConfig.LoadOrCreate(path, out bool createdNew, out bool addedNew);
            Assert.True(createdNew);
            Assert.False(addedNew);
            Assert.Contains("\"accionesForza\"", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_custom_forza_list_is_kept_and_nulls_fall_back()
    {
        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """
                {
                  // mi botonera de Forza
                  "accionesForza": [ null, { "id": "luces_fh", "nombre": "Luces", "teclas": "F13" }, { "id": "x", "nombre": null, "teclas": null } ],
                }
                """);
            var cfg = SimDashConfig.LoadOrCreate(path, out _, out bool added);
            Assert.False(added);
            // Lo suyo se queda tal cual; detrás, los botones de menú que le faltaban.
            Assert.Equal(["luces_fh", "x", .. SimDashConfig.MenuActionIds], cfg.ForzaActions.Select(a => a.Id));
            Assert.Equal("", cfg.ForzaActions[1].Keys);
            Assert.Equal(6, cfg.AddedMenuActions);
            Assert.Equal(SimDashConfig.DefaultActions().Count, cfg.Actions.Count);

            File.WriteAllText(path, """{ "accionesForza": null }""");
            Assert.Equal(SimDashConfig.DefaultForzaActions().Count, SimDashConfig.LoadOrCreate(path, out _).ForzaActions.Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Menu_buttons_are_added_to_an_old_forza_list_without_duplicating_hand_made_ones()
    {
        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        try
        {
            // Como el simdash.json de quien ya se los había puesto a mano (con sus nombres y sus teclas).
            File.WriteAllText(path, """
                { "accionesForza": [
                    { "id": "mapa", "nombre": "Mapa", "teclas": "M" },
                    { "id": "menu_esc", "nombre": "ESC", "teclas": "Escape" },
                    { "id": "MENU_ARRIBA", "nombre": "↑", "teclas": "Up" },
                    { "id": "menu_der", "nombre": "→", "teclas": "Right", "visible": false } ] }
                """);
            var cfg = SimDashConfig.LoadOrCreate(path, out _, out bool added);
            Assert.False(added);
            Assert.Equal(3, cfg.AddedMenuActions);
            Assert.Equal(["mapa", "menu_esc", "MENU_ARRIBA", "menu_der", "menu_espacio", "menu_abajo", "menu_izq"], cfg.ForzaActions.Select(a => a.Id));
            Assert.Equal("ESC", cfg.ForzaActions[1].Name);
            Assert.False(cfg.ForzaActions[3].Visible);
            var (parsed, errors) = ActionDef.FromConfig(cfg.ForzaActions);
            Assert.Empty(errors); // ningún id repetido

            // Ya están todos: la próxima vez no se añade nada ni se reescribe.
            File.AppendAllText(path, Environment.NewLine + "// marca" + Environment.NewLine);
            var again = SimDashConfig.LoadOrCreate(path, out _, out _);
            Assert.Equal(0, again.AddedMenuActions);
            Assert.EndsWith("// marca", File.ReadAllText(path).TrimEnd());
            Assert.Equal(7, again.ForzaActions.Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task The_service_answers_with_the_list_of_the_active_game()
    {
        var keys = new Recorder();
        var svc = new ActionService(Parse(SimDashConfig.DefaultActions()), Parse(SimDashConfig.DefaultForzaActions()), Game.Ac,
            keys, null, tapMs: 20, holdMaxMs: 60_000);
        Assert.Equal(Game.Ac, svc.Game);
        Assert.Contains(svc.Actions, a => a.Id == "luces");
        Assert.Equal(ActionService.Result.Unknown, svc.Handle(1, "mapa", ActionPhase.Tap));
        Assert.Equal(ActionService.Result.Ok, svc.Handle(1, "camara", ActionPhase.Tap)); // AC: F1

        Assert.True(svc.SetGame(Game.Forza));
        Assert.False(svc.SetGame(Game.Forza));
        Assert.Equal(Game.Forza, svc.Game);
        Assert.DoesNotContain(svc.Actions, a => a.Id == "luces");
        Assert.Equal(ActionService.Result.Unknown, svc.Handle(1, "luces", ActionPhase.Tap));
        Assert.Equal(ActionService.Result.Ok, svc.Handle(1, "camara", ActionPhase.Tap)); // Forza: Tab
        Assert.Equal(ActionService.Result.Ok, svc.Handle(1, "mapa", ActionPhase.Tap));
        Assert.Equal(ActionService.Result.NoBinding, svc.Handle(1, "personalizado_1", ActionPhase.Tap));
        await svc.DisposeAsync();
        Assert.Equal(["F1↓", "F1↑", "Tab↓", "Tab↑", "M↓", "M↑"], keys.Log);
    }

    [Fact]
    public async Task A_key_held_when_the_game_changes_is_released_as_it_was_pressed()
    {
        var keys = new Recorder();
        var svc = new ActionService(Parse(SimDashConfig.DefaultActions()), Parse(SimDashConfig.DefaultForzaActions()), Game.Ac,
            keys, null, tapMs: 20, holdMaxMs: 60_000);
        svc.Handle(1, "mirar_atras", ActionPhase.Down); // AC: F15
        svc.SetGame(Game.Forza);
        svc.Handle(1, "mirar_atras", ActionPhase.Up);   // se suelta la F15, no la flecha de Forza
        svc.Handle(1, "freno_mano", ActionPhase.Down);
        svc.SetGame(Game.Ac);                           // freno_mano no existe en AC…
        Assert.Equal(ActionService.Result.Ok, svc.Handle(1, "freno_mano", ActionPhase.Up)); // …pero se suelta igual
        await svc.DisposeAsync();
        Assert.Equal(["F15↓", "F15↑", "Space↓", "Space↑"], keys.Log);
    }

    [Fact]
    public async Task Waiting_only_for_forza_starts_with_the_forza_list()
    {
        await using var svc = new ActionService(Parse(SimDashConfig.DefaultActions()), Parse(SimDashConfig.DefaultForzaActions()), Game.Forza,
            new Recorder(), null, 20, 1000);
        Assert.Equal(Game.Forza, svc.Game);
        Assert.Contains(svc.Actions, a => a.Id == "freno_mano");
    }

    /// <summary>Fuente que pasa de AC (la demo) a Forza (la demo de Forza) cuando se le dice.</summary>
    private sealed class SwitchingSource : ITelemetrySource
    {
        private readonly DemoSource _ac = new();
        private readonly DemoForzaSource _forza;
        public volatile bool Forza;
        public SwitchingSource() => _forza = new DemoForzaSource(new DemoSource());
        public bool TryRead(ref RawFrame frame) => Forza ? _forza.TryRead(ref frame) : _ac.TryRead(ref frame);
        public void OnAction(string id, ActionPhase phase) { }
        public void Dispose() { _ac.Dispose(); _forza.Dispose(); }
    }

    private static async Task<JsonElement> WaitForInfo(ClientHub hub, string game)
    {
        var ct = TestContext.Current.CancellationToken;
        for (int i = 0; i < 200; i++)
        {
            if (hub.Sticky("info") is { } bytes)
            {
                var root = JsonDocument.Parse(bytes).RootElement;
                if (root.GetProperty("game").GetString() == game) return root;
            }
            await Task.Delay(25, ct);
        }
        throw new TimeoutException($"No llegó el info de {game}.");
    }

    private static Dictionary<string, string> Buttons(JsonElement info) =>
        info.GetProperty("actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("keys").GetString()!);

    /// <summary>Forza abierto en un menú: no hay datos, pero la fuente dice que el juego activo es Forza.</summary>
    private sealed class ForzaInMenu : ITelemetrySource
    {
        public volatile bool Open = true;
        public bool TryRead(ref RawFrame frame) => false;
        public Game? ActiveGame => Open ? Game.Forza : Game.Ac;
        public string? ForzaProcessName => Open ? "forzahorizon6" : null;
        public void Dispose() { }
    }

    [Fact]
    public async Task With_forza_open_in_a_menu_the_phone_keeps_the_forza_buttons()
    {
        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        var source = new ForzaInMenu();
        try
        {
            var config = SimDashConfig.LoadOrCreate(path, out _);
            var hub = new ClientHub();
            await using var actions = new ActionService(Parse(config.Actions), Parse(config.ForzaActions), Game.Ac, new Recorder(), null, 20, 1000);
            var themes = new ThemeService(ThemeCatalogTests.Builtin(), new DemoSource(), config, path, hub, demo: false);
            var telemetry = new TelemetryService(source, hub, config, actions, themes, demo: false, GameMode.Auto, 5301);
            await telemetry.StartAsync(TestContext.Current.CancellationToken);
            try
            {
                var info = await WaitFor(hub, i => i.TryGetProperty("forzaOpen", out _));
                Assert.Equal("forzahorizon6", info.GetProperty("forzaOpen").GetString());
                Assert.Equal("forza", info.GetProperty("source").GetString());
                Assert.Equal("forza", info.GetProperty("wait").GetString());
                var buttons = Buttons(info);
                Assert.Equal("Escape", buttons["menu_esc"]);
                Assert.Equal("Up", buttons["menu_arriba"]);
                Assert.Equal(Game.Forza, actions.Game);

                source.Open = false; // Forza cerrado: vuelta a la botonera de AC
                info = await WaitFor(hub, i => !i.TryGetProperty("forzaOpen", out _));
                Assert.Equal("ac", info.GetProperty("source").GetString());
                Assert.Contains("luces", Buttons(info).Keys);
                Assert.Equal(Game.Ac, actions.Game);
            }
            finally { await telemetry.StopAsync(CancellationToken.None); }
        }
        finally { File.Delete(path); }
    }

    private static async Task<JsonElement> WaitFor(ClientHub hub, Func<JsonElement, bool> match)
    {
        var ct = TestContext.Current.CancellationToken;
        for (int i = 0; i < 200; i++)
        {
            if (hub.Sticky("info") is { } bytes && JsonDocument.Parse(bytes).RootElement is var root && match(root)) return root;
            await Task.Delay(25, ct);
        }
        throw new TimeoutException("No llegó el info esperado.");
    }

    [Fact]
    public async Task The_phone_gets_the_buttons_of_the_game_being_read()
    {
        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        var source = new SwitchingSource();
        try
        {
            var config = SimDashConfig.LoadOrCreate(path, out _);
            var hub = new ClientHub();
            await using var actions = new ActionService(Parse(config.Actions), Parse(config.ForzaActions), Game.Ac, new Recorder(), null, 20, 1000);
            var themes = new ThemeService(ThemeCatalogTests.Builtin(), new DemoSource(), config, path, hub, demo: true);
            var telemetry = new TelemetryService(source, hub, config, actions, themes, demo: true, GameMode.Auto, 5301);
            await telemetry.StartAsync(TestContext.Current.CancellationToken);
            try
            {
                var ac = Buttons(await WaitForInfo(hub, "ac"));
                Assert.Equal("F1", ac["camara"]);
                Assert.Contains("luces", ac.Keys);
                Assert.DoesNotContain("mapa", ac.Keys);

                source.Forza = true;
                var forzaInfo = await WaitForInfo(hub, "forza");
                var forza = Buttons(forzaInfo);
                Assert.Equal("Tab", forza["camara"]);
                Assert.Equal("M", forza["mapa"]);
                Assert.DoesNotContain("luces", forza.Keys);
                Assert.True(forzaInfo.GetProperty("actions").EnumerateArray().All(a => a.GetProperty("builtin").GetBoolean()));
                Assert.Equal(Game.Forza, actions.Game);

                source.Forza = false;
                Assert.Equal("F1", Buttons(await WaitForInfo(hub, "ac"))["camara"]);
            }
            finally { await telemetry.StopAsync(CancellationToken.None); }
        }
        finally
        {
            source.Dispose();
            File.Delete(path);
        }
    }
}
