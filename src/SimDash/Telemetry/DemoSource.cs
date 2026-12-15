using System.Diagnostics;
using SimDash.Input;
using SimDash.Themes;

namespace SimDash.Telemetry;

/// <summary>Un coche de la demo: su id de AC, motor, cambio y, si lo tiene, lo que diría su ui_car.json.</summary>
public sealed record DemoCar(string Id, int MaxRpm, int ShiftRpm, int IdleRpm, double[] Ratios, double FinalDrive, float MaxFuel, CarUiInfo? Ui);

/// <summary>
/// Telemetría sintética para desarrollar sin Windows ni AC (<c>simdash --demo</c>): un coche dando
/// vueltas a un circuito de 3 km con curvas, cambios de marcha reales, frenadas con ABS, TC al salir
/// de las lentas, cambios de carril con intermitente, y que reacciona a los botones del móvil.
/// Rellena las mismas estructuras que la memoria compartida, así que todo lo demás es el código real.
/// Se puede cambiar de coche (desde el móvil o cada N segundos con --demo-rotar) para ver los temas.
/// </summary>
public sealed class DemoSource(double rotateSeconds = 0) : ITelemetrySource, ICarInfoSource
{
    private const double TrackLength = 3000; // m
    private const double WheelRadius = 0.33;

    /// <summary>
    /// Supra y Civic con ui_car.json (como los coches de Kunos o un mod bien hecho); M3, RS 3 y Evo solo con el id,
    /// para que se vea la detección por el id. Ids al estilo de los mods de No Hesi/Shuto.
    /// </summary>
    public static readonly DemoCar[] Cars =
    [
        new("ks_toyota_supra_mkiv", 7400, 7050, 850, [3.36, 2.10, 1.49, 1.15, 0.92, 0.75], 3.70, 70, new("Toyota", "Toyota Supra MKIV")),
        new("honda_civic_fk8_type_r", 7000, 6800, 800, [3.63, 2.12, 1.53, 1.13, 0.91, 0.73], 4.11, 46, new("Honda", "Honda Civic Type R (FK8)")),
        new("bmw_m3_e46", 8000, 7750, 900, [4.23, 2.53, 1.67, 1.23, 1.00, 0.83], 3.62, 63, null),
        new("audi_rs3_sportback_8v", 7000, 6850, 850, [3.56, 2.53, 1.68, 1.24, 1.00, 0.81, 0.67], 3.50, 55, null),
        new("wdts_lancer_evo9_mr", 7500, 7200, 900, [2.91, 1.94, 1.43, 1.10, 0.87, 0.69], 4.53, 55, null),
    ];

    private DemoCar _car = Cars[0];
    private double _carSince;
    private int MaxRpm => _car.MaxRpm;
    private int ShiftRpm => _car.ShiftRpm;
    private int IdleRpm => _car.IdleRpm;
    private double[] Ratios => _car.Ratios;
    private double FinalDrive => _car.FinalDrive;

    // (inicio, fin, velocidad km/h, sentido) de cada curva, en fracción de vuelta.
    private static readonly (double From, double To, double Kmh, int Dir)[] Corners =
    [
        (0.10, 0.15, 95, 1), (0.29, 0.33, 150, -1), (0.46, 0.52, 80, 1), (0.64, 0.67, 175, -1), (0.81, 0.87, 115, 1),
    ];

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _rng = new(7);
    private readonly Lock _gate = new();
    private double _lastT;

    private double _dist = TrackLength * 0.992; // salimos justo antes de meta: la primera vuelta ya cuenta
    private double _v = 38; // m/s
    private int _gear = 3; // 1..marchas del coche
    private double _shiftTimer;
    private double _rpm = 3000;
    private double _throttle, _brake, _clutch;
    private double _latG, _lonG;
    private double _fuel = 41.6;
    private int _packet;
    private int _laps;
    private double _lapTime;
    private int _lastLapMs, _bestLapMs;
    private double _pace = 1.0;
    private readonly double[] _tyreT = [62, 62, 58, 58];
    private readonly double[] _brakeT = [180, 180, 140, 140];
    private readonly double[] _wear = [99.1, 99.0, 99.4, 99.3];
    private int _counter;

    // Estado «CSP» que se cambia desde el móvil.
    private bool _headlights = true, _highBeamLatched, _flashing, _left, _right, _hazards, _horn, _pitLimiter, _extraA;
    private int _wiper, _tcMode = 3, _absMode = 2;
    private double _autoBlinkerTimer;
    private bool _blinkPhase;
    private double _blinkClock;
    private bool _tcActive, _absActive;

