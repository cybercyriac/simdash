using System.Buffers;
using System.Text.Json;
using SimDash.Telemetry;
using SimDash.Web;

namespace SimDash.Tests;

/// <summary>
/// Pestaña Drift, lo que hace el PC: ángulo con la velocidad en ejes del coche (umbral de velocidad, suavizado),
/// conversión de Forza y AC al convenio común, el mensaje {"t":"drift"}, el módulo «drift» y la reproducción de
/// volcados de Forza. La lógica de la pantalla (zona, contravolante, avisos, resúmenes) se prueba con node:
/// tools/drift.test.mjs.
/// </summary>
public class DriftTests
{
    private static readonly DriftConfig Defaults = new();

    private static DriftInput Moving(float kmh, float angleDeg, float steer = 0)
    {
        float v = kmh / 3.6f, a = angleDeg * MathF.PI / 180;
        return new DriftInput { Lateral = v * MathF.Sin(a), Longitudinal = v * MathF.Cos(a), Steer = steer };
    }

    [Theory]
    [InlineData(0f, 10f, 0f)]
    [InlineData(10f, 10f, 45f)]
    [InlineData(-10f, 10f, -45f)]
    [InlineData(5f, 0f, 90f)]
    [InlineData(0.01f, -10f, 179.94f)]
    public void Raw_angle_is_atan2_of_lateral_over_longitudinal(float lateral, float longitudinal, float expected) =>
        Assert.Equal(expected, DriftAngle.RawAngle(lateral, longitudinal), 1);

    [Fact]
    public void Under_the_speed_threshold_the_angle_is_zero()
    {
        var d = new DriftAngle(Defaults);
        d.Update(Moving(15, 40), 0.033);
        Assert.False(d.Valid);
        Assert.Equal(0, d.Angle);
        d.Update(Moving(25, 40), 0.033);
        Assert.True(d.Valid);
        Assert.Equal(40, d.Angle, 1); // recién pasado el umbral: sin arrastrar el cero
    }

    [Fact]
    public void The_threshold_has_hysteresis_so_it_does_not_flicker()
    {
        var d = new DriftAngle(Defaults);
        d.Update(Moving(21, 30), 0.033);
        Assert.True(d.Valid);
        d.Update(Moving(Defaults.MinSpeedKmh - 1, 30), 0.033);
        Assert.True(d.Valid, "un poco por debajo del umbral sigue valiendo");
        d.Update(Moving(Defaults.MinSpeedKmh - DriftAngle.HysteresisKmh - 1, 30), 0.033);
        Assert.False(d.Valid);
    }

    [Fact]
    public void Smoothing_follows_a_step_in_about_its_time_constant()
    {
        var d = new DriftAngle(new DriftConfig { SmoothingMs = 80 });
        d.Update(Moving(80, 0), 0.033);
        d.Update(Moving(80, 40), 0.033);
        Assert.InRange(d.Angle, 5, 25); // un fotograma: va de camino, no salta
        for (int i = 0; i < 10; i++) d.Update(Moving(80, 40), 0.033);
        Assert.Equal(40, d.Angle, 0);

        var raw = new DriftAngle(new DriftConfig { SmoothingMs = 0 });
        raw.Update(Moving(80, 0), 0.033);
        raw.Update(Moving(80, 40), 0.033);
        Assert.Equal(40, raw.Angle, 1);
    }

    [Fact]
    public void Smoothing_takes_the_short_way_round_when_spinning_backwards()
    {
        var d = new DriftAngle(Defaults);
        d.Update(Moving(60, 178), 0.033);
        d.Update(Moving(60, -178), 0.033);
        Assert.True(MathF.Abs(d.Angle) > 175, $"de 178° a −178° son 4°, no 356° (va {d.Angle})");
    }

