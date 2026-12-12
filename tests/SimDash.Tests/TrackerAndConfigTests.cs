using System.Text.Json;
using SimDash.Telemetry;

namespace SimDash.Tests;

public class DeltaTrackerTests
{
    /// <summary>Recorre una vuelta a ritmo constante: <paramref name="lapMs"/> de principio a fin.</summary>
    private static List<int?> DriveLap(DeltaTracker d, int lap, int lapMs, int lastLapMs, int steps = 400, float from = 0f)
    {
        var deltas = new List<int?>();
        for (int i = 0; i < steps; i++)
        {
            float pos = from + (1 - from) * i / steps;
            int t = (int)(lapMs * pos);
            deltas.Add(d.Update(lap, pos, t, lastLapMs));
        }
        return deltas;
    }

    [Fact]
    public void No_delta_until_a_full_lap_is_done_then_compares_at_the_same_point()
    {
        var d = new DeltaTracker();
        Assert.All(DriveLap(d, 0, 80_000, 0), x => Assert.Null(x));

        // Segunda vuelta un 5 % más lenta: el delta crece hasta ~+4 s al final.
        var deltas = DriveLap(d, 1, 84_000, lastLapMs: 80_000);
        Assert.All(deltas.Skip(1), x => Assert.NotNull(x));
        Assert.InRange(deltas[200]!.Value, 1900, 2100);
        Assert.InRange(deltas[^1]!.Value, 3800, 4100);
        Assert.Equal(80_000, d.BestReferenceMs);
    }

    [Fact]
    public void A_faster_lap_becomes_the_new_reference()
    {
        var d = new DeltaTracker();
        DriveLap(d, 0, 80_000, 0);
        DriveLap(d, 1, 78_000, 80_000);
        var third = DriveLap(d, 2, 79_000, 78_000);
        Assert.Equal(78_000, d.BestReferenceMs);
        Assert.InRange(third[200]!.Value, 400, 600);
    }

    [Fact]
    public void Out_lap_from_the_pits_does_not_count()
    {
        var d = new DeltaTracker();
        DriveLap(d, 0, 30_000, 0, from: 0.6f); // sale de boxes a mitad de vuelta
        Assert.All(DriveLap(d, 1, 80_000, lastLapMs: 30_000), x => Assert.Null(x));
        Assert.Null(d.BestReferenceMs);
    }

    [Fact]
    public void A_teleport_mid_lap_invalidates_it()
    {
        var d = new DeltaTracker();
        for (int i = 0; i < 100; i++) d.Update(0, i / 400f, i * 200, 0);
        for (int i = 300; i < 400; i++) d.Update(0, i / 400f, i * 200, 0); // salto de 0.25 a 0.75
        DriveLap(d, 1, 80_000, lastLapMs: 80_000);
        Assert.Null(d.BestReferenceMs);
    }
}

public class FuelTrackerTests
{
    [Fact]
    public void Consumption_per_100km_and_per_lap()
    {
        var f = new FuelTracker();
        float fuel = 50;
        // 100 km/h durante 36 s = 1 km, gastando 0,1 L → 10 L/100 km.
        for (int i = 0; i < 360; i++)
        {
            fuel -= 0.1f / 360;
            f.Update(0, fuel, 100, 0.1, lapStartedAtLine: true);
        }
        Assert.InRange(f.Per100Km!.Value, 9.5, 10.5);

        f.Update(1, fuel - 0.5f, 100, 0.1, true); // vuelta completa gastando 0,6 L en total
        Assert.InRange(f.PerLap!.Value, 0.55, 0.65);
    }

    [Fact]
    public void Refuelling_does_not_produce_negative_consumption()
    {
        var f = new FuelTracker();
        f.Update(0, 10, 100, 0.1, true);
        f.Update(0, 60, 100, 0.1, true); // repostaje
        for (int i = 0; i < 200; i++) f.Update(0, 60 - i * 0.0005f, 100, 0.1, true);
        Assert.True(f.Per100Km is null or >= 0);
        f.Update(1, 59.8f, 100, 0.1, true);
        Assert.Null(f.PerLap);
    }
}

public class ConfigTests
{
    [Fact]
    public void Default_config_round_trips_with_spanish_names()
    {
        var json = JsonSerializer.Serialize(new SimDashConfig(), SimDashConfig.JsonOptions);
        Assert.Contains("\"puerto\": 8080", json);
        Assert.Contains("\"modo\": \"mantener\"", json);
        Assert.Contains("\"teclas\": \"Alt+Left\"", json);

        var back = JsonSerializer.Deserialize<SimDashConfig>(json, SimDashConfig.JsonOptions)!;
        Assert.Equal(SimDashConfig.DefaultActions().Count, back.Actions.Count);
        Assert.Equal(ActionMode.Hold, back.Actions.Single(a => a.Id == "claxon").Mode);
    }

    [Fact]
    public void Hand_edited_config_with_comments_and_trailing_commas_loads()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                {
                  // puerto cambiado
                  "puerto": 9000,
                  "acciones": [
                    { "id": "luces", "nombre": "Luces", "teclas": "Ctrl+L", },
                  ],
                }
                """);
            var cfg = SimDashConfig.LoadOrCreate(path, out bool created);
            Assert.False(created);
            Assert.Equal(9000, cfg.Port);
            Assert.Equal("Ctrl+L", cfg.Actions.Single().Keys);
            Assert.Equal(ActionMode.Tap, cfg.Actions.Single().Mode);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Broken_json_gives_a_readable_error_with_the_line()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\n  \"puerto\": 80\n  \"https\": true\n}");
            var e = Assert.Throws<ConfigException>(() => SimDashConfig.LoadOrCreate(path, out _));
            Assert.Contains("línea 3", e.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Null_sections_fall_back_to_defaults_instead_of_crashing()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                { "obs": null, "retrovisor": { "zona": null }, "temas": { "porCoche": null }, "lucesCambio": null,
                  "mandoVirtual": null, "acciones": [ null, { "id": "luces", "nombre": null, "teclas": null } ] }
                """);
            var cfg = SimDashConfig.LoadOrCreate(path, out _);
            Assert.Equal("127.0.0.1", cfg.Obs.Host);
            Assert.NotNull(cfg.Mirror.Region);
            Assert.Empty(cfg.Themes.PerCar);
            Assert.NotNull(cfg.ShiftLights);
            Assert.NotNull(cfg.VirtualPad);
            var (actions, errors) = SimDash.Input.ActionDef.FromConfig(cfg.Actions);
            Assert.Empty(errors);
            Assert.Null(Assert.Single(actions).Combo);

            File.WriteAllText(path, """{ "acciones": null }""");
            Assert.Equal(SimDashConfig.DefaultActions().Count, SimDashConfig.LoadOrCreate(path, out _).Actions.Count);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("ks_toyota_supra_mkiv", "Toyota Supra MKIV")]
    [InlineData("shuto_revival_project_beta", "Shuto Revival Project Beta")]
    [InlineData("ks_bmw_m3_e30", "BMW M3 E30")]
    [InlineData("ks_mercedes_amg_gt3", "Mercedes AMG GT3")]
    [InlineData("", "")]
    public void Pretty_names(string id, string expected) =>
        Assert.Equal(expected, TelemetryService.PrettyName(id));
}
