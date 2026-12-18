using System.Diagnostics;

namespace SimDash.Telemetry;

/// <summary>
/// Reproduce un volcado de Forza (<c>simdash --reproducir-forza fichero.bin</c>, el formato de --volcar-forza) como si
/// llegara del juego: cada paquete a su hora (TimestampMs del propio paquete) y, al acabar, vuelta a empezar. Pasa por
/// el mismo lector que el UDP, así que el móvil ve exactamente lo que vio con el juego. Para probar la web y sacar
/// capturas con datos de verdad sin tener el juego abierto.
/// </summary>
public sealed class ForzaReplaySource : ITelemetrySource
{
    /// <summary>Si dos paquetes seguidos tienen la misma hora (o va hacia atrás), se separan esto: ~60 por segundo.</summary>
    private const double FallbackStepMs = 1000.0 / 60;

    private readonly ForzaPacket[] _packets;
    /// <summary>Cuándo toca cada paquete, en ms desde el primero.</summary>
    private readonly double[] _at;
    private readonly double _lengthMs;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Func<double>? _nowMs;

    public int Count => _packets.Length;
    /// <summary>Duración de una pasada (ms).</summary>
    public double LengthMs => _lengthMs;

    /// <param name="packets">Paquetes crudos (de <see cref="ForzaDump.ReadFile"/>). Los que no se pueden leer se saltan.</param>
    /// <param name="nowMs">Reloj para los tests; por defecto, el real.</param>
    public ForzaReplaySource(IEnumerable<byte[]> packets, Func<double>? nowMs = null)
    {
        _nowMs = nowMs;
        var list = new List<ForzaPacket>();
        foreach (var raw in packets)
            if (ForzaPacketReader.TryRead(raw, out var p) && p.HasLiveData) list.Add(p);
        if (list.Count == 0) throw new ArgumentException("El volcado no tiene ningún paquete de Forza con el coche en marcha.", nameof(packets));
        _packets = [.. list];
        _at = new double[_packets.Length];
        for (int i = 1; i < _packets.Length; i++)
        {
            double step = unchecked((int)(_packets[i].TimestampMs - _packets[i - 1].TimestampMs));
            _at[i] = _at[i - 1] + (step is > 0 and < 1000 ? step : FallbackStepMs);
        }
        _lengthMs = _at[^1] + FallbackStepMs;
    }

    /// <summary>Índice del paquete que toca a <paramref name="ms"/> desde el arranque (en bucle).</summary>
    public int IndexAt(double ms)
    {
        double t = ms % _lengthMs;
        int i = Array.BinarySearch(_at, t);
        return i >= 0 ? i : Math.Max(0, ~i - 1);
    }

    public bool TryRead(ref RawFrame frame)
    {
        double now = _nowMs?.Invoke() ?? _clock.Elapsed.TotalMilliseconds;
        frame.Game = Game.Forza;
        frame.Forza = _packets[IndexAt(now)];
        frame.CspAlive = false;
        return true;
    }

    public Game? ActiveGame => Game.Forza;

    public void Dispose() { }
}
