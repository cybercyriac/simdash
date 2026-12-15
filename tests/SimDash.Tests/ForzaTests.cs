using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SimDash.Telemetry;
using SimDash.Themes;
using SimDash.Web;

namespace SimDash.Tests;

/// <summary>
/// Forza «Data Out». Los paquetes se construyen a mano, byte a byte en los offsets de la documentación oficial
/// (FH6: Sled 0–231, 12 bytes de Horizon en 232–243, Dash desde 244; FM: Dash desde 232), sin usar el escritor de
/// simdash, para que un offset mal puesto en el lector no se «compense» con el mismo error al escribir.
/// </summary>
public class ForzaPacketTests
{
    /// <summary>Un paquete con valores reconocibles: Dash en <paramref name="dashAt"/> (232 Motorsport, 244 Horizon).</summary>
    internal static byte[] Build(int length, int? dashAt, int isRaceOn = 1, byte gear = 3, byte handBrake = 0, float speed = 30f)
    {
        var b = new byte[length];
        I32(b, 0, isRaceOn);
        U32(b, 4, 123456);
        F32(b, 8, 8500f);  // EngineMaxRpm
        F32(b, 12, 900f);  // EngineIdleRpm
        F32(b, 16, 6123.4f); // CurrentEngineRpm
        F32(b, 20, -4.905f); // AccelerationX (−0,5 G)
        F32(b, 24, 0.1f);
        F32(b, 28, 9.81f);  // AccelerationZ (1 G)
        F32(b, 32, 0f);
        F32(b, 36, 0f);
        F32(b, 40, speed);   // VelocityZ: coincide con Speed
        I32(b, 212, 3412);  // CarOrdinal
        I32(b, 216, 3);     // CarClass
        I32(b, 220, 800);   // CarPerformanceIndex
        I32(b, 224, 2);     // DrivetrainType (AWD)
        I32(b, 228, 6);     // NumCylinders
        if (dashAt is not int o) return b;

        if (o == 244)
        {
            U32(b, 232, 17);    // CarGroup (FH6)
            F32(b, 236, 0.5f);  // SmashableVelDiff
            F32(b, 240, 80f);   // SmashableMass
        }
        F32(b, o + 0, 1234f); F32(b, o + 4, 56f); F32(b, o + 8, -789f); // Position
        F32(b, o + 12, speed);          // Speed (m/s)
        F32(b, o + 16, 250000f);        // Power
        F32(b, o + 20, 480f);           // Torque
        F32(b, o + 24, 176f);           // TireTempFL: 80 °C
        F32(b, o + 28, 185f);           // FR: 85 °C
        F32(b, o + 32, 167f);           // RL: 75 °C
        F32(b, o + 36, 194f);           // RR: 90 °C
        F32(b, o + 40, 14.5038f);       // Boost: 1 bar
        F32(b, o + 44, 0.42f);          // Fuel
        F32(b, o + 48, 5432f);          // DistanceTraveled
        F32(b, o + 52, 92.345f);        // BestLap
        F32(b, o + 56, 93.5f);          // LastLap
        F32(b, o + 60, 41.25f);         // CurrentLap
        F32(b, o + 64, 600f);           // CurrentRaceTime
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o + 68), 4); // LapNumber
        b[o + 70] = 2;      // RacePosition
        b[o + 71] = 255;    // Accel
        b[o + 72] = 51;     // Brake (0,2)
        b[o + 73] = 0;      // Clutch
        b[o + 74] = handBrake;
        b[o + 75] = gear;
        b[o + 76] = unchecked((byte)(sbyte)-64); // Steer
        b[o + 77] = 10; b[o + 78] = unchecked((byte)(sbyte)-5);
        if (length >= 331 && o == 232)
        {
            F32(b, 311, 0.1f); F32(b, 315, 0.2f); F32(b, 319, 0.3f); F32(b, 323, 0.4f); // TireWear
            I32(b, 327, 860); // TrackOrdinal
        }
        return b;
    }

    private static void I32(byte[] b, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), v);
    private static void U32(byte[] b, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), v);
    private static void F32(byte[] b, int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at), v);

    private static void AssertDash(in ForzaPacket p)
    {
        Assert.True(p.HasDash);
        Assert.Equal(1, p.IsRaceOn);
        Assert.Equal(123456u, p.TimestampMs);
        Assert.Equal(8500f, p.EngineMaxRpm);
        Assert.Equal(900f, p.EngineIdleRpm);
        Assert.Equal(6123.4f, p.CurrentEngineRpm);
        Assert.Equal((3412, 3, 800, 2, 6), (p.CarOrdinal, p.CarClass, p.CarPerformanceIndex, p.DrivetrainType, p.NumCylinders));
        Assert.Equal(30f, p.Speed);
        Assert.Equal(250000f, p.Power);
        Assert.Equal(480f, p.Torque);
        Assert.Equal([176f, 185f, 167f, 194f], [p.TireTemp[0], p.TireTemp[1], p.TireTemp[2], p.TireTemp[3]]);
        Assert.Equal(0.42f, p.Fuel);
        Assert.Equal(5432f, p.DistanceTraveled);
        Assert.Equal((92.345f, 93.5f, 41.25f, 600f), (p.BestLap, p.LastLap, p.CurrentLap, p.CurrentRaceTime));
        Assert.Equal((4, 2), (p.LapNumber, p.RacePosition));
        Assert.Equal(((byte)255, (byte)51, (byte)0, (byte)0, (byte)3), (p.Accel, p.Brake, p.Clutch, p.HandBrake, p.Gear));
        Assert.Equal(-64, p.Steer);
        Assert.Equal(3, p.PhoneGear);
    }

    [Fact]
    public void Horizon_324_bytes_has_the_dash_after_the_12_horizon_bytes()
    {
        Assert.True(ForzaPacketReader.TryRead(Build(324, 244), out var p));
        Assert.Equal(ForzaLayout.Horizon, p.Layout);
        Assert.False(p.Guessed);
        Assert.Equal(324, p.Length);
        AssertDash(p);
        Assert.False(p.HasTireWear);
        Assert.Equal("A", p.ClassLetter); // Horizon: D C B A S1 S2 X
    }

    [Fact]
    public void Motorsport_2023_331_bytes_has_the_dash_right_after_sled_plus_tyre_wear_and_track()
    {
        Assert.True(ForzaPacketReader.TryRead(Build(331, 232), out var p));
        Assert.Equal(ForzaLayout.Motorsport2023, p.Layout);
        Assert.False(p.Guessed);
        AssertDash(p);
        Assert.True(p.HasTireWear);
        Assert.Equal([0.1f, 0.2f, 0.3f, 0.4f], [p.TireWear[0], p.TireWear[1], p.TireWear[2], p.TireWear[3]]);
        Assert.Equal(860, p.TrackOrdinal);
        Assert.Equal("B", p.ClassLetter); // Motorsport: E D C B A S R P X
    }

    [Fact]
    public void Motorsport_7_dash_311_bytes()
    {
        Assert.True(ForzaPacketReader.TryRead(Build(311, 232), out var p));
        Assert.Equal(ForzaLayout.MotorsportDash, p.Layout);
        AssertDash(p);
    }

    [Fact]
    public void Sled_232_bytes_has_engine_and_car_but_no_dash()
    {
        Assert.True(ForzaPacketReader.TryRead(Build(232, null, speed: 25f), out var p));
        Assert.Equal(ForzaLayout.Sled, p.Layout);
        Assert.False(p.HasDash);
        Assert.Equal(6123.4f, p.CurrentEngineRpm);
        Assert.Equal(3412, p.CarOrdinal);
        Assert.Equal(25f, p.SpeedMs, 3); // del vector velocidad
        Assert.Equal(0, p.PhoneGear);
        Assert.Equal(0f, p.Fuel);
    }

    [Theory]
    [InlineData(340, 244, ForzaLayout.Horizon)]        // Horizon con 16 bytes más al final
    [InlineData(323, 244, ForzaLayout.Horizon)]        // el FH5 de 323 bytes del foro (sin el byte de relleno)
    [InlineData(335, 232, ForzaLayout.Motorsport2023)] // Motorsport con algo más al final
    [InlineData(330, 232, ForzaLayout.MotorsportDash)] // Motorsport sin desgaste completo
    public void Unknown_lengths_are_read_with_the_layout_that_makes_sense(int length, int dashAt, ForzaLayout expected)
    {
        Assert.True(ForzaPacketReader.TryRead(Build(length, dashAt), out var p));
        Assert.True(p.Guessed);
        Assert.Equal(expected, p.Layout);
        AssertDash(p);
    }

    [Fact]
    public void Unknown_length_between_sled_and_dash_is_read_as_sled_and_too_short_is_rejected()
    {
        Assert.True(ForzaPacketReader.TryRead(Build(260, null), out var p));
        Assert.Equal(ForzaLayout.Sled, p.Layout);
        Assert.True(p.Guessed);
        Assert.False(ForzaPacketReader.TryRead(new byte[231], out _));
        Assert.False(ForzaPacketReader.TryRead([], out _));
    }

    [Theory]
    [InlineData(0, -1)] // marcha atrás
    [InlineData(11, 0)] // punto muerto
    [InlineData(1, 1)]
    [InlineData(10, 10)]
    public void Gears_map_to_the_phone(byte gear, int expected)
    {
        ForzaPacketReader.TryRead(Build(324, 244, gear: gear), out var p);
        Assert.Equal(expected, p.PhoneGear);
    }

    [Fact]
    public void Writer_round_trips_every_layout()
    {
        ForzaPacketReader.TryRead(Build(331, 232), out var src);
        foreach (var layout in Enum.GetValues<ForzaLayout>())
        {
            var bytes = ForzaPacketReader.Write(src, layout);
            Assert.True(ForzaPacketReader.TryRead(bytes, out var back));
            Assert.Equal(layout, back.Layout);
            Assert.Equal(src.CurrentEngineRpm, back.CurrentEngineRpm);
            if (layout != ForzaLayout.Sled) Assert.Equal((src.Gear, src.Fuel, src.LapNumber), (back.Gear, back.Fuel, back.LapNumber));
        }
        Assert.Equal(324, ForzaPacketReader.Write(src, ForzaLayout.Horizon).Length);
    }
}