    public bool TryRead(ref RawFrame f)
    {
        lock (_gate)
        {
            double t = _clock.Elapsed.TotalSeconds;
            double dt = Math.Clamp(t - _lastT, 0, 0.1);
            _lastT = t;
            if (rotateSeconds > 0 && t - _carSince >= rotateSeconds) SwitchCar(null);
            // Pasos pequeños para que la física de juguete sea estable aunque el bucle vaya a 30 Hz.
            for (double left = dt; left > 1e-6; left -= 0.005) Step(Math.Min(0.005, left));
            Fill(ref f);
            return true;
        }
    }

    /// <summary>Cambia al coche <paramref name="id"/> (o a una parte de su id: "civic", "m3"…) o, si es null, al siguiente.</summary>
    public void NextCar(string? id)
    {
        lock (_gate) SwitchCar(id);
    }

    private void SwitchCar(string? id)
    {
        int now = Array.IndexOf(Cars, _car);
        var next = id is null
            ? Cars[(now + 1) % Cars.Length]
            : Cars.FirstOrDefault(c => c.Id.Contains(id, StringComparison.OrdinalIgnoreCase));
        if (next is null) return;
        _car = next;
        _carSince = _lastT;
        _gear = Math.Min(_gear, Ratios.Length);
        _fuel = Math.Min(_fuel, _car.MaxFuel);
    }

    /// <summary>El «ui_car.json» de los coches de la demo.</summary>
    public CarUiInfo? Get(string carId) => Cars.FirstOrDefault(c => c.Id == carId)?.Ui;

    private void Step(double dt)
    {
        double pos = _dist / TrackLength;

        // Velocidad objetivo: la curva más restrictiva por delante, con frenada a ~0,95 g.
        double target = (_pitLimiter ? 80 : 250) / 3.6;
        foreach (var c in Corners)
        {
            double vc = c.Kmh / 3.6 * _pace;
            double ahead = (c.From - pos + 1) % 1 * TrackLength;
            bool inside = pos >= c.From && pos <= c.To;
            if (inside) target = Math.Min(target, vc);
            else if (ahead < 400) target = Math.Min(target, Math.Sqrt(vc * vc + 2 * 9.3 * ahead));
        }

        double err = target - _v;
        _throttle = Approach(_throttle, Math.Clamp(err * 0.35 + 0.15, 0, 1), dt * 6);
        _brake = Approach(_brake, err < -1.2 ? Math.Clamp(-err * 0.22, 0, 1) : 0, dt * 9);
        if (_brake > 0.05) _throttle = 0;

        // Cambios: corte de gas mientras dura el cambio.
        if (_shiftTimer > 0)
        {
            _shiftTimer -= dt;
            _clutch = 1;
        }
        else
        {
            _clutch = Math.Max(0, _clutch - dt * 8);
            double rpmNow = RpmFor(_v, _gear);
            if (rpmNow > ShiftRpm && _gear < Ratios.Length && _throttle > 0.5) { _gear++; _shiftTimer = 0.11; }
            else if (_gear > 1 && (rpmNow < (_brake > 0.1 ? 3600 : 2300))) { _gear--; _shiftTimer = 0.09; }
        }
        double throttle = _shiftTimer > 0 ? 0 : _throttle;

        double rpm = RpmFor(_v, _gear);
        double torque = Math.Clamp(0.55 + 0.45 * Math.Sin(Math.Clamp((rpm - 1500) / 4000, 0, 1) * Math.PI / 2) - Math.Max(0, (rpm - 6400) / 4000), 0.3, 1);
        double drive = Math.Min(throttle * torque * 2.15 * Ratios[_gear - 1], 7.6);
        _tcActive = _tcMode > 0 && _gear <= 2 && throttle > 0.85 && rpm > 4500 && _rng.NextDouble() < 0.5;
        if (_tcActive) drive *= 0.85;
        if (rpm >= MaxRpm) drive = 0; // limitador
        double brake = _brake * 10.5;
        _absActive = _absMode > 0 && _brake > 0.7 && _v > 12 && _rng.NextDouble() < 0.6;
        double acc = drive - brake - 0.00026 * _v * _v - 0.12;
        _v = Math.Max(0, _v + acc * dt);
        _dist += _v * dt;
        _lapTime += dt;

        _rpm = Approach(_rpm, Math.Max(IdleRpm, Math.Min(MaxRpm, RpmFor(_v, _gear) + (_shiftTimer > 0 ? -600 : 0))), dt * 30000);

        // G laterales en curva y longitudinales.
        double lat = 0;
        foreach (var c in Corners)
            if (pos >= c.From && pos <= c.To)
                lat = c.Dir * Math.Min(1.25, _v * _v / (Math.Pow(c.Kmh / 3.6, 2) / 1.15) * Math.Sin((pos - c.From) / (c.To - c.From) * Math.PI));
        _latG = Approach(_latG, lat, dt * 4);
        _lonG = Approach(_lonG, acc / 9.81, dt * 10);

        _fuel = Math.Max(0, _fuel - dt * (0.0006 + throttle * 0.0115 * (_rpm / MaxRpm)));

        // Neumáticos y frenos: se calientan trabajando y se enfrían hacia el ambiente.
        for (int w = 0; w < 4; w++)
        {
            bool front = w < 2, outer = (w % 2 == 0) == (_latG > 0);
            double heat = Math.Abs(_latG) * (outer ? 3.0 : 2.0) + _brake * (front ? 3.0 : 1.5) + throttle * (front ? 0.3 : 1.6) + _v * 0.012;
            _tyreT[w] += (heat * 0.35 - (_tyreT[w] - 55) * 0.04) * dt;
            _brakeT[w] += (_brake * (front ? 420 : 260) - (_brakeT[w] - 90) * 0.07) * dt;
            _wear[w] = Math.Max(90, _wear[w] - dt * (0.0004 + Math.Abs(_latG) * 0.0006));
        }

        // Vuelta completada.
        if (_dist >= TrackLength)
        {
            _dist -= TrackLength;
            _laps++;
            // La primera «vuelta» es el trocito hasta meta desde donde arranca la demo: no cuenta como tiempo.
            if (_laps > 1)
            {
                _lastLapMs = (int)(_lapTime * 1000);
                if (_bestLapMs == 0 || _lastLapMs < _bestLapMs) _bestLapMs = _lastLapMs;
            }
            _lapTime = 0;
            _pace = 0.985 + _rng.NextDouble() * 0.03;
        }

        // Cambios de carril «de tráfico» con intermitente que se apaga solo.
        double p2 = _dist / TrackLength;
        if (_autoBlinkerTimer > 0)
        {
            _autoBlinkerTimer -= dt;
            if (_autoBlinkerTimer <= 0) _left = _right = false;
        }
        else if (!_left && !_right && !_hazards && (Crossed(pos, p2, 0.20) || Crossed(pos, p2, 0.58)))
        {
            if (Crossed(pos, p2, 0.20)) _left = true; else _right = true;
            _autoBlinkerTimer = 2.8;
        }

        _blinkClock += dt;
        if (_blinkClock >= 0.38) { _blinkClock = 0; _blinkPhase = !_blinkPhase; }
    }

