using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SimDash.Telemetry;

/// <summary>
/// Volcado opcional de paquetes crudos de Forza (simdash.json → "forza" → "volcarPaquetes", o --volcar-forza N):
/// guarda los N primeros paquetes con el coche en marcha en simdash-datos/forza-muestras-FECHA.bin y, al llenarse,
/// un resumen de qué campos traen datos (forza-muestras-FECHA.txt). Sirve para ver qué manda un juego de verdad
/// sin quitarle el puerto a simdash. Los paquetes de menú (todo a 0) se cuentan pero no se guardan.
/// Formato del .bin: por paquete, 2 bytes con la longitud (little-endian) y luego el paquete tal cual.
/// </summary>
public sealed class ForzaDump : IDisposable
{
    private readonly Lock _gate = new();
    private readonly int _max;
    private FileStream? _file;
    private readonly List<byte[]> _packets = [];
    private long _idlePackets;

    public string BinPath { get; }
    public string SummaryPath => Path.ChangeExtension(BinPath, ".txt");
    public int Saved { get { lock (_gate) return _packets.Count; } }
    public bool Done { get; private set; }

    public ForzaDump(string folder, int max, DateTime? now = null)
    {
        _max = Math.Max(1, max);
        Directory.CreateDirectory(folder);
        BinPath = Path.Combine(folder, $"forza-muestras-{(now ?? DateTime.Now):yyyyMMdd-HHmmss}.bin");
        _file = new FileStream(BinPath, FileMode.Create, FileAccess.Write, FileShare.Read);
    }

    /// <summary>Un paquete recién llegado. Devuelve true justo cuando el volcado se completa.</summary>
    public bool Add(ReadOnlySpan<byte> data)
    {
        if (Done || data.Length is < ForzaPacketReader.SledLength or > ushort.MaxValue) return false;
        ForzaPacketReader.TryRead(data, out var p);
        lock (_gate)
        {
            if (Done || _file is null) return false;
            if (!p.HasLiveData) { _idlePackets++; return false; }
            Span<byte> len = stackalloc byte[2];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(len, (ushort)data.Length);
            _file.Write(len);
            _file.Write(data);
            _packets.Add(data.ToArray());
            if (_packets.Count < _max) return false;
            Finish();
            return true;
        }
    }

    private void Finish()
    {
        Done = true;
        _file?.Dispose();
        _file = null;
        File.WriteAllText(SummaryPath, ForzaFieldSummary.Build(_packets, _idlePackets), new UTF8Encoding(false));
    }

    /// <summary>Al cerrar simdash antes de llenarse: se guarda lo que haya (con su resumen).</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (Done) return;
            if (_packets.Count > 0) Finish();
            else { Done = true; _file?.Dispose(); _file = null; }
        }
    }

    /// <summary>Lee un .bin de volcado (o una captura con el mismo formato).</summary>
    public static List<byte[]> ReadFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var list = new List<byte[]>();
        int at = 0;
        while (at + 2 <= bytes.Length)
        {
            int n = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));
            at += 2;
            if (n == 0 || at + n > bytes.Length) break;
            list.Add(bytes.AsSpan(at, n).ToArray());
            at += n;
        }
        return list;
    }
}

/// <summary>
/// Reenvío opcional de cada paquete de Forza tal cual a otra IP:puerto (simdash.json → "forza" → "reenviar"),
/// para usar otra app de telemetría a la vez que simdash: el juego solo manda a un sitio.
/// </summary>
public sealed class ForzaForwarder : IDisposable
{
    private readonly Socket _socket;
    private readonly IPEndPoint _target;
    private bool _warned;

    public IPEndPoint Target => _target;

    private ForzaForwarder(IPEndPoint target)
    {
        _target = target;
        _socket = new Socket(target.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
    }

    /// <summary>
    /// "ip:puerto" → reenviador; null si está vacío. <paramref name="error"/> dice por qué no vale (mal escrito o
    /// el mismo puerto en el que escucha simdash, que haría un bucle).
    /// </summary>
    public static ForzaForwarder? TryCreate(string? spec, string listenHost, int listenPort, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(spec)) return null;
        if (!IPEndPoint.TryParse(spec.Trim(), out var ep) || ep.Port == 0)
        {
            error = $"«forza» → «reenviar» tiene que ser IP:puerto (por ejemplo 127.0.0.1:5302), no «{spec}».";
            return null;
        }
        bool sameHost = IPAddress.IsLoopback(ep.Address) || ep.Address.ToString() == listenHost || listenHost is "0.0.0.0" or "::";
        if (ep.Port == listenPort && sameHost)
        {
            error = $"«forza» → «reenviar» apunta al mismo puerto en el que escucha simdash ({listenPort}): sería un bucle. No se reenvía.";
            return null;
        }
        return new ForzaForwarder(ep);
    }