public class ForzaWireTests
{
    private static JsonElement Frame(byte[] packet, int observedMax = 0)
    {
        Assert.True(ForzaPacketReader.TryRead(packet, out var p));
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer)) ForzaWire.WriteFrame(w, p, observedMax, null, null);
        return JsonDocument.Parse(buffer.WrittenMemory).RootElement.Clone();
    }

    [Fact]
    public void Frame_has_everything_the_phone_reads_with_forza_values()
    {
        var f = Frame(ForzaPacketTests.Build(324, 244, handBrake: 255));
        Assert.Equal("tel", f.GetProperty("t").GetString());
        Assert.Equal(1, f.GetProperty("on").GetInt32());
        Assert.Equal("forza", f.GetProperty("gm").GetString());
        Assert.Equal(108, f.GetProperty("spd").GetDouble()); // 30 m/s
        Assert.Equal(3, f.GetProperty("g").GetInt32());
        Assert.Equal(6123, f.GetProperty("rpm").GetInt32());
        Assert.Equal(8500, f.GetProperty("mrpm").GetInt32()); // las RPM máximas reales del paquete
        Assert.Equal(ForzaWire.MaxRpmFromPacket, f.GetProperty("mrs").GetInt32());
        Assert.Equal(1, f.GetProperty("thr").GetDouble());
        Assert.Equal(0.2, f.GetProperty("brk").GetDouble());
        Assert.Equal(1, f.GetProperty("hbk").GetDouble());
        Assert.Equal(42, f.GetProperty("fuel").GetDouble());
        Assert.Equal(100, f.GetProperty("fmax").GetDouble());
        Assert.Equal("%", f.GetProperty("fu").GetString());
        Assert.Equal((41250, 93500, 92345), (f.GetProperty("cur").GetInt32(), f.GetProperty("last").GetInt32(), f.GetProperty("best").GetInt32()));
        Assert.Equal((4, 2), (f.GetProperty("laps").GetInt32(), f.GetProperty("pos").GetInt32()));
        Assert.Equal(JsonValueKind.Null, f.GetProperty("d").ValueKind);
        Assert.Equal([80, 85, 75, 90], f.GetProperty("tt").EnumerateArray().Select(e => e.GetDouble()));
        Assert.Equal(-0.5, f.GetProperty("gx").GetDouble());
        Assert.Equal(1, f.GetProperty("gz").GetDouble());
        Assert.Equal(1, f.GetProperty("turbo").GetDouble());
        Assert.False(f.TryGetProperty("sled", out _));
    }

    [Fact]
    public void Nothing_from_csp_or_lights_and_the_arrays_are_still_there()
    {
        var f = Frame(ForzaPacketTests.Build(324, 244));
        Assert.Equal(0, f.GetProperty("csp").GetInt32());
        // Los campos de la app de CSP no van: el móvil ya trata su ausencia como «apagado».
        foreach (var k in new[] { "lt", "hb", "tl", "tr", "hz", "bp", "hn", "tci", "absi", "lim", "xa", "wp", "wpm", "tcm", "tcms", "absm", "absms" })
            Assert.False(f.TryGetProperty(k, out _), k);
        foreach (var k in new[] { "tc", "abs", "pit", "inpit", "flag" }) Assert.Equal(0, f.GetProperty(k).GetInt32());
        // El móvil lee t.tt[i] y t.tp[i] sin comprobar: tienen que estar, con 4 valores.
        foreach (var k in new[] { "tt", "tp", "tw", "bt" }) Assert.Equal(4, f.GetProperty(k).GetArrayLength());
        Assert.All(f.GetProperty("tp").EnumerateArray(), e => Assert.Equal(0, e.GetDouble()));
    }

    [Fact]
    public void Sled_only_frame_still_works_and_says_so()
    {
        var f = Frame(ForzaPacketTests.Build(232, null, speed: 10f));
        Assert.Equal(1, f.GetProperty("sled").GetInt32());
        Assert.Equal(36, f.GetProperty("spd").GetDouble());
        Assert.Equal(0, f.GetProperty("g").GetInt32());
        Assert.Equal(0, f.GetProperty("fmax").GetDouble());
        Assert.Equal(4, f.GetProperty("tt").GetArrayLength());
    }

    [Fact]
    public void Without_max_rpm_in_the_packet_uses_the_highest_seen()
    {
        var packet = ForzaPacketTests.Build(324, 244);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(8), 0);
        var f = Frame(packet, observedMax: 7300);
        Assert.Equal(7300, f.GetProperty("mrpm").GetInt32());
        Assert.Equal(ForzaWire.MaxRpmObserved, f.GetProperty("mrs").GetInt32());
    }

    [Fact]
    public void Garbage_floats_do_not_break_the_json()
    {
        var packet = ForzaPacketTests.Build(324, 244);
        for (int at = 8; at < 44; at += 4) BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(at), float.NaN);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(244 + 12), float.PositiveInfinity);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(244 + 60), float.NaN);
        var f = Frame(packet);
        Assert.Equal(0, f.GetProperty("cur").GetInt32());
        Assert.Equal(0, f.GetProperty("rpm").GetInt32());
    }

    [Fact]
    public void Car_label_and_info()
    {
        ForzaPacketReader.TryRead(ForzaPacketTests.Build(324, 244), out var p);
        Assert.Equal("A 800 · #3412", ForzaWire.CarLabel(p));
        Assert.Equal("forza_3412", ForzaWire.CarId(p));
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer)) { w.WriteStartObject(); ForzaWire.WriteCar(w, p); w.WriteEndObject(); }
        var fz = JsonDocument.Parse(buffer.WrittenMemory).RootElement.GetProperty("forza");
        Assert.Equal("A", fz.GetProperty("cls").GetString());
        Assert.Equal(800, fz.GetProperty("pi").GetInt32());
        Assert.Equal("horizon", fz.GetProperty("fmt").GetString());
    }
}