    [Fact]
    public void Forza_converts_to_the_common_convention()
    {
        var p = new ForzaPacket
        {
            HasDash = true, VelocityX = 10, VelocityZ = 10, AngularVelocityY = -1.2f, Steer = 127, Accel = 255, HandBrake = 51,
        };
        p.TireCombinedSlip[2] = 1.4f;
        p.TireCombinedSlip[3] = float.NaN;
        var i = DriftInput.FromForza(in p);
        Assert.Equal(45, DriftAngle.RawAngle(i.Lateral, i.Longitudinal), 1); // velocidad hacia la derecha = ángulo positivo
        Assert.Equal(1, i.Steer);                                               // volante a la derecha = positivo
        Assert.Equal(1, i.Throttle);
        Assert.Equal(0.2f, i.Handbrake!.Value, 3);
        Assert.Equal(1.4f, i.SlipRearLeft);
        Assert.Equal(0, i.SlipRearRight); // NaN → 0
        Assert.Equal(-1.2f, i.YawRate);

        var sled = DriftInput.FromForza(new ForzaPacket { VelocityZ = 20 });
        Assert.Null(sled.Steer);     // formato «Sled»: sin dirección ni pedales
        Assert.Null(sled.Handbrake);
    }

    [Fact]
    public void Ac_converts_to_the_common_convention()
    {
        var p = new AcPhysics { SteerAngle = -0.5f, Gas = 0.7f };
        p.LocalVelocity[0] = -10; // X de AC hacia la izquierda: −10 = hacia la derecha
        p.LocalVelocity[2] = 10;
        p.LocalAngularVel[1] = 0.8f;
        p.SlipAngle[2] = -12;
        p.SlipAngle[3] = 4;
        var i = DriftInput.FromAc(in p);
        Assert.Equal(45, DriftAngle.RawAngle(i.Lateral, i.Longitudinal), 1);
        Assert.Equal(-0.5f, i.Steer);
        Assert.Null(i.Handbrake);
        Assert.Equal(12 / DriftInput.AcPeakSlipAngleDeg, i.SlipRearLeft);
        Assert.Equal(4 / DriftInput.AcPeakSlipAngleDeg, i.SlipRearRight);

        var old = DriftInput.FromAc(new AcPhysics());
        Assert.Null(old.SlipRearLeft); // un AC sin slipAngle: sin barras (el móvil usa el ángulo)
    }