    private static bool Crossed(double before, double after, double mark) => before < mark && after >= mark;

    private double RpmFor(double v, int gear) => v / WheelRadius * Ratios[gear - 1] * FinalDrive * 60 / (2 * Math.PI);

    private static double Approach(double value, double target, double maxStep) =>
        value < target ? Math.Min(target, value + maxStep) : Math.Max(target, value - maxStep);

    private void Fill(ref RawFrame f)
    {
        ref var p = ref f.Physics;
        ref var g = ref f.Graphics;
        ref var s = ref f.Static;

        f.Game = Game.Ac;
        p.PacketId = ++_packet;
        p.Gas = (float)(_shiftTimer > 0 ? 0 : _throttle);
        p.Brake = (float)_brake;
        p.Clutch = (float)_clutch;
        p.Fuel = (float)_fuel;
        p.Gear = _gear + 1; // AC: 0 R, 1 N, 2 primera
        p.Rpms = (int)_rpm;
        p.SpeedKmh = (float)(_v * 3.6);
        p.AccG[0] = (float)_latG;
        p.AccG[1] = 1;
        p.AccG[2] = (float)_lonG;
        for (int w = 0; w < 4; w++)
        {
            p.TyreCoreTemperature[w] = (float)_tyreT[w];
            p.WheelsPressure[w] = (float)(25.6 + (_tyreT[w] - 25) * 0.068);
            p.TyreWear[w] = (float)_wear[w];
            p.BrakeTemp[w] = (float)_brakeT[w];
            p.TyreTempI[w] = p.TyreTempM[w] = p.TyreTempO[w] = (float)_tyreT[w];
        }
        p.Tc = _tcMode > 0 ? 0.04f * _tcMode : 0;
        p.Abs = _absMode > 0 ? 0.1f * _absMode : 0;
        p.PitLimiterOn = _pitLimiter ? 1 : 0;
        p.TurboBoost = (float)(p.Gas * Math.Min(1, _rpm / 4500) * 1.05);
        p.AirTemp = 18;
        p.RoadTemp = 21;

        g.PacketId = _packet;
        g.Status = AcStatus.Live;
        g.Session = 0;
        g.CompletedLaps = _laps;
        g.Position = 1;
        g.ICurrentTime = (int)(_lapTime * 1000);
        g.ILastTime = _lastLapMs;
        g.IBestTime = _bestLapMs;
        g.NumberOfLaps = 0;
        g.SessionTimeLeft = -1;
        g.NormalizedCarPosition = (float)(_dist / TrackLength);
        g.IsInPitLane = 0;
        AcText.Write(g.TyreCompound, "Street (S)");

        AcText.Write(s.SmVersion, "1.7");
        AcText.Write(s.AcVersion, "1.16");
        AcText.Write(s.CarModel, _car.Id);
        AcText.Write(s.Track, "shuto_revival_project_beta");
        AcText.Write(s.PlayerNick, "Cyriac");
        s.MaxRpm = MaxRpm;
        s.MaxFuel = _car.MaxFuel;

        ref var c = ref f.Csp;
        c.Version = CspCarState.CurrentVersion;
        c.Counter = ++_counter;
        bool high = _highBeamLatched || _flashing;
        bool blinkers = _left || _right || _hazards;
        int flags = 0;
        if (_headlights) flags |= (int)CspFlags.Headlights;
        if (high) flags |= (int)CspFlags.HighBeams;
        if (_left || _hazards) flags |= (int)CspFlags.TurnLeft;
        if (_right || _hazards) flags |= (int)CspFlags.TurnRight;
        if (_hazards) flags |= (int)CspFlags.Hazards;
        if (blinkers && _blinkPhase) flags |= (int)CspFlags.BlinkPhase;
        if (_horn) flags |= (int)CspFlags.Horn;
        if (_tcActive) flags |= (int)CspFlags.TcInAction;
        if (_absActive) flags |= (int)CspFlags.AbsInAction;
        if (_pitLimiter) flags |= (int)CspFlags.PitLimiter;
        if (_rpm >= MaxRpm - 30) flags |= (int)CspFlags.EngineLimiter;
        if (_extraA) flags |= (int)CspFlags.ExtraA;
        flags |= (int)(CspFlags.HasTurningLights | CspFlags.HasLowBeams);
        c.Flags = flags;
        c.WiperMode = _wiper;
        c.WiperModes = 4;
        c.TcMode = _tcMode;
        c.TcModes = 8;
        c.AbsMode = _absMode;
        c.AbsModes = 4;
        c.RpmLimiter = MaxRpm;
        c.GearCount = Ratios.Length;
        c.SpeedLimiter = _pitLimiter ? 80 : 0;
        f.CspAlive = true;
    }