public class ForzaSourceTests
{
    private sealed class FakeClock { public long Now = 100_000; public long Get() => Now; }

    [Fact]
    public void Latest_packet_is_read_until_it_goes_stale()
    {
        var clock = new FakeClock();
        using var src = new ForzaUdpSource("127.0.0.1", 0, clock.Get);
        var frame = new RawFrame();
        Assert.False(src.TryRead(ref frame));

        src.OnPacket(ForzaPacketTests.Build(324, 244));
        Assert.True(src.TryRead(ref frame));
        Assert.Equal(Game.Forza, frame.Game);
        Assert.False(frame.CspAlive);
        Assert.Equal(3412, frame.Forza.CarOrdinal);

        clock.Now += ForzaUdpSource.StaleMs + 1; // pausa/menú de FH6: deja de mandar
        Assert.False(src.TryRead(ref frame));
        Assert.True(src.HeardWithin(GameSelector.ForzaHoldMs));
    }

    [Fact]
    public void Menu_packets_and_short_packets_are_not_driving()
    {
        var clock = new FakeClock();
        using var src = new ForzaUdpSource("127.0.0.1", 0, clock.Get);
        var frame = new RawFrame();
        var menu = new byte[324]; // FH4/FH5 en los menús: IsRaceOn = 0 y todo a cero
        src.OnPacket(menu);
        Assert.False(src.TryRead(ref frame));
        Assert.True(src.HeardWithin(1000)); // pero Forza está ahí (para el modo automático)

        using var other = new ForzaUdpSource("127.0.0.1", 0, clock.Get);
        other.OnPacket(new byte[100]);
        Assert.False(other.TryRead(ref frame));
        Assert.False(other.HeardWithin(1000));
    }