    public void Send(ReadOnlySpan<byte> data)
    {
        try
        {
            _socket.SendTo(data, SocketFlags.None, _target);
        }
        catch (SocketException e)
        {
            // Sin nadie escuchando, Windows puede contestar con ICMP «puerto inalcanzable»: no es un error de simdash.
            if (_warned) return;
            _warned = true;
            Log.File($"Forza: no puedo reenviar a {_target} ({e.SocketErrorCode}); sigo intentándolo sin avisar más.", FileLogLevel.Warn);
        }
    }

    public void Dispose() => _socket.Dispose();
}

/// <summary>
/// Resumen de un montón de paquetes: por campo, en cuántos viene algo distinto de 0 y entre qué valores.
/// </summary>
public static class ForzaFieldSummary
{
    private sealed record Field(string Name, string Unit, Func<ForzaPacket, float[]> Get, bool DashOnly = false, bool HorizonOnly = false);

    private static float[] W(Float4 f) => [f[0], f[1], f[2], f[3]];

    private static readonly Field[] Fields =
    [
        new("IsRaceOn", "0/1", p => [p.IsRaceOn]),
        new("TimestampMS", "ms", p => [p.TimestampMs]),
        new("EngineMaxRpm", "rpm", p => [p.EngineMaxRpm]),
        new("EngineIdleRpm", "rpm", p => [p.EngineIdleRpm]),
        new("CurrentEngineRpm", "rpm", p => [p.CurrentEngineRpm]),
        new("Acceleration X/Y/Z", "m/s²", p => [p.AccelerationX, p.AccelerationY, p.AccelerationZ]),
        new("Velocity X/Y/Z", "m/s", p => [p.VelocityX, p.VelocityY, p.VelocityZ]),
        new("AngularVelocity X/Y/Z", "rad/s", p => [p.AngularVelocityX, p.AngularVelocityY, p.AngularVelocityZ]),
        new("Yaw/Pitch/Roll", "rad", p => [p.Yaw, p.Pitch, p.Roll]),
        new("NormalizedSuspensionTravel ×4", "0–1", p => W(p.SuspensionTravel)),
        new("TireSlipRatio ×4", "norm.", p => W(p.TireSlipRatio)),
        new("WheelRotationSpeed ×4", "rad/s", p => W(p.WheelRotationSpeed)),
        new("WheelOnRumbleStrip ×4", "0/1", p => W(p.WheelOnRumbleStrip)),
        new("WheelInPuddleDepth ×4", "0–1", p => W(p.WheelInPuddleDepth)),
        new("SurfaceRumble ×4", "", p => W(p.SurfaceRumble)),
        new("TireSlipAngle ×4", "norm.", p => W(p.TireSlipAngle)),
        new("TireCombinedSlip ×4", "norm.", p => W(p.TireCombinedSlip)),
        new("SuspensionTravelMeters ×4", "m", p => W(p.SuspensionTravelMeters)),
        new("CarOrdinal", "", p => [p.CarOrdinal]),
        new("CarClass", "", p => [p.CarClass]),
        new("CarPerformanceIndex", "PI", p => [p.CarPerformanceIndex]),
        new("DrivetrainType", "0 FWD 1 RWD 2 AWD", p => [p.DrivetrainType]),
        new("NumCylinders", "", p => [p.NumCylinders]),
        new("CarGroup", "", p => [p.CarGroup], HorizonOnly: true),
        new("SmashableVelDiff", "", p => [p.SmashableVelDiff], HorizonOnly: true),
        new("SmashableMass", "", p => [p.SmashableMass], HorizonOnly: true),
        new("Position X/Y/Z", "m", p => [p.PositionX, p.PositionY, p.PositionZ], DashOnly: true),
        new("Speed", "m/s", p => [p.Speed], DashOnly: true),
        new("Power", "W", p => [p.Power], DashOnly: true),
        new("Torque", "N·m", p => [p.Torque], DashOnly: true),
        new("TireTemp ×4", "°F", p => W(p.TireTemp), DashOnly: true),
        new("Boost", "psi", p => [p.Boost], DashOnly: true),
        new("Fuel", "0–1", p => [p.Fuel], DashOnly: true),
        new("DistanceTraveled", "m", p => [p.DistanceTraveled], DashOnly: true),
        new("BestLap", "s", p => [p.BestLap], DashOnly: true),
        new("LastLap", "s", p => [p.LastLap], DashOnly: true),
        new("CurrentLap", "s", p => [p.CurrentLap], DashOnly: true),
        new("CurrentRaceTime", "s", p => [p.CurrentRaceTime], DashOnly: true),
        new("LapNumber", "", p => [p.LapNumber], DashOnly: true),
        new("RacePosition", "", p => [p.RacePosition], DashOnly: true),
        new("Accel", "0–255", p => [p.Accel], DashOnly: true),
        new("Brake", "0–255", p => [p.Brake], DashOnly: true),
        new("Clutch", "0–255", p => [p.Clutch], DashOnly: true),
        new("HandBrake", "0–255", p => [p.HandBrake], DashOnly: true),
        new("Gear", "0 R … 11 N", p => [p.Gear], DashOnly: true),
        new("Steer", "−127…127", p => [p.Steer], DashOnly: true),
        new("NormalizedDrivingLine", "−127…127", p => [p.NormalizedDrivingLine], DashOnly: true),
        new("NormalizedAIBrakeDifference", "−127…127", p => [p.NormalizedAIBrakeDifference], DashOnly: true),
    ];

