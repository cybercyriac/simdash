using System.Text.Json;
using SimDash.Input;
using SimDash.Telemetry;

namespace SimDash.Tests;

/// <summary>El fichero de log: formato, nivel, rotación, lo que nunca se escribe y el límite para lo repetitivo.</summary>
public class LogFileTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"simdash-log-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Lines_have_date_level_and_respect_the_minimum_level()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "datos", "simdash.log"); // crea la carpeta si no está
            using (var log = new LogFile(path, FileLogLevel.Info, 1 << 20, 2, () => new DateTime(2026, 5, 20, 21, 4, 13, 120)))
            {
                log.Write(FileLogLevel.Debug, "no sale");
                log.Write(FileLogLevel.Info, "arranca");
                log.Write(FileLogLevel.Warn, "aviso");
                log.Write(FileLogLevel.Error, "fallo\nen dos líneas");
            }
            var lines = File.ReadAllLines(path);
            Assert.Equal(
                [
                    "2026-05-20 21:04:13.120 INFO  arranca",
                    "2026-05-20 21:04:13.120 WARN  aviso",
                    "2026-05-20 21:04:13.120 ERROR fallo ⏎ en dos líneas",
                ], lines);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Warnings_reach_the_disk_at_once_and_info_within_the_buffer_flush()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "simdash.log");
            using var log = new LogFile(path, FileLogLevel.Info, 1 << 20, 2);
            log.Write(FileLogLevel.Info, "en el búfer");
            log.Write(FileLogLevel.Error, "esto se vuelca ya");
            string ReadShared()
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return new StreamReader(fs).ReadToEnd();
            }
            Assert.Contains("esto se vuelca ya", ReadShared());
            Assert.Contains("en el búfer", ReadShared());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Rotates_by_size_and_keeps_only_the_configured_old_logs()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "simdash.log");
            using (var log = new LogFile(path, FileLogLevel.Info, 4096, 2))
            {
                for (int i = 0; i < 400; i++) log.Write(FileLogLevel.Info, $"línea {i:D4} " + new string('x', 40));
                Assert.Equal(Path.Combine(dir, "simdash.1.log"), log.Old(1));
            }
            Assert.Equal(["simdash.1.log", "simdash.2.log", "simdash.log"], Directory.GetFiles(dir).Select(Path.GetFileName).Order());
            Assert.All(Directory.GetFiles(dir), f => Assert.True(new FileInfo(f).Length <= 4096 + 200, f));
            // Lo último está en el actual; lo más viejo ya se ha borrado.
            Assert.Contains("línea 0399", File.ReadAllText(path));
            Assert.DoesNotContain(Directory.GetFiles(dir), f => File.ReadAllText(f).Contains("línea 0000"));

            // Con "antiguos": 0 no queda ninguno viejo.
            var only = Path.Combine(dir, "solo.log");
            using (var log = new LogFile(only, FileLogLevel.Info, 4096, 0))
                for (int i = 0; i < 400; i++) log.Write(FileLogLevel.Info, new string('y', 50));
            Assert.Empty(Directory.GetFiles(dir, "solo.*.log"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(@"Creado C:\Users\ana.lopez\Desktop\simdash\simdash.json", @"Creado C:\Users\<usuario>\Desktop\simdash\simdash.json")]
    [InlineData(@"Clip guardado: D:/Users/Pepe Pérez/Videos/clip.mkv", @"Clip guardado: D:/Users/<usuario>/Videos/clip.mkv")]
    [InlineData("Móvil conectado (10.20.30.37). Conectados: 1.", "Móvil conectado (x.x.x.37). Conectados: 1.")]
    [InlineData("Móvil conectado (::ffff:172.16.0.5)", "Móvil conectado (::ffff:x.x.x.5)")]
    [InlineData("Forza: llega Data Out a 127.0.0.1:5301", "Forza: llega Data Out a 127.0.0.1:5301")]
    [InlineData("escuchando en 0.0.0.0:5301", "escuchando en 0.0.0.0:5301")]
    [InlineData("simdash 0.4.0 · .NET 10.0.1", "simdash 0.4.0 · .NET 10.0.1")]
    [InlineData("obs: password=hunter2 y token: abc123", "obs: password=*** y token: ***")]
    [InlineData("{\"password\":\"hunter2\"}", "{\"password\":\"***\"}")]
    public void Personal_data_and_secrets_never_reach_the_file(string input, string expected) =>
        Assert.Equal(expected, LogFile.Redact(input));

    [Fact]
    public void Text_from_the_phone_is_cut_and_cannot_forge_lines()
    {
        Assert.Equal("(nada)", Log.Safe(null));
        Assert.Equal("luces", Log.Safe("luces"));
        Assert.Equal("a·b", Log.Safe("a\nb"));
        Assert.Equal(new string('x', 40) + "…", Log.Safe(new string('x', 100)));
    }

    [Fact]
    public void Throttle_allows_a_few_per_window_and_counts_the_rest()
    {
        long now = 0;
        var t = new LogThrottle(2, 1000, () => now);
        Assert.True(t.Allow(out int q)); Assert.Equal(0, q);
        Assert.True(t.Allow(out q)); Assert.Equal(0, q);
        Assert.False(t.Allow(out _));
        Assert.False(t.Allow(out _));
        now = 1000;
        Assert.True(t.Allow(out q)); Assert.Equal(2, q); // las dos calladas se cuentan en la siguiente
        Assert.True(t.Allow(out q)); Assert.Equal(0, q);
    }

    [Fact]
    public void Config_has_the_log_on_at_info_by_default_and_reads_spanish_levels()
    {
        var cfg = new SimDashConfig();
        Assert.True(cfg.Log.Enabled);
        Assert.Equal(FileLogLevel.Info, cfg.Log.Level);
        var json = JsonSerializer.Serialize(cfg, SimDashConfig.JsonOptions);
        Assert.Contains("\"nivel\": \"info\"", json);
        Assert.Contains("\"teclasPorPosicion\": true", json);

        var back = JsonSerializer.Deserialize<SimDashConfig>("""{ "log": { "activo": false, "nivel": "detalle", "maxMB": 1, "antiguos": 1 } }""", SimDashConfig.JsonOptions)!;
        Assert.False(back.Log.Enabled);
        Assert.Equal(FileLogLevel.Debug, back.Log.Level);
        Assert.Equal(FileLogLevel.Warn, JsonSerializer.Deserialize<LogConfig>("""{ "nivel": "aviso" }""", SimDashConfig.JsonOptions)!.Level);
        Assert.NotNull(JsonSerializer.Deserialize<SimDashConfig>("""{ "log": null }""", SimDashConfig.JsonOptions)!.Normalized().Log);
    }

    [Fact]
    public void Forza_counts_bad_packets()
    {
        var src = new ForzaUdpSource("127.0.0.1", 0);
        src.OnPacket(new byte[10]);
        src.OnPacket(new byte[10]);
        src.OnPacket(new byte[400]);   // longitud desconocida
        src.OnPacket(new byte[324]);   // Forza Horizon: bien
        Assert.Equal(3, src.BadPackets);
        src.Dispose();
    }
}