    [Fact]
    public void Unknown_lengths_still_drive_the_phone()
    {
        using var src = new ForzaUdpSource("127.0.0.1", 0);
        var frame = new RawFrame();
        src.OnPacket(ForzaPacketTests.Build(340, 244));
        Assert.True(src.TryRead(ref frame));
        Assert.True(frame.Forza.Guessed);
        Assert.Equal(ForzaLayout.Horizon, frame.Forza.Layout);
        Assert.Equal(0.42f, frame.Forza.Fuel);
    }

    [Fact]
    public async Task Receives_real_udp_on_loopback()
    {
        using var src = new ForzaUdpSource("127.0.0.1", 0);
        Assert.True(src.Start());
        Assert.NotEqual(0, src.Port);
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        var packet = ForzaPacketTests.Build(324, 244);
        var frame = new RawFrame();
        var until = DateTime.UtcNow.AddSeconds(5);
        bool ok = false;
        while (!ok && DateTime.UtcNow < until)
        {
            await udp.SendAsync(packet, new IPEndPoint(IPAddress.Loopback, src.Port), TestContext.Current.CancellationToken);
            await Task.Delay(20, TestContext.Current.CancellationToken);
            ok = src.TryRead(ref frame);
        }
        Assert.True(ok);
        Assert.Equal(6123.4f, frame.Forza.CurrentEngineRpm);
    }