    [Fact]
    public void Real_fh6_capture_driving_straight_reads_close_to_zero()
    {
        // La captura real es una salida en recta (~63–89 km/h): el ángulo tiene que quedarse en casi 0 y valer.
        var d = new DriftAngle(Defaults);
        int n = 0;
        foreach (var raw in ForzaDump.ReadFile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "fh6-gamepass-324.bin")))
        {
            Assert.True(ForzaPacketReader.TryRead(raw, out var p));
            var input = DriftInput.FromForza(in p);
            d.Update(in input, 1 / 60.0);
            Assert.True(d.Valid);
            Assert.InRange(d.Angle, -1, 1);
            Assert.NotNull(input.Steer);
            Assert.InRange(input.SlipRearLeft!.Value, 0, 1); // en recta, con agarre
            n++;
        }
        Assert.Equal(60, n);
    }

    private static JsonElement Wire(Game game, DriftInput input, DriftAngle angle)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer)) DriftWire.Write(w, game, in input, angle);
        Assert.Equal("drift", ClientHub.KindOf(buffer.WrittenSpan));
        return JsonDocument.Parse(buffer.WrittenMemory).RootElement.Clone();
    }

    [Fact]
    public void Wire_message_has_the_fields_the_phone_reads()
    {
        var input = Moving(72, 30, 0.6f) with { Throttle = 0.8f, Handbrake = 0, SlipRearLeft = 1.2f, SlipRearRight = 1.1f, YawRate = -0.5f };
        var d = new DriftAngle(Defaults);
        d.Update(in input, 0.033);
        var m = Wire(Game.Forza, input, d);
        Assert.Equal("forza", m.GetProperty("gm").GetString());
        Assert.Equal(1, m.GetProperty("v").GetInt32());
        Assert.Equal(30, m.GetProperty("a").GetDouble(), 0);
        Assert.Equal(28.6, m.GetProperty("yr").GetDouble(), 1); // valor absoluto, en °/s
        Assert.Equal(72, m.GetProperty("spd").GetDouble(), 0);
        Assert.Equal(0.6, m.GetProperty("str").GetDouble(), 3);
        Assert.Equal(0.8, m.GetProperty("thr").GetDouble(), 2);
        Assert.Equal(0, m.GetProperty("hbk").GetDouble());
        Assert.Equal(1.2, m.GetProperty("rl").GetDouble(), 2);
        Assert.Equal(1.1, m.GetProperty("rr").GetDouble(), 2);

        var ac = Wire(Game.Ac, new DriftInput { Longitudinal = 3 }, new DriftAngle(Defaults));
        Assert.Equal("ac", ac.GetProperty("gm").GetString());
        Assert.Equal(0, ac.GetProperty("v").GetInt32());
        foreach (var missing in new[] { "str", "hbk", "rl", "rr" }) Assert.False(ac.TryGetProperty(missing, out _), missing);
    }

    [Fact]
    public void The_drift_module_can_be_switched_off_per_phone()
    {
        Assert.Contains("drift", DevicePairing.Modules);
        var muted = ClientHub.MutedKinds(new HashSet<string> { "drift" });
        Assert.Contains("drift", muted);
        Assert.DoesNotContain("tel", muted);
        Assert.DoesNotContain("drift", ClientHub.MutedKinds(new HashSet<string> { "conduccion" }));
    }

    [Fact]
    public void Config_defaults_and_out_of_range_values()
    {
        var c = new SimDashConfig();
        Assert.True(c.Drift.Enabled);
        Assert.Equal(20, c.Drift.MinSpeedKmh);
        Assert.Equal(80, c.Drift.SmoothingMs);
        var json = """{ "drift": { "velocidadMinKmh": -5, "suavizadoMs": 99999 } }""";
        var parsed = JsonSerializer.Deserialize<SimDashConfig>(json, SimDashConfig.JsonOptions)!.Normalized();
        Assert.Equal(0, parsed.Drift.MinSpeedKmh);
        Assert.Equal(1000, parsed.Drift.SmoothingMs);
        var nulled = JsonSerializer.Deserialize<SimDashConfig>("""{ "drift": null }""", SimDashConfig.JsonOptions)!.Normalized();
        Assert.NotNull(nulled.Drift);
    }

    [Fact]
    public void Replay_plays_a_dump_at_its_own_pace_and_loops()
    {
        double now = 0;
        var packets = ForzaDump.ReadFile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "fh6-gamepass-324.bin"));
        var replay = new ForzaReplaySource(packets, () => now);
        Assert.Equal(60, replay.Count);
        Assert.InRange(replay.LengthMs, 900, 1100); // 60 paquetes a ~60 por segundo

        var frame = new RawFrame();
        Assert.True(replay.TryRead(ref frame));
        Assert.Equal(Game.Forza, frame.Game);
        Assert.Equal(Game.Forza, replay.ActiveGame);
        uint first = frame.Forza.TimestampMs;

        now = 500;
        replay.TryRead(ref frame);
        Assert.InRange(frame.Forza.TimestampMs - first, 450u, 520u);
        now = replay.LengthMs + 1; // vuelta a empezar
        replay.TryRead(ref frame);
        Assert.Equal(first, frame.Forza.TimestampMs);
    }

    [Fact]
    public void Replay_needs_at_least_one_live_packet()
    {
        Assert.Throws<ArgumentException>(() => new ForzaReplaySource([new byte[ForzaPacketReader.HorizonLength]]));
    }

    [Fact]
    public void Cli_replay_option()
    {
        var c = Cli.Parse(["--reproducir-forza", "f.bin"]);
        Assert.Equal("f.bin", c.ReplayFile);
        Assert.True(c.Demo);
        Assert.True(c.DemoForza);
        Assert.Equal("g.bin", Cli.Parse(["--replay-forza", "g.bin"]).ReplayFile);
        Assert.NotNull(Cli.Parse(["--reproducir-forza"]).Error);
    }
}