/// <summary>Teclas por posición (botonera de Forza): se manda el scancode US aunque la distribución diga otra cosa.</summary>
public class KeysByPositionTests
{
    // Distribución española de mentira: el carácter «=» (VK_OEM_PLUS) está en la tecla «+» (0x1B), no en 0x0D.
    private static (ushort, bool) SpanishLayout(Key k) => k.Vk == 0xBB ? ((ushort)0x1B, false) : (k.Scan, k.Extended);

    [Fact]
    public void Position_keys_skip_the_layout_and_the_rest_use_it()
    {
        var byChar = KeyCombo.Parse("Oemplus");
        var byPos = byChar.AtUsPositions();
        Assert.Equal(0x1B, KeyInputBuilder.Build(byChar.Press(), SpanishLayout, true)[0].U.Keyboard.Scan);
        Assert.Equal(0x0D, KeyInputBuilder.Build(byPos.Press(), SpanishLayout, true)[0].U.Keyboard.Scan);
        Assert.Equal("Oemplus", byPos.ToString()); // se sigue escribiendo igual

        var arrows = KeyCombo.Parse("Ctrl+Down").AtUsPositions();
        var inputs = KeyInputBuilder.Build(arrows.Press(), SpanishLayout, true);
        Assert.Equal((ushort)0x1D, inputs[0].U.Keyboard.Scan);
        Assert.Equal(KeybdInput.ScanCode | KeybdInput.ExtendedKey, inputs[1].U.Keyboard.Flags);
    }

    [Fact]
    public void The_forza_list_is_parsed_by_position_only_when_asked()
    {
        var (byPos, errors) = ActionDef.FromConfig(SimDashConfig.DefaultForzaActions(), byPosition: true);
        Assert.Empty(errors);
        Assert.All(byPos.Where(a => a.Combo is not null), a => Assert.True(a.Combo!.Key.Physical, a.Id));
        var (byChar, _) = ActionDef.FromConfig(SimDashConfig.DefaultActions());
        Assert.All(byChar.Where(a => a.Combo is not null), a => Assert.False(a.Combo!.Key.Physical, a.Id));
    }
}

[CollectionDefinition("log global", DisableParallelization = true)]
public class GlobalLogCollection;

/// <summary>Con el log global de simdash abierto (por eso estos tests no corren en paralelo con otros).</summary>
[Collection("log global")]
public class GlobalLogTests
{
    private sealed class NullSender : IKeySender
    {
        public void Send(IReadOnlyList<KeyStroke> strokes) { }
    }

    private sealed class FailingSender : IKeySender
    {
        public void Send(IReadOnlyList<KeyStroke> strokes) => throw new InvalidOperationException("SendInput solo aceptó 0 de 1 pulsaciones");
    }