    [Fact]
    public void A_busy_port_is_retried_without_throwing()
    {
        using var first = new ForzaUdpSource("127.0.0.1", 0);
        Assert.True(first.Start());
        var clock = new FakeClock();
        using var second = new ForzaUdpSource("127.0.0.1", first.Port, clock.Get);
        Assert.False(second.Start());
        var frame = new RawFrame();
        Assert.False(second.TryRead(ref frame));
    }

    [Fact]
    public void Bad_ip_falls_back_to_loopback()
    {
        using var src = new ForzaUdpSource("no-es-una-ip", 0);
        Assert.Equal("127.0.0.1", src.Address);
    }

    private sealed class FakeAc : ITelemetrySource
    {
        public bool Running;
        public int Reads;
        public bool TryRead(ref RawFrame frame) { Reads++; frame.Game = Game.Forza; /* el selector debe corregirlo */ return Running; }
        public void Dispose() { }
    }

    [Fact]
    public void Auto_reads_forza_while_it_sends_and_ac_otherwise()
    {
        var clock = new FakeClock();
        var ac = new FakeAc { Running = true };
        using var forza = new ForzaUdpSource("127.0.0.1", 0, clock.Get);
        using var sel = new GameSelector(ac, forza, GameMode.Auto);
        var frame = new RawFrame();

        Assert.True(sel.TryRead(ref frame));
        Assert.Equal(Game.Ac, frame.Game);

        forza.OnPacket(ForzaPacketTests.Build(324, 244));
        Assert.True(sel.TryRead(ref frame));
        Assert.Equal(Game.Forza, frame.Game);
        int acReads = ac.Reads;

        clock.Now += ForzaUdpSource.StaleMs + 1; // Forza en pausa: nada, pero sin saltar a AC todavía
        Assert.False(sel.TryRead(ref frame));
        Assert.Equal(acReads, ac.Reads);

        clock.Now += GameSelector.ForzaHoldMs; // Forza cerrado: vuelta a AC
        Assert.True(sel.TryRead(ref frame));
        Assert.Equal(Game.Ac, frame.Game);
    }