    /// <summary>Una fila del resumen (para los tests).</summary>
    public readonly record struct Row(string Name, string Unit, int NonZero, int Total, float Min, float Max);

    public static List<Row> Rows(IReadOnlyList<byte[]> packets)
    {
        var parsed = new List<ForzaPacket>();
        foreach (var b in packets) if (ForzaPacketReader.TryRead(b, out var p)) parsed.Add(p);
        var rows = new List<Row>();
        foreach (var f in Fields)
        {
            int nonZero = 0, total = 0;
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (var p in parsed)
            {
                if (f.DashOnly && !p.HasDash || f.HorizonOnly && p.Layout != ForzaLayout.Horizon) continue;
                total++;
                bool any = false;
                foreach (var v in f.Get(p))
                {
                    if (!float.IsFinite(v)) continue;
                    if (v != 0) any = true;
                    min = Math.Min(min, v);
                    max = Math.Max(max, v);
                }
                if (any) nonZero++;
            }
            if (total > 0) rows.Add(new Row(f.Name, f.Unit, nonZero, total, min, max));
        }
        return rows;
    }

    public static string Build(IReadOnlyList<byte[]> packets, long idlePackets = 0)
    {
        var sb = new StringBuilder();
        var lengths = packets.GroupBy(b => b.Length).OrderBy(g => g.Key).Select(g => $"{g.Count()} de {g.Key} bytes");
        sb.AppendLine($"simdash: resumen de {packets.Count} paquetes de Forza Data Out ({string.Join(", ", lengths)}).");
        if (idlePackets > 0) sb.AppendLine($"Además llegaron {idlePackets} paquetes de menú/pausa (todo a 0 salvo TimestampMS), que no se guardan.");
        if (packets.Count > 0 && ForzaPacketReader.TryRead(packets[0], out var first))
            sb.AppendLine($"Coche: {ForzaWire.CarLabel(first)} ({ForzaWire.Describe(first)}).");
        sb.AppendLine();
        sb.AppendLine($"{"Campo",-32} {"Unidad",-18} {"≠ 0",9}  {"mín",12} {"máx",12}");
        foreach (var r in Rows(packets))
        {
            string range = r.NonZero == 0 ? $"{"siempre 0",25}" : $"{Num(r.Min),12} {Num(r.Max),12}";
            sb.AppendLine($"{r.Name,-32} {r.Unit,-18} {$"{r.NonZero}/{r.Total}",9}  {range}");
        }
        sb.AppendLine();
        sb.AppendLine("Data Out no tiene presión de neumáticos (ni temperatura de frenos, ni desgaste en Horizon): no es que venga a 0, es que no existe el campo.");
        return sb.ToString();
    }

    private static string Num(float v) => Math.Abs(v) >= 1000 || v == MathF.Round(v)
        ? v.ToString("0.#", CultureInfo.InvariantCulture)
        : v.ToString("0.####", CultureInfo.InvariantCulture);
}
