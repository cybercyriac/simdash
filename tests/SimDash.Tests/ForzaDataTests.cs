using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SimDash.Telemetry;

namespace SimDash.Tests;

/// <summary>
/// Todos los campos de Data Out, comprobados contra la captura real de FH6, lo que llega al móvil para los paneles de
/// Forza, y el volcado/reenvío opcionales.
/// </summary>
public class ForzaDataTests
{
    internal static List<byte[]> RealPackets() =>
        ForzaDump.ReadFile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "fh6-gamepass-324.bin"));

    private static JsonElement Frame(in ForzaPacket p)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer)) ForzaWire.WriteFrame(w, p, 0, null, null);
        return JsonDocument.Parse(buffer.WrittenMemory).RootElement.Clone();
    }

    private static double[] Arr(JsonElement f, string name) => f.GetProperty(name).EnumerateArray().Select(e => e.GetDouble()).ToArray();

    [Fact]
    public void Fixture_reads_back_with_the_dump_reader()
    {
        var packets = RealPackets();
        Assert.Equal(60, packets.Count);
        Assert.All(packets, b => Assert.Equal(ForzaPacketReader.HorizonLength, b.Length));
    }

    [Fact]
    public void Real_fh6_packet_every_sled_field()
    {
        Assert.True(ForzaPacketReader.TryRead(RealPackets()[0], out var p));
        Assert.Equal(-0.0235f, p.AngularVelocityX, 0.0001f);
        Assert.Equal(-0.0338f, p.AngularVelocityY, 0.0001f);
        Assert.Equal(-2.9884f, p.Yaw, 0.0001f);
        Assert.Equal(0.0183f, p.Pitch, 0.0001f);
        Assert.Equal(-0.0293f, p.Roll, 0.0001f);
        Assert.Equal([0.5484f, 0.5472f, 0.5641f, 0.5671f], Four(p.SuspensionTravel), new Near(0.0001f));
        Assert.Equal([0.2955f, 0.2774f, 0.2449f, 0.2289f], Four(p.TireSlipRatio), new Near(0.0001f));
        Assert.Equal([38.1228f, 38.1344f, 34.0713f, 34.082f], Four(p.WheelRotationSpeed), new Near(0.001f));
        Assert.Equal([0f, 0f, 0f, 0f], Four(p.WheelOnRumbleStrip));
        Assert.Equal([0f, 0f, 0f, 0f], Four(p.WheelInPuddleDepth));
        Assert.Equal([-0.0126f, -0.013f, -0.0164f, -0.0174f], Four(p.TireSlipAngle), new Near(0.0001f));
        Assert.Equal([0.2957f, 0.2777f, 0.2454f, 0.2295f], Four(p.TireCombinedSlip), new Near(0.0001f));
        Assert.Equal([-0.0538f, -0.0542f, 0.0038f, 0.0048f], Four(p.SuspensionTravelMeters), new Near(0.0001f));
    }

    [Fact]
    public void Real_fh6_packet_horizon_and_dash_extras()
    {
        Assert.True(ForzaPacketReader.TryRead(RealPackets()[0], out var p));
        Assert.Equal(48, p.CarGroup);
        Assert.Equal(0f, p.SmashableVelDiff);
        Assert.Equal(2721.807f, p.PositionX, 0.001f);
        Assert.Equal(515.944f, p.PositionY, 0.001f);
        Assert.Equal(6442.274f, p.PositionZ, 0.001f);
        Assert.Equal(691850.56f, p.Power, 1f);   // 692 kW
        Assert.Equal(2171.6f, p.Torque, 0.1f);
        Assert.Equal(29.988f, p.Boost, 0.001f);
        Assert.Equal(-149.05f, p.DistanceTraveled, 0.01f);
        Assert.Equal(56, p.NormalizedDrivingLine);
        Assert.Equal(0, p.NormalizedAIBrakeDifference);
    }

    [Fact]
    public void Phone_gets_slip_suspension_power_torque_and_steer()
    {
        Assert.True(ForzaPacketReader.TryRead(RealPackets()[0], out var p));
        var f = Frame(p);
        Assert.Equal([0.3, 0.28, 0.25, 0.23], Arr(f, "sl"));
        Assert.Equal([0.55, 0.55, 0.56, 0.57], Arr(f, "su"));
        Assert.Equal(692, f.GetProperty("kw").GetDouble());
        Assert.Equal(2172, f.GetProperty("nm").GetDouble());
        Assert.Equal(-0.01, f.GetProperty("str").GetDouble());
        Assert.Equal(2.07, f.GetProperty("turbo").GetDouble()); // 30 psi
        Assert.Equal([0, 0, 0, 0], Arr(f, "tp"));               // Data Out no tiene presiones: nunca se inventan
    }

    [Fact]
    public void Sled_only_has_slip_and_suspension_but_no_power()
    {
        Assert.True(ForzaPacketReader.TryRead(RealPackets()[0], out var horizon));
        var sled = ForzaPacketReader.Write(horizon, ForzaLayout.Sled);
        Assert.True(ForzaPacketReader.TryRead(sled, out var p));
        var f = Frame(p);
        Assert.Equal(0.3, Arr(f, "sl")[0]);
        Assert.False(f.TryGetProperty("kw", out _));
        Assert.False(f.TryGetProperty("str", out _));
    }

    [Fact]
    public void Wire_clamps_garbage()
    {
        var p = new ForzaPacket { Layout = ForzaLayout.Horizon, HasDash = true, Power = float.NaN, Torque = float.PositiveInfinity };
        p.TireCombinedSlip[0] = float.NaN;
        p.TireCombinedSlip[1] = 500;
        p.SuspensionTravel[0] = 3;
        p.SuspensionTravel[1] = -1;
        var f = Frame(p);
        Assert.Equal([0, 50, 0, 0], Arr(f, "sl"));
        Assert.Equal([1, 0, 0, 0], Arr(f, "su"));
        Assert.Equal(0, f.GetProperty("kw").GetDouble());
        Assert.Equal(0, f.GetProperty("nm").GetDouble());
    }

    [Theory]
    [InlineData(ForzaLayout.Horizon)]
    [InlineData(ForzaLayout.MotorsportDash)]
    [InlineData(ForzaLayout.Motorsport2023)]
    public void Write_and_read_round_trip_every_field(ForzaLayout layout)
    {
        var p = new ForzaPacket
        {
            AngularVelocityX = 0.1f, AngularVelocityY = 0.2f, AngularVelocityZ = 0.3f, Yaw = 1.5f, Pitch = -0.1f, Roll = 0.05f,
            CarGroup = 12, SmashableVelDiff = 3, SmashableMass = 40,
            PositionX = 100, PositionY = 20, PositionZ = -300, DistanceTraveled = 1234,
            Steer = -90, NormalizedDrivingLine = 30, NormalizedAIBrakeDifference = -20, Speed = 10,
        };
        for (int w = 0; w < 4; w++)
        {
            p.SuspensionTravel[w] = 0.1f * w; p.TireSlipRatio[w] = 0.2f * w; p.WheelRotationSpeed[w] = 30 + w;
            p.WheelOnRumbleStrip[w] = w % 2; p.WheelInPuddleDepth[w] = 0.05f * w; p.SurfaceRumble[w] = 0.3f * w;
            p.TireSlipAngle[w] = -0.1f * w; p.TireCombinedSlip[w] = 0.4f * w; p.SuspensionTravelMeters[w] = 0.01f * w;
        }
        Assert.True(ForzaPacketReader.TryRead(ForzaPacketReader.Write(p, layout), out var r));
        Assert.Equal((p.AngularVelocityY, p.Yaw, p.Roll), (r.AngularVelocityY, r.Yaw, r.Roll));
        Assert.Equal((p.PositionX, p.PositionZ, p.DistanceTraveled), (r.PositionX, r.PositionZ, r.DistanceTraveled));
        Assert.Equal((p.Steer, p.NormalizedDrivingLine, p.NormalizedAIBrakeDifference), (r.Steer, r.NormalizedDrivingLine, r.NormalizedAIBrakeDifference));
        Assert.Equal(Four(p.SuspensionTravel), Four(r.SuspensionTravel));
        Assert.Equal(Four(p.TireSlipRatio), Four(r.TireSlipRatio));
        Assert.Equal(Four(p.WheelRotationSpeed), Four(r.WheelRotationSpeed));
        Assert.Equal(Four(p.WheelOnRumbleStrip), Four(r.WheelOnRumbleStrip));
        Assert.Equal(Four(p.WheelInPuddleDepth), Four(r.WheelInPuddleDepth));
        Assert.Equal(Four(p.SurfaceRumble), Four(r.SurfaceRumble));
        Assert.Equal(Four(p.TireSlipAngle), Four(r.TireSlipAngle));
        Assert.Equal(Four(p.TireCombinedSlip), Four(r.TireCombinedSlip));
        Assert.Equal(Four(p.SuspensionTravelMeters), Four(r.SuspensionTravelMeters));
        // Los 12 bytes propios de Horizon solo existen en Horizon.
        Assert.Equal(layout == ForzaLayout.Horizon ? (12, 3f, 40f) : (0, 0f, 0f), (r.CarGroup, r.SmashableVelDiff, r.SmashableMass));
    }

    [Fact]
    public void Demo_forza_invents_slip_suspension_and_power()
    {
        using var src = new DemoForzaSource(new DemoSource());
        var frame = new RawFrame();
        Assert.True(src.TryRead(ref frame));
        var p = frame.Forza;
        for (int w = 0; w < 4; w++)
        {
            Assert.True(p.TireCombinedSlip[w] > 0);
            Assert.InRange(p.SuspensionTravel[w], 0f, 1f);
        }
        Assert.NotEqual(0f, p.Torque);
    }

    // ---- Resumen de campos

    [Fact]
    public void Summary_of_the_real_capture_says_what_comes_and_what_is_zero()
    {
        var rows = ForzaFieldSummary.Rows(RealPackets()).ToDictionary(r => r.Name);
        Assert.Equal(60, rows["CurrentEngineRpm"].NonZero);
        Assert.Equal(60, rows["TireCombinedSlip ×4"].NonZero);
        Assert.Equal(60, rows["Power"].NonZero);
        Assert.Equal(60, rows["CarGroup"].NonZero);
        Assert.Equal(0, rows["WheelOnRumbleStrip ×4"].NonZero);
        Assert.Equal(0, rows["Brake"].NonZero);
        Assert.Equal(0, rows["BestLap"].NonZero);
        Assert.Equal(43, rows["Steer"].NonZero);
        Assert.Equal(-1, rows["Steer"].Min);
        Assert.Equal(2, rows["Steer"].Max);
        Assert.DoesNotContain(rows.Keys, k => k.Contains("Pressure", StringComparison.OrdinalIgnoreCase));

        string text = ForzaFieldSummary.Build(RealPackets(), idlePackets: 7);
        Assert.Contains("60 paquetes", text);
        Assert.Contains("7 paquetes de menú", text);
        Assert.Contains("A 700 · #4175", text);
        Assert.Contains("presión de neumáticos", text);
        Assert.Contains("siempre 0", text);
    }

    [Fact]
    public void Summary_skips_dash_rows_for_sled_packets()
    {
        Assert.True(ForzaPacketReader.TryRead(RealPackets()[0], out var p));
        var rows = ForzaFieldSummary.Rows([ForzaPacketReader.Write(p, ForzaLayout.Sled)]);
        Assert.Contains(rows, r => r.Name == "TireCombinedSlip ×4");
        Assert.DoesNotContain(rows, r => r.Name == "Speed" || r.Name == "CarGroup");
    }

    // ---- Volcado

    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "simdash-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static byte[] MenuPacket()
    {
        var b = new byte[ForzaPacketReader.HorizonLength];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 12345); // en los menús FH6 solo manda el reloj
        return b;
    }

    [Fact]
    public void Dump_keeps_the_first_n_live_packets_and_writes_the_summary()
    {
        string dir = TempDir();
        try
        {
            var real = RealPackets();
            using var dump = new ForzaDump(dir, 3, new DateTime(2026, 5, 1, 12, 0, 0));
            Assert.EndsWith("forza-muestras-20260501-120000.bin", dump.BinPath);
            Assert.False(dump.Add(MenuPacket()));
            Assert.False(dump.Add(new byte[10]));
            Assert.False(dump.Add(real[0]));
            Assert.False(dump.Add(real[1]));
            Assert.True(dump.Add(real[2]));
            Assert.True(dump.Done);
            Assert.False(dump.Add(real[3]));

            var back = ForzaDump.ReadFile(dump.BinPath);
            Assert.Equal(3, back.Count);
            Assert.Equal(real[2], back[2]);
            string summary = File.ReadAllText(dump.SummaryPath);
            Assert.Contains("3 paquetes", summary);
            Assert.Contains("1 paquetes de menú", summary);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Dump_closed_early_keeps_what_it_has()
    {
        string dir = TempDir();
        try
        {
            var dump = new ForzaDump(dir, 100);
            dump.Add(RealPackets()[0]);
            dump.Dispose();
            Assert.Single(ForzaDump.ReadFile(dump.BinPath));
            Assert.True(File.Exists(dump.SummaryPath));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Dump_reader_stops_at_a_truncated_record()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "corto.bin");
            var p = RealPackets()[0];
            var bytes = new byte[2 + p.Length + 2 + 10];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)p.Length);
            p.CopyTo(bytes, 2);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2 + p.Length), 324);
            File.WriteAllBytes(path, bytes);
            Assert.Single(ForzaDump.ReadFile(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- Reenvío

    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1:5301")]
    [InlineData("127.0.0.1", "localhost:5301")]  // no es una IP: error, no bucle
    [InlineData("0.0.0.0", "10.20.30.37:5301")]
    public void Forward_refuses_a_loop_or_a_bad_address(string listenHost, string spec)
    {
        Assert.Null(ForzaForwarder.TryCreate(spec, listenHost, 5301, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Forward_empty_is_off_without_error()
    {
        Assert.Null(ForzaForwarder.TryCreate("", "127.0.0.1", 5301, out var error));
        Assert.Null(error);
        Assert.Null(ForzaForwarder.TryCreate(null, "127.0.0.1", 5301, out error));
        Assert.Null(error);
    }

    [Fact]
    public void Forward_sends_every_packet_as_it_came()
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.ReceiveTimeout = 3000;
        int port = ((IPEndPoint)listener.LocalEndPoint!).Port;

        using var src = new ForzaUdpSource("127.0.0.1", 0);
        src.Forward = ForzaForwarder.TryCreate($"127.0.0.1:{port}", "127.0.0.1", 5301, out var error);
        Assert.Null(error);
        Assert.NotNull(src.Forward);

        var real = RealPackets()[5];
        src.OnPacket(real);
        src.OnPacket(new byte[12]); // lo que simdash no entiende también se reenvía: la otra app decide

        var buffer = new byte[2048];
        int n = listener.Receive(buffer);
        Assert.Equal(real, buffer.AsSpan(0, n).ToArray());
        Assert.Equal(12, listener.Receive(buffer));
    }

    // ---- Opciones

    [Fact]
    public void Config_defaults_and_clamps()
    {
        var c = new SimDashConfig();
        Assert.Equal("", c.Forza.Forward);
        Assert.Equal(0, c.Forza.DumpPackets);
        c.Forza.Forward = null!;
        c.Forza.DumpPackets = -5;
        c.Normalized();
        Assert.Equal("", c.Forza.Forward);
        Assert.Equal(0, c.Forza.DumpPackets);

        var json = JsonSerializer.Serialize(new SimDashConfig(), SimDashConfig.JsonOptions);
        Assert.Contains("\"reenviar\"", json);
        Assert.Contains("\"volcarPaquetes\"", json);
    }

    [Fact]
    public void Cli_dump_and_summary_options()
    {
        Assert.Equal(Cli.DefaultDumpPackets, Cli.Parse(["--volcar-forza"]).DumpForza);
        Assert.Equal(50, Cli.Parse(["--volcar-forza", "50"]).DumpForza);
        var c = Cli.Parse(["--volcar-forza", "--juego", "forza"]);
        Assert.Equal(Cli.DefaultDumpPackets, c.DumpForza);
        Assert.Equal(GameMode.Forza, c.Game);
        Assert.NotNull(Cli.Parse(["--volcar-forza", "0"]).Error);
        Assert.NotNull(Cli.Parse(["--volcar-forza", "muchos"]).Error);
        Assert.Null(Cli.Parse([]).DumpForza);
        Assert.Equal("f.bin", Cli.Parse(["--forza-resumen", "f.bin"]).SummaryFile);
        Assert.NotNull(Cli.Parse(["--forza-resumen"]).Error);
    }

    private static float[] Four(Float4 f) => [f[0], f[1], f[2], f[3]];

    private sealed class Near(float tolerance) : IEqualityComparer<float>
    {
        public bool Equals(float a, float b) => Math.Abs(a - b) <= tolerance;
        public int GetHashCode(float v) => 0;
    }
}