    [Fact]
    public void Forza_open_in_a_menu_stays_the_active_game_until_it_closes_or_ac_sends()
    {
        var clock = new FakeClock();
        var ac = new FakeAc { Running = false };
        string? process = null;
        int looks = 0;
        using var forza = new ForzaUdpSource("127.0.0.1", 0, clock.Get);
        using var sel = new GameSelector(ac, forza, GameMode.Auto, () => { looks++; return process; }, clock.Get);
        var frame = new RawFrame();

        Assert.False(sel.TryRead(ref frame));
        Assert.Equal(Game.Ac, sel.ActiveGame); // nada abierto: esperando a AC, como siempre

        // Conduciendo en FH6: llegan paquetes.
        process = "forzahorizon6";
        clock.Now += GameSelector.ProcessCheckMs;
        forza.OnPacket(ForzaPacketTests.Build(324, 244));
        Assert.True(sel.TryRead(ref frame));
        Assert.Equal(Game.Forza, sel.ActiveGame);

        // Menú o pausa: sin paquetes mucho rato, pero el juego sigue abierto → Forza sigue activo (su botonera).
        clock.Now += GameSelector.ForzaHoldMs + 60_000;
        Assert.False(sel.TryRead(ref frame));
        Assert.Equal(Game.Forza, sel.ActiveGame);
        Assert.Equal("forzahorizon6", sel.ForzaProcessName);

        // El proceso no se busca en cada lectura (30 por segundo), solo cada ProcessCheckMs.
        int before = looks;
        for (int i = 0; i < 30; i++) { clock.Now += 33; sel.TryRead(ref frame); }
        Assert.True(looks - before <= 1, $"{looks - before} búsquedas");

        // AC manda datos: gana AC aunque Forza siga abierto.
        ac.Running = true;
        Assert.True(sel.TryRead(ref frame));
        Assert.Equal(Game.Ac, frame.Game);
        Assert.Equal(Game.Ac, sel.ActiveGame);

        // AC se cierra con Forza aún abierto: vuelve a Forza.
        ac.Running = false;
        Assert.False(sel.TryRead(ref frame));
        Assert.Equal(Game.Forza, sel.ActiveGame);

        // Forza se cierra: AC (esperando).
        process = null;
        clock.Now += GameSelector.ProcessCheckMs;
        Assert.False(sel.TryRead(ref frame));
        Assert.Equal(Game.Ac, sel.ActiveGame);
    }

    [Theory]
    [InlineData("forzahorizon6", true)]
    [InlineData("ForzaHorizon5", true)]
    [InlineData("ForzaHorizon4", true)]
    [InlineData("ForzaMotorsport7", true)]
    [InlineData("forza_steamworks_release_final", true)]
    [InlineData("forza_gaming.desktop.x64_release_final", true)]
    [InlineData("simdash", false)]
    [InlineData("SimHub", false)]
    [InlineData("forzatelemetry", false)]
    public void Forza_processes_are_recognised_by_name(string name, bool forza) =>
        Assert.Equal(forza, ForzaProcess.IsForzaName(name));

    [Fact]
    public void Forced_modes_ignore_the_other_game()
    {
        var clock = new FakeClock();
        var ac = new FakeAc { Running = true };
        using var forza = new ForzaUdpSource("127.0.0.1", 0, clock.Get);
        forza.OnPacket(ForzaPacketTests.Build(324, 244));
        var frame = new RawFrame();

        using var onlyAc = new GameSelector(ac, null, GameMode.Ac);
        Assert.True(onlyAc.TryRead(ref frame));
        Assert.Equal(Game.Ac, frame.Game);

        using var onlyForza = new GameSelector(null, forza, GameMode.Forza);
        Assert.True(onlyForza.TryRead(ref frame));
        Assert.Equal(Game.Forza, frame.Game);
        clock.Now += 60_000;
        Assert.False(onlyForza.TryRead(ref frame));
    }

    [Fact]
    public void Forza_demo_goes_through_the_real_reader()
    {
        var demo = new DemoSource();
        using var src = new DemoForzaSource(demo);
        var frame = new RawFrame();
        Assert.True(src.TryRead(ref frame));
        Assert.Equal(Game.Forza, frame.Game);
        Assert.False(frame.CspAlive);
        Assert.Equal(ForzaLayout.Horizon, frame.Forza.Layout);
        Assert.Equal(324, frame.Forza.Length);
        Assert.Equal(DemoSource.Cars[0].MaxRpm, frame.Forza.EngineMaxRpm);
        Assert.InRange(frame.Forza.Fuel, 0.01f, 1f);
        Assert.Equal(DemoForzaSource.FirstOrdinal, frame.Forza.CarOrdinal);
        Assert.InRange(frame.Forza.PhoneGear, 1, 6);

        demo.NextCar(null);
        Assert.True(src.TryRead(ref frame));
        Assert.Equal(DemoForzaSource.FirstOrdinal + 1, frame.Forza.CarOrdinal);
    }
}

