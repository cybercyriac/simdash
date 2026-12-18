using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using SimDash.Input;
using SimDash.Themes;
using SimDash.Web;

namespace SimDash.Telemetry;

/// <summary>
/// Bucle principal: lee el juego (AC o Forza, según dé la fuente), calcula delta/consumo y manda un JSON compacto a
/// los móviles. Los dos juegos mandan los mismos campos; lo que Forza no tiene va a cero o vacío y "gm" dice cuál es.
/// </summary>
/// <param name="demo">Telemetría inventada (--demo / --demo-forza).</param>
/// <param name="waitFor">A qué juego se espera cuando no hay ninguno (lo que enseña el móvil sin datos).</param>
/// <param name="forzaPort">Puerto UDP de Data Out, para explicarlo en el móvil.</param>
public sealed class TelemetryService(ITelemetrySource source, ClientHub hub, SimDashConfig config, ActionService actions, ThemeService themes, bool demo, GameMode waitFor, int forzaPort) : BackgroundService
{
    private readonly DeltaTracker _delta = new();
    private readonly FuelTracker _fuel = new();
    private readonly ArrayBufferWriter<byte> _buffer = new(2048);
    private readonly DriftAngle _drift = new(config.Drift);
    private RawFrame _raw;
    private string _carKey = "";
    private int _observedMaxRpm;
    private bool _connected;
    private bool _cspAlive;
    private bool _cspWarned;
    private long _connectedSince;
    private Game _game = waitFor == GameMode.Forza ? Game.Forza : Game.Ac;
    private (Game Game, string? Process) _waiting;
    private int _forzaLap = -1;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        hub.SetInfo(BuildInfo("", "", ""));
        int hz = Math.Clamp(config.RateHz, 5, 60);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / hz));
        long last = Stopwatch.GetTimestamp();
        int tick = 0;
        bool readFailed = false;

        while (await timer.WaitForNextTickAsync(ct))
        {
            long now = Stopwatch.GetTimestamp();
            double dt = Math.Min(Stopwatch.GetElapsedTime(last, now).TotalSeconds, 0.5);
            last = now;
            tick++;

            bool ok;
            try
            {
                ok = source.TryRead(ref _raw);
                readFailed = false;
            }
            catch (Exception e)
            {
                if (!readFailed) Log.Error($"Error leyendo la telemetría: {e.Message}");
                readFailed = true;
                ok = false;
            }

            ReportTransitions(ok);
            if (!ok)
            {
                _drift.Reset();
                FollowActiveGame();
                if (tick % hz == 0) hub.Broadcast(Offline());
                continue;
            }
            if (_raw.Game == Game.Forza)
            {
                ForzaTick(dt);
                BroadcastDrift(Game.Forza, DriftInput.FromForza(in _raw.Forza), dt);
                continue;
            }

            var g = _raw.Graphics;
            var p = _raw.Physics;
            string car = AcText.Read(_raw.Static.CarModel);
            string track = AcText.Read(_raw.Static.Track);
            string key = "ac|" + car + "|" + track;
            if (key != _carKey)
            {
                _carKey = key;
                _game = Game.Ac;
                _drift.Reset();
                actions.SetGame(Game.Ac);
                _delta.Reset();
                _fuel.Reset();
                _observedMaxRpm = 0;
                themes.OnCarChanged(car);
                hub.SetInfo(BuildInfo(CarName(car), car, PrettyName(track)));
                if (car.Length > 0) Log.Ok($"Coche: {CarName(car)} · Pista: {PrettyName(track)}");
            }

            _observedMaxRpm = Math.Max(_observedMaxRpm, p.Rpms);
            bool atLine = g.NormalizedCarPosition is < 0.02f or > 0.98f;
            int? delta = g.Status == AcStatus.Live || g.Status == AcStatus.Pause
                ? _delta.Update(g.CompletedLaps, g.NormalizedCarPosition, g.ICurrentTime, g.ILastTime)
                : null;
            if (g.Status == AcStatus.Live) _fuel.Update(g.CompletedLaps, p.Fuel, p.SpeedKmh, dt, atLine);

            hub.Broadcast(Frame(delta));
            // En la pausa o en una repetición el coche no lo llevas tú: sin ángulo (y la pestaña se queda quieta).
            if (g.Status == AcStatus.Live) BroadcastDrift(Game.Ac, DriftInput.FromAc(in p), dt);
            else _drift.Reset();
        }
    }

    /// <summary>El mensaje de la pestaña Drift, aparte de "tel": así se puede apagar por móvil (módulo «drift»).</summary>
    private void BroadcastDrift(Game game, in DriftInput input, double dt)
    {
        if (!config.Drift.Enabled) return;
        _drift.Update(in input, dt);
        _buffer.ResetWrittenCount();
        using (var w = new Utf8JsonWriter(_buffer))
            DriftWire.Write(w, game, in input, _drift);
        hub.Broadcast(_buffer.WrittenSpan.ToArray());
    }

    /// <summary>
    /// Forza: no hay nombre de coche ni de pista (solo el número de coche de Forza, su clase y su PI). Sin tabla de
    /// coches, el tema es el de defecto o el que elijas/fijes desde el móvil (se fija por número de coche).
    /// </summary>
    private void ForzaTick(double dt)
    {
        ref readonly var f = ref _raw.Forza;
        string key = $"forza|{f.CarOrdinal}|{f.CarClass}|{f.CarPerformanceIndex}";
        if (key != _carKey)
        {
            bool sameCar = _carKey.StartsWith($"forza|{f.CarOrdinal}|", StringComparison.Ordinal);
            _carKey = key;
            _game = Game.Forza;
            actions.SetGame(Game.Forza); // la botonera de Forza (y la de AC al volver): va en el "info" de abajo
            if (!sameCar)
            {
                _drift.Reset();
                _delta.Reset();
                _fuel.Reset();
                _observedMaxRpm = 0;
                _forzaLap = -1;
                Log.Ok($"Forza: coche {ForzaWire.CarLabel(f)} ({ForzaWire.Describe(f)}).");
                themes.OnCarChanged(ForzaWire.CarId(f), lookupUi: false);
            }
            hub.SetInfo(BuildInfo(ForzaWire.CarLabel(f), ForzaWire.CarId(f), "", f));
        }

        _observedMaxRpm = Math.Max(_observedMaxRpm, (int)Math.Clamp(f.CurrentEngineRpm, 0, 100000));
        if (f.HasDash)
        {
            // Forza no da la posición en la vuelta: el consumo por vuelta cuenta desde el primer cambio de vuelta visto.
            bool lapChanged = _forzaLap >= 0 && f.LapNumber != _forzaLap;
            _forzaLap = f.LapNumber;
            _fuel.Update(f.LapNumber, f.Fuel * 100, f.SpeedMs * 3.6f, dt, lapChanged);
        }

        _buffer.ResetWrittenCount();
        using (var w = new Utf8JsonWriter(_buffer))
            ForzaWire.WriteFrame(w, f, _observedMaxRpm, _fuel.PerLap, _fuel.Per100Km);
        hub.Broadcast(_buffer.WrittenSpan.ToArray());
    }

    private static string GameName(Game game) => game == Game.Forza ? "Forza" : "Assetto Corsa";

    private string WaitingFor() => waitFor switch
    {
        GameMode.Ac => "Assetto Corsa",
        GameMode.Forza => $"Forza (Data Out al puerto {forzaPort})",
        _ => $"Assetto Corsa o a Forza (Data Out al puerto {forzaPort})",
    };

    private void ReportTransitions(bool ok)
    {
        if (ok != _connected)
        {
            _connected = ok;
            hub.SetGameRunning(ok);
            if (ok)
            {
                _connectedSince = Environment.TickCount64;
                _cspWarned = false;
                Log.Ok($"{GameName(_raw.Game)} conectado.");
            }
            else
            {
                Log.Info($"Esperando a {WaitingFor()}…");
                _carKey = "";
                _waiting = default; // que FollowActiveGame mande el "info" de la espera
            }
        }
        bool csp = ok && _raw.Game == Game.Ac && _raw.CspAlive;
        if (csp != _cspAlive)
        {
            _cspAlive = csp;
            if (csp) Log.Ok("App SimDash de CSP detectada: hay testigos de luces e intermitentes.");
        }
        if (ok && _raw.Game == Game.Ac && !csp && !_cspWarned && Environment.TickCount64 - _connectedSince > 15000)
        {
            _cspWarned = true;
            Log.Warn("No llega nada de la app SimDash de CSP: sin ella no hay testigos de luces/intermitentes/limpias (lo demás funciona). Mira el README.");
        }
    }

    /// <summary>
    /// Sin datos, el juego activo lo dice la fuente: con Forza abierto en un menú sigue siendo Forza, y el móvil tiene
    /// que enseñar su botonera (y no la de AC) justo cuando hacen falta las teclas de menú.
    /// </summary>
    private void FollowActiveGame()
    {
        if (source.ActiveGame is not { } active) return;
        var now = (active, active == Game.Forza ? source.ForzaProcessName : null);
        if (now == _waiting && active == _game) return;
        _waiting = now;
        _game = active;
        _carKey = "";
        actions.SetGame(active);
        hub.SetInfo(BuildInfo("", "", ""));
    }

    private byte[] Offline()
    {
        _buffer.ResetWrittenCount();
        using (var w = new Utf8JsonWriter(_buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "tel");
            w.WriteNumber("on", 0);
            w.WriteEndObject();
        }
        return _buffer.WrittenSpan.ToArray();
    }

    private byte[] Frame(int? delta)
    {
        ref readonly var p = ref _raw.Physics;
        ref readonly var g = ref _raw.Graphics;
        ref readonly var s = ref _raw.Static;
        ref readonly var c = ref _raw.Csp;
        bool csp = _raw.CspAlive;

        // RPM máximas del coche: el limitador real (app de CSP), si no el maxRpm de AC y, como último recurso, lo máximo visto.
        var (maxRpm, maxRpmSource) = csp && c.RpmLimiter > 500 ? ((int)c.RpmLimiter, 0)
            : s.MaxRpm > 500 ? (s.MaxRpm, 1)
            : (Math.Max(_observedMaxRpm, 1000), 2);

        _buffer.ResetWrittenCount();
        using (var w = new Utf8JsonWriter(_buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "tel");
            w.WriteNumber("on", 1);
            w.WriteString("gm", "ac");
            w.WriteNumber("st", g.Status);
            w.WriteNumber("spd", R1(p.SpeedKmh));
            w.WriteNumber("g", p.Gear - 1);
            w.WriteNumber("rpm", p.Rpms);
            w.WriteNumber("mrpm", maxRpm);
            w.WriteNumber("mrs", maxRpmSource);
            w.WriteNumber("thr", R2(p.Gas));
            w.WriteNumber("brk", R2(p.Brake));
            w.WriteNumber("clu", R2(p.Clutch));

            w.WriteNumber("fuel", R1(p.Fuel));
            w.WriteNumber("fmax", R1(s.MaxFuel));
            WriteOpt(w, "fpl", _fuel.PerLap, 2);
            WriteOpt(w, "l100", _fuel.Per100Km, 1);

            w.WriteNumber("cur", g.ICurrentTime);
            w.WriteNumber("last", g.ILastTime);
            w.WriteNumber("best", g.IBestTime);
            w.WriteNumber("laps", g.CompletedLaps);
            w.WriteNumber("pos", g.Position);
            w.WriteNumber("nlaps", g.NumberOfLaps);
            w.WriteNumber("lp", Math.Round(g.NormalizedCarPosition, 4));
            if (delta is { } d) w.WriteNumber("d", d); else w.WriteNull("d");

            WriteArr(w, "tt", p.TyreCoreTemperature, 0);
            WriteArr(w, "tp", p.WheelsPressure, 1);
            WriteArr(w, "tw", p.TyreWear, 1);
            WriteArr(w, "bt", p.BrakeTemp, 0);

            w.WriteNumber("tc", p.Tc > 0 ? 1 : 0);
            w.WriteNumber("abs", p.Abs > 0 ? 1 : 0);
            w.WriteNumber("pit", p.PitLimiterOn != 0 || (csp && c.Has(CspFlags.PitLimiter)) ? 1 : 0);
            w.WriteNumber("inpit", g.IsInPitLane != 0 || g.IsInPit != 0 ? 1 : 0);
            w.WriteNumber("gx", R2(p.AccG[0]));
            w.WriteNumber("gz", R2(p.AccG[2]));
            w.WriteNumber("turbo", R2(p.TurboBoost));
            w.WriteNumber("air", R1(p.AirTemp));
            w.WriteNumber("road", R1(p.RoadTemp));
            w.WriteNumber("flag", g.Flag);

            w.WriteNumber("csp", csp ? 1 : 0);
            if (csp)
            {
                w.WriteNumber("lt", c.Has(CspFlags.Headlights) ? 1 : 0);
                w.WriteNumber("hb", c.Has(CspFlags.HighBeams) ? 1 : 0);
                w.WriteNumber("tl", c.Has(CspFlags.TurnLeft) ? 1 : 0);
                w.WriteNumber("tr", c.Has(CspFlags.TurnRight) ? 1 : 0);
                w.WriteNumber("hz", c.Has(CspFlags.Hazards) ? 1 : 0);
                w.WriteNumber("bp", c.Has(CspFlags.BlinkPhase) ? 1 : 0);
                w.WriteNumber("hn", c.Has(CspFlags.Horn) ? 1 : 0);
                w.WriteNumber("tci", c.Has(CspFlags.TcInAction) ? 1 : 0);
                w.WriteNumber("absi", c.Has(CspFlags.AbsInAction) ? 1 : 0);
                w.WriteNumber("lim", c.Has(CspFlags.EngineLimiter) ? 1 : 0);
                w.WriteNumber("xa", c.Has(CspFlags.ExtraA) ? 1 : 0);
                w.WriteNumber("wp", c.WiperMode);
                w.WriteNumber("wpm", c.WiperModes);
                w.WriteNumber("tcm", c.TcMode);
                w.WriteNumber("tcms", c.TcModes);
                w.WriteNumber("absm", c.AbsMode);
                w.WriteNumber("absms", c.AbsModes);
            }
            w.WriteEndObject();
        }
        return _buffer.WrittenSpan.ToArray();
    }

    /// <param name="forza">El paquete de Forza si el coche es de Forza (null en AC o sin juego).</param>
    private byte[] BuildInfo(string carName, string carId, string track, ForzaPacket? forza = null)
    {
        _buffer.ResetWrittenCount();
        using (var w = new Utf8JsonWriter(_buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "info");
            w.WriteString("version", Program.Version);
            // "source" como antes ("demo" o "ac"; ahora también "forza"); "game" es el juego de verdad, también en la demo.
            w.WriteString("source", demo ? "demo" : _game == Game.Forza ? "forza" : "ac");
            w.WriteString("game", carId.Length == 0 ? "" : _game == Game.Forza ? "forza" : "ac");
            // Esperando: a lo de simdash.json, salvo que en automático Forza sea el juego activo (abierto, en un menú).
            w.WriteString("wait", waitFor switch { GameMode.Ac => "ac", GameMode.Forza => "forza", _ => _game == Game.Forza ? "forza" : "auto" });
            if (_game == Game.Forza && source.ForzaProcessName is { } process) w.WriteString("forzaOpen", process);
            w.WriteNumber("forzaPort", forzaPort);
            w.WriteString("car", carName);
            w.WriteString("carId", carId);
            w.WriteString("track", track);
            if (forza is { } f) ForzaWire.WriteCar(w, f);
            w.WriteStartObject("shift");
            w.WriteNumber("start", config.ShiftLights.Start);
            w.WriteNumber("shift", config.ShiftLights.Shift);
            w.WriteEndObject();
            w.WriteStartArray("actions");
            foreach (var a in actions.Actions)
            {
                if (!a.Visible) continue;
                w.WriteStartObject();
                w.WriteString("id", a.Id);
                w.WriteString("name", a.Name);
                // El móvil traduce por id los nombres que siguen como vienen de fábrica; los cambiados, tal cual.
                w.WriteBoolean("builtin", SimDashConfig.IsDefaultName(a.Id, a.Name));
                w.WriteString("mode", a.Mode == ActionMode.Hold ? "hold" : "tap");
                w.WriteString("keys", a.Combo?.ToString() ?? "");
                // Zona y tamaño en los layouts de volante del móvil (el «Clásico» no los usa).
                w.WriteString("group", a.Group);
                if (a.Big) w.WriteBoolean("big", true);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return _buffer.WrittenSpan.ToArray();
    }

    /// <summary>El nombre de ui_car.json si se pudo leer; si no, el id arreglado.</summary>
    private string CarName(string id) => themes.CarName ?? PrettyName(id);

    private static readonly HashSet<string> Acronyms = new(StringComparer.OrdinalIgnoreCase)
    {
        "bmw", "amg", "gt", "gtr", "gts", "gti", "rs", "sti", "wrx", "nsx", "brz", "crx", "ctr", "mr", "tt", "sls", "lms", "rsr", "srp", "jdm",
    };

    /// <summary>"ks_toyota_supra_mkiv" → "Toyota Supra MKIV"; "ks_bmw_m3_e30" → "BMW M3 E30".</summary>
    public static string PrettyName(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "";
        var s = id.StartsWith("ks_", StringComparison.OrdinalIgnoreCase) ? id[3..] : id;
        var words = s.Replace('_', ' ').Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select(word =>
            (word.Length <= 3 && word.Any(char.IsDigit)) || Acronyms.Contains(word) || IsMark(word)
                ? word.ToUpperInvariant()
                : char.ToUpper(word[0], CultureInfo.InvariantCulture) + word[1..]));

        // mk2, mkiv, Mk IV…
        static bool IsMark(string w) => w.Length >= 3 && w.StartsWith("mk", StringComparison.OrdinalIgnoreCase) && w[2..].All(ch => char.IsDigit(ch) || "ivxIVX".Contains(ch));
    }

    private static double R1(float v) => float.IsFinite(v) ? Math.Round(v, 1) : 0;
    private static double R2(float v) => float.IsFinite(v) ? Math.Round(v, 2) : 0;

    private static void WriteOpt(Utf8JsonWriter w, string name, double? v, int digits)
    {
        if (v is { } x && double.IsFinite(x)) w.WriteNumber(name, Math.Round(x, digits)); else w.WriteNull(name);
    }

    private static void WriteArr(Utf8JsonWriter w, string name, Float4 v, int digits)
    {
        w.WriteStartArray(name);
        for (int i = 0; i < 4; i++) w.WriteNumberValue(float.IsFinite(v[i]) ? Math.Round(v[i], digits) : 0);
        w.WriteEndArray();
    }
}