    private static string Capture(Func<Task> act, LogConfig? config = null)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"simdash-log-{Guid.NewGuid():N}");
        var path = Path.Combine(dir, "simdash.log");
        try
        {
            Log.StartFile(path, config ?? new LogConfig());
            act().GetAwaiter().GetResult();
            Log.StopFile();
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }
        finally
        {
            Log.StopFile();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static List<ActionDef> Parse(IEnumerable<ActionConfig> c, bool byPosition = false) => ActionDef.FromConfig(c, byPosition).Actions;

    [Fact]
    public void Every_button_press_is_logged_with_its_game_key_and_result()
    {
        string text = Capture(async () =>
        {
            await using var svc = new ActionService(Parse(SimDashConfig.DefaultActions()), Parse(SimDashConfig.DefaultForzaActions(), true), Game.Forza,
                new NullSender(), null, 20, 1000);
            svc.Handle(1, "mapa", ActionPhase.Tap);
            svc.Handle(1, "freno_mano", ActionPhase.Down);
            svc.Handle(1, "freno_mano", ActionPhase.Up);
            svc.Handle(1, "personalizado_1", ActionPhase.Tap);
            svc.Handle(1, "luces\nWARN falso", ActionPhase.Tap);
            svc.SetGame(Game.Ac);
            svc.Handle(1, "camara", ActionPhase.Tap);
        });
        Assert.Contains("INFO  Botón «mapa» [Forza] toque: M (posición US).", text);
        Assert.Contains("INFO  Botón «freno_mano» [Forza] apretado: Space (posición US).", text);
        Assert.Contains("INFO  Botón «freno_mano» [Forza] soltado: Space (posición US).", text);
        Assert.Contains("WARN  Botón «personalizado_1» [Forza] toque: sin tecla en simdash.json.", text);
        Assert.Contains("WARN  Botón «luces·WARN falso» [Forza] toque: no existe en esta botonera.", text);
        Assert.Contains("INFO  Botón «camara» [AC] toque: F1.", text);
    }

    [Fact]
    public void A_key_that_cannot_be_sent_is_logged_as_an_error()
    {
        string text = Capture(async () =>
        {
            await using var svc = new ActionService(Parse(SimDashConfig.DefaultActions()), [], Game.Ac, new FailingSender(), null, 20, 1000);
            svc.Handle(1, "luces", ActionPhase.Tap);
        });
        Assert.Contains("ERROR Error ejecutando «luces» (L): SendInput solo aceptó 0 de 1 pulsaciones", text);
    }

    [Fact]
    public void Forza_logs_isRaceOn_changes_but_not_every_frame()
    {
        long now = 0;
        string text = Capture(() =>
        {
            var src = new ForzaUdpSource("127.0.0.1", 0, () => now);
            var frame = new RawFrame();
            void Send(int raceOn)
            {
                var p = ForzaPacketTests.Build(324, ForzaPacketReader.HorizonDashAt, isRaceOn: raceOn, gear: 2, handBrake: 0, speed: 20);
                src.OnPacket(p);
                for (int i = 0; i < 30; i++) { src.TryRead(ref frame); now += 33; }
            }
            Send(1);
            Send(1);
            Send(0);
            Send(1);
            src.Dispose();
            return Task.CompletedTask;
        });
        var lines = text.Split('\n').Where(l => l.Contains("Forza: IsRaceOn")).ToList(); // (aparte, el aviso de consola «llegan datos con IsRaceOn = 0»)
        Assert.Equal(3, lines.Count);
        Assert.Contains("IsRaceOn = 1 en el primer paquete leído", lines[0]);
        Assert.Contains("IsRaceOn 1 → 0", lines[1]);
        Assert.Contains("IsRaceOn 0 → 1", lines[2]);
    }

    [Fact]
    public void Bad_forza_packets_are_logged_with_a_limit()
    {
        string text = Capture(() =>
        {
            var src = new ForzaUdpSource("127.0.0.1", 0);
            for (int i = 0; i < 500; i++) src.OnPacket(new byte[12]);
            src.Dispose();
            return Task.CompletedTask;
        });
        var lines = text.Split('\n').Where(l => l.Contains("paquete raro")).ToList();
        Assert.Equal(5, lines.Count);
        Assert.Contains("Van 1 desde el arranque", lines[0]);
    }

    [Fact]
    public void Turned_off_it_writes_nothing_and_detail_adds_debug_lines()
    {
        Assert.Equal("", Capture(() => { Log.File("hola"); return Task.CompletedTask; }, new LogConfig { Enabled = false }));
        Assert.Null(Log.FilePath);
        string detail = Capture(() => { Log.Debug("detalle"); Log.File("info"); return Task.CompletedTask; }, new LogConfig { Level = FileLogLevel.Debug });
        Assert.Contains("DEBUG detalle", detail);
        string info = Capture(() => { Log.Debug("detalle"); Log.File("info"); return Task.CompletedTask; });
        Assert.DoesNotContain("detalle", info);
        Assert.Contains("INFO  info", info);
    }
}
