using System.Buffers.Binary;
using System.Text.Json;
using SimDash.Telemetry;

namespace SimDash.Tests;

/// <summary>
/// Captura real de Forza Horizon 6 (versión Xbox/Game Pass para PC, Data Out a 127.0.0.1): los 60 últimos paquetes de
/// una salida de carrera, cada uno precedido de su longitud (2 bytes little-endian). Todos miden 324 bytes. No lleva
/// datos personales: solo telemetría del coche (número de coche 4175, clase A 700, AWD, V8).
/// </summary>
public class ForzaRealCaptureTests
{
    private static List<byte[]> Packets()
    {
        var all = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "fh6-gamepass-324.bin"));
        var list = new List<byte[]>();
        for (int o = 0; o < all.Length;)
        {
            int n = BinaryPrimitives.ReadUInt16LittleEndian(all.AsSpan(o));
            list.Add(all.AsSpan(o + 2, n).ToArray());
            o += 2 + n;
        }
        return list;
    }

    [Fact]
    public void Every_packet_is_a_324_byte_horizon_packet()
    {
        var packets = Packets();
        Assert.Equal(60, packets.Count);
        uint lastTs = 0;
        foreach (var bytes in packets)
        {
            Assert.Equal(ForzaPacketReader.HorizonLength, bytes.Length);
            Assert.True(ForzaPacketReader.TryRead(bytes, out var p));
            Assert.Equal(ForzaLayout.Horizon, p.Layout);
            Assert.False(p.Guessed);
            Assert.True(p.HasDash);
            Assert.True(p.HasLiveData);
            Assert.Equal(1, p.IsRaceOn);
            Assert.True(p.TimestampMs >= lastTs);
            lastTs = p.TimestampMs;
            // La velocidad del Dash cuadra con el vector velocidad del Sled: el Dash está donde debe (byte 244).
            float sled = MathF.Sqrt(p.VelocityX * p.VelocityX + p.VelocityY * p.VelocityY + p.VelocityZ * p.VelocityZ);
            Assert.InRange(p.Speed - sled, -0.05f, 0.05f);
            Assert.InRange(p.Gear, 1, 10);
            Assert.InRange(p.Fuel, 0f, 1f);
        }
    }

    [Fact]
    public void First_packet_field_by_field()
    {
        Assert.True(ForzaPacketReader.TryRead(Packets()[0], out var p));
        Assert.Equal(9686968u, p.TimestampMs);
        Assert.Equal(5200f, p.EngineMaxRpm, 0.01f);
        Assert.Equal(900f, p.EngineIdleRpm, 0.01f);
        Assert.Equal(3049f, p.CurrentEngineRpm, 1f);
        Assert.Equal((4175, 3, 700, 2, 8), (p.CarOrdinal, p.CarClass, p.CarPerformanceIndex, p.DrivetrainType, p.NumCylinders));
        Assert.Equal("A", p.ClassLetter);
        Assert.Equal(17.54f, p.Speed, 0.01f);               // 63 km/h
        Assert.Equal(3.22f, p.AccelerationZ, 0.01f);        // acelerando: 0,33 G
        Assert.Equal(124.0f, p.TireTemp[0], 0.1f);          // °F → 51 °C
        Assert.Equal(109.5f, p.TireTemp[2], 0.1f);
        Assert.Equal(1f, p.Fuel);
        Assert.Equal(0f, p.BestLap);
        Assert.Equal(0f, p.LastLap);
        Assert.Equal(2.285f, p.CurrentLap, 0.001f);
        Assert.Equal(p.CurrentLap, p.CurrentRaceTime, 0.001f);
        Assert.Equal((0, 8), (p.LapNumber, p.RacePosition));
        Assert.Equal(((byte)246, (byte)0, (byte)0, (byte)0, (byte)2), (p.Accel, p.Brake, p.Clutch, p.HandBrake, p.Gear));
        Assert.Equal(-1, p.Steer);
    }

    [Fact]
    public void Phone_frame_from_the_real_packet()
    {
        Assert.True(ForzaPacketReader.TryRead(Packets()[0], out var p));
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer)) ForzaWire.WriteFrame(w, p, 0, null, null);
        var f = JsonDocument.Parse(buffer.WrittenMemory).RootElement;
        Assert.Equal(1, f.GetProperty("on").GetInt32());
        Assert.Equal("forza", f.GetProperty("gm").GetString());
        Assert.Equal(63.1, f.GetProperty("spd").GetDouble());
        Assert.Equal(2, f.GetProperty("g").GetInt32());
        Assert.Equal(3049, f.GetProperty("rpm").GetInt32());
        Assert.Equal(5200, f.GetProperty("mrpm").GetInt32()); // luces de cambio sobre 5200 rpm (70 % = 3640, cambio 94 % = 4888)
        Assert.Equal(ForzaWire.MaxRpmFromPacket, f.GetProperty("mrs").GetInt32());
        Assert.Equal(0.96, f.GetProperty("thr").GetDouble());
        Assert.Equal(0, f.GetProperty("brk").GetDouble());
        Assert.Equal(100, f.GetProperty("fuel").GetDouble());
        Assert.Equal("%", f.GetProperty("fu").GetString());
        Assert.Equal(8, f.GetProperty("pos").GetInt32());
        Assert.Equal(0, f.GetProperty("laps").GetInt32());
        Assert.Equal(2285, f.GetProperty("cur").GetInt32());
        Assert.Equal(0, f.GetProperty("best").GetInt32());
        Assert.Equal([51, 51, 43, 43], f.GetProperty("tt").EnumerateArray().Select(e => e.GetDouble()));
        Assert.Equal(0.33, f.GetProperty("gz").GetDouble());
        Assert.Equal(-0.04, f.GetProperty("gx").GetDouble());
    }

    [Fact]
    public void The_real_stream_drives_the_phone_through_the_source()
    {
        using var src = new ForzaUdpSource("127.0.0.1", 0);
        var frame = new RawFrame();
        foreach (var packet in Packets())
        {
            src.OnPacket(packet);
            Assert.True(src.TryRead(ref frame));
            Assert.Equal(Game.Forza, frame.Game);
        }
        Assert.Equal(4196f, frame.Forza.CurrentEngineRpm, 1f);
    }

    [Fact]
    public void Fh6_outside_a_race_sends_race_off_while_driving_and_still_counts()
    {
        // El fallo visto con FH6: conduciendo en libre llega IsRaceOn = 0 y el móvil se quedaba en «on»: 0.
        var packet = Packets()[^1];
        BinaryPrimitives.WriteInt32LittleEndian(packet, 0);
        using var src = new ForzaUdpSource("127.0.0.1", 0);
        var frame = new RawFrame();
        src.OnPacket(packet);
        Assert.True(src.TryRead(ref frame));
        Assert.Equal(0, frame.Forza.IsRaceOn);
        Assert.Equal(2, frame.Forza.PhoneGear);
    }

    [Theory]
    [InlineData(5, 850, "S2")]
    [InlineData(6, 950, "R")]   // FH6: clase R nueva
    [InlineData(6, 999, "X")]   // FH4/FH5: el 6 era X
    [InlineData(7, 999, "X")]   // FH6: X es el 7
    public void Horizon_class_letters(int cls, int pi, string expected)
    {
        var packet = Packets()[0];
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(216), cls);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(220), pi);
        ForzaPacketReader.TryRead(packet, out var p);
        Assert.Equal(expected, p.ClassLetter);
    }
}