public class ForzaConfigAndThemeTests
{
    [Fact]
    public void Defaults_are_auto_and_port_5301()
    {
        var cfg = new SimDashConfig();
        Assert.Equal(GameMode.Auto, cfg.Game);
        Assert.True(cfg.Forza.Enabled);
        Assert.Equal("127.0.0.1", cfg.Forza.Host);
        Assert.Equal(5301, cfg.Forza.Port);
        var json = JsonSerializer.Serialize(cfg, SimDashConfig.JsonOptions);
        Assert.Contains("\"juego\": \"auto\"", json);
        Assert.Contains("\"forza\": {", json);
    }

    [Theory]
    [InlineData("forza", GameMode.Forza)]
    [InlineData("ac", GameMode.Ac)]
    [InlineData("auto", GameMode.Auto)]
    public void Game_can_be_forced_in_simdash_json(string value, GameMode expected)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, $$"""{ "juego": "{{value}}", "forza": { "activo": false, "puerto": 20777 } }""");
            var cfg = SimDashConfig.LoadOrCreate(path, out _);
            Assert.Equal(expected, cfg.Game);
            Assert.False(cfg.Forza.Enabled);
            Assert.Equal(20777, cfg.Forza.Port);
            Assert.Equal("127.0.0.1", cfg.Forza.Host);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Null_forza_section_falls_back_and_a_bad_game_is_a_readable_error()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """{ "forza": null }""");
            Assert.Equal(5301, SimDashConfig.LoadOrCreate(path, out _).Forza.Port);
            File.WriteAllText(path, """{ "forza": { "ip": null } }""");
            Assert.Equal("127.0.0.1", SimDashConfig.LoadOrCreate(path, out _).Forza.Host);
            File.WriteAllText(path, """{ "juego": "gran_turismo" }""");
            Assert.Throws<ConfigException>(() => SimDashConfig.LoadOrCreate(path, out _));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Command_line_game_options()
    {
        var c = Cli.Parse(["--juego", "forza"]);
        Assert.Null(c.Error);
        Assert.Equal(GameMode.Forza, c.Game);
        Assert.False(c.Demo);
        var d = Cli.Parse(["--demo-forza"]);
        Assert.True(d.Demo && d.DemoForza);
        Assert.NotNull(Cli.Parse(["--juego", "gt7"]).Error);
    }

    [Fact]
    public void Forza_cars_get_the_default_theme_with_their_own_reason_and_can_be_pinned()
    {
        var resolver = new ThemeResolver(ThemeCatalogTests.Builtin());
        var choice = resolver.Resolve("forza_3412", null);
        Assert.Equal((ThemeResolver.Default, ThemeWhy.ForzaCode), (choice.Reason, choice.Why.Code));
        Assert.Null(choice.Brand.Label);
        Assert.True(ThemeResolver.IsForzaId("forza_3412"));
        Assert.False(ThemeResolver.IsForzaId("forza_horizon_mod_car")); // un coche de AC que se llame así sigue siendo de AC
        Assert.False(ThemeResolver.IsForzaId("forza_"));

        var path = Path.Combine(Path.GetTempPath(), $"simdash-{Guid.NewGuid():N}.json");
        try
        {
            var config = SimDashConfig.LoadOrCreate(path, out _);
            var svc = new ThemeService(ThemeCatalogTests.Builtin(), new DemoSource(), config, path, new ClientHub(), demo: true);
            svc.OnCarChanged("forza_3412", lookupUi: false);
            Assert.Equal("defecto", svc.Current.Theme.Id);
            Assert.Null(svc.HandleCommand("elegir", "porsche"));
            Assert.Null(svc.HandleCommand("fijar", null));
            Assert.Contains("\"forza_3412\": \"porsche\"", File.ReadAllText(path));
            svc.OnCarChanged("forza_999", lookupUi: false);
            Assert.Equal("defecto", svc.Current.Theme.Id);
            svc.OnCarChanged("forza_3412", lookupUi: false);
            Assert.Equal(("porsche", ThemeResolver.Pinned), (svc.Current.Theme.Id, svc.Current.Reason));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Demo_and_ac_frames_say_they_are_ac()
    {
        var frame = new RawFrame { Game = Game.Forza };
        new DemoSource().TryRead(ref frame);
        Assert.Equal(Game.Ac, frame.Game);
    }
}
