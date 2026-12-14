using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using SimDash.Input;
using SimDash.Themes;
using SimDash.Web;

namespace SimDash.Telemetry;

/// <summary>Bucle principal: lee el juego, calcula delta/consumo y manda un JSON compacto a los móviles.</summary>
public sealed class TelemetryService(ITelemetrySource source, ClientHub hub, SimDashConfig config, ActionService actions, ThemeService themes, string sourceName) : BackgroundService
{
    private readonly DeltaTracker _delta = new();
    private readonly FuelTracker _fuel = new();
    private readonly ArrayBufferWriter<byte> _buffer = new(2048);
    private RawFrame _raw;
    private string _carKey = "";
    private int _observedMaxRpm;
    private bool _connected;
    private bool _cspAlive;
    private bool _cspWarned;
    private long _connectedSince;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        hub.SetInfo(BuildInfo("", ""));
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
                if (tick % hz == 0) hub.Broadcast(Offline());
                continue;
            }

            var g = _raw.Graphics;
            var p = _raw.Physics;
            string car = AcText.Read(_raw.Static.CarModel);
            string track = AcText.Read(_raw.Static.Track);
            string key = car + "|" + track;
            if (key != _carKey)
            {
                _carKey = key;
                _delta.Reset();
                _fuel.Reset();
                _observedMaxRpm = 0;
                themes.OnCarChanged(car);
                hub.SetInfo(BuildInfo(car, track));
                if (car.Length > 0) Log.Ok($"Coche: {CarName(car)} · Pista: {PrettyName(track)}");
            }

            _observedMaxRpm = Math.Max(_observedMaxRpm, p.Rpms);
            bool atLine = g.NormalizedCarPosition is < 0.02f or > 0.98f;
            int? delta = g.Status == AcStatus.Live || g.Status == AcStatus.Pause
                ? _delta.Update(g.CompletedLaps, g.NormalizedCarPosition, g.ICurrentTime, g.ILastTime)
                : null;
            if (g.Status == AcStatus.Live) _fuel.Update(g.CompletedLaps, p.Fuel, p.SpeedKmh, dt, atLine);

            hub.Broadcast(Frame(delta));
        }
    }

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
                Log.Ok("Assetto Corsa conectado.");
            }
            else
            {
                Log.Info("Esperando a Assetto Corsa…");
                _carKey = "";
            }
        }
        bool csp = ok && _raw.CspAlive;
        if (csp != _cspAlive)
        {
            _cspAlive = csp;
            if (csp) Log.Ok("App SimDash de CSP detectada: hay testigos de luces e intermitentes.");
        }
        if (ok && !csp && !_cspWarned && Environment.TickCount64 - _connectedSince > 15000)
        {
            _cspWarned = true;
            Log.Warn("No llega nada de la app SimDash de CSP: sin ella no hay testigos de luces/intermitentes/limpias (lo demás funciona). Mira el README.");
        }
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

    private byte[] BuildInfo(string car, string track)
    {
        _buffer.ResetWrittenCount();
        using (var w = new Utf8JsonWriter(_buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "info");
            w.WriteString("version", Program.Version);
            w.WriteString("source", sourceName);
            w.WriteString("car", CarName(car));
            w.WriteString("carId", car);
            w.WriteString("track", PrettyName(track));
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