    public void OnAction(string id, ActionPhase phase)
    {
        lock (_gate)
        {
            bool down = phase != ActionPhase.Up;
            if (phase == ActionPhase.Up)
            {
                if (id == "claxon") _horn = false;
                if (id == "rafagas") _flashing = false;
                return;
            }
            switch (id)
            {
                case "luces": _headlights = !_headlights; break;
                case "largas": _highBeamLatched = !_highBeamLatched; break;
                case "rafagas": _flashing = down; break;
                case "claxon": _horn = down; break;
                case "intermitente_izq": _left = !_left; _right = false; _autoBlinkerTimer = 0; break;
                case "intermitente_der": _right = !_right; _left = false; _autoBlinkerTimer = 0; break;
                case "warning": _hazards = !_hazards; break;
                case "limpias_mas": _wiper = Math.Min(3, _wiper + 1); break;
                case "limpias_menos": _wiper = Math.Max(0, _wiper - 1); break;
                case "limpias_off": _wiper = 0; break;
                case "limitador": _pitLimiter = !_pitLimiter; break;
                case "extra_a": _extraA = !_extraA; break;
                case "tc_mas": _tcMode = Math.Min(8, _tcMode + 1); break;
                case "tc_menos": _tcMode = Math.Max(0, _tcMode - 1); break;
                case "abs_mas": _absMode = Math.Min(4, _absMode + 1); break;
                case "abs_menos": _absMode = Math.Max(0, _absMode - 1); break;
            }
        }
    }

    public void Dispose() { }
}
