namespace SimDash.Telemetry;

/// <summary>
/// Delta en vivo contra la mejor vuelta. AC clásico no lo da en la memoria compartida (ACC sí), así que
/// se guarda el tiempo de paso por cada milésima de vuelta y se compara en el mismo punto.
/// Solo cuentan vueltas que empiezan en la línea y se recorren enteras, sin teletransportes.
/// </summary>
public sealed class DeltaTracker
{
    public const int Buckets = 1000;
    private const int MaxJump = 40; // 4 % de vuelta de golpe = reset del coche / vuelta a boxes

    private readonly int[] _current = new int[Buckets + 1];
    private int[]? _best;
    private int _bestMs = int.MaxValue;
    private int _laps = -1;
    private int _bucket = -1;
    private bool _valid;

    public int? BestReferenceMs => _best is null ? null : _bestMs;

    public void Reset()
    {
        _best = null;
        _bestMs = int.MaxValue;
        _laps = -1;
        _bucket = -1;
        _valid = false;
    }

    /// <returns>Delta en ms (positivo = más lento que la mejor), o null si aún no hay referencia.</returns>
    public int? Update(int completedLaps, float position, int currentMs, int lastLapMs)
    {
        if (completedLaps != _laps)
        {
            bool finished = _laps >= 0 && completedLaps == _laps + 1 && _valid && _bucket >= Buckets - MaxJump;
            if (finished && lastLapMs > 0 && lastLapMs < _bestMs)
            {
                for (int b = _bucket + 1; b <= Buckets; b++) _current[b] = lastLapMs;
                _best = (int[])_current.Clone();
                _bestMs = lastLapMs;
            }
            _laps = completedLaps;
            _bucket = -1;
            _valid = position is >= 0 and < 0.02f || position > 0.98f; // recién cruzada la línea
        }

        if (position is < 0 or > 1 || float.IsNaN(position)) return null;
        int bucket = Math.Min((int)(position * Buckets), Buckets - 1);

        // Justo tras cruzar la meta la posición aún puede valer 0.99x durante un instante.
        if (_bucket < 0 && position > 0.98f) return null;

        if (bucket > _bucket)
        {
            if (_bucket >= 0 && bucket - _bucket > MaxJump) _valid = false;
            for (int b = _bucket + 1; b <= bucket; b++) _current[b] = currentMs;
            _bucket = bucket;
        }
        else if (bucket < _bucket - MaxJump)
        {
            _valid = false; // marcha atrás grande o reset
        }

        if (_best is null) return null;
        float exact = position * Buckets;
        int i = Math.Min((int)exact, Buckets - 1);
        float frac = exact - i;
        float reference = _best[i] + (_best[i + 1] - _best[i]) * frac;
        return currentMs - (int)reference;
    }
}

/// <summary>Consumo por vuelta y por distancia (L/100 km y autonomía, que en No Hesi es lo que importa).</summary>
public sealed class FuelTracker
{
    private const double SegmentKm = 0.3;
    private readonly Queue<float> _perLap = new();
    private int _laps = -1;
    private float _lapStartFuel = -1;
    private double _segKm;
    private float _segStartFuel = -1;
    private float _lastFuel = -1;

    public double? PerLap => _perLap.Count == 0 ? null : _perLap.Average();
    /// <summary>Litros cada 100 km, media móvil.</summary>
    public double? Per100Km { get; private set; }

    public void Reset()
    {
        _perLap.Clear();
        _laps = -1;
        _lapStartFuel = _segStartFuel = _lastFuel = -1;
        _segKm = 0;
        Per100Km = null;
    }

    public void Update(int completedLaps, float fuel, float speedKmh, double dtSeconds, bool lapStartedAtLine)
    {
        // Repostaje o cambio de coche: lo anterior ya no vale para el depósito actual.
        if (_lastFuel >= 0 && fuel > _lastFuel + 0.3f)
        {
            _lapStartFuel = -1;
            _segStartFuel = fuel;
            _segKm = 0;
        }
        _lastFuel = fuel;

        if (completedLaps != _laps)
        {
            if (_laps >= 0 && completedLaps == _laps + 1 && _lapStartFuel > 0)
            {
                float used = _lapStartFuel - fuel;
                if (used > 0.01f)
                {
                    _perLap.Enqueue(used);
                    while (_perLap.Count > 5) _perLap.Dequeue();
                }
            }
            _laps = completedLaps;
            _lapStartFuel = lapStartedAtLine ? fuel : -1;
        }

        if (_segStartFuel < 0) _segStartFuel = fuel;
        if (speedKmh > 1) _segKm += speedKmh * dtSeconds / 3600.0;
        if (_segKm >= SegmentKm)
        {
            double used = _segStartFuel - fuel;
            if (used >= 0)
            {
                double per100 = used / _segKm * 100;
                Per100Km = Per100Km is { } prev ? prev + (per100 - prev) * 0.2 : per100;
            }
            _segStartFuel = fuel;
            _segKm = 0;
        }
    }
}
