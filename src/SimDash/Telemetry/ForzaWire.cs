using System.Globalization;
using System.Text.Json;

namespace SimDash.Telemetry;

/// <summary>
/// Un paquete de Forza → el JSON «tel» del móvil, con los mismos campos que AC. Lo que Forza no da (presiones,
/// temperatura de frenos, testigos de luces/intermitentes/limpias de CSP, TC/ABS, bandera, posición en la vuelta)
/// va a cero, vacío o null, y "csp" es 0: el móvil ya sabe no pintar nada con eso.
/// Extras de Forza: "gm":"forza", "hbk" (freno de mano 0–1), "fu":"%" (la gasolina es un porcentaje, no litros) y
/// "sled":1 si el juego manda solo el formato «Sled» (sin marcha, pedales, vueltas ni gasolina).
/// Y lo que AC no tiene y el móvil enseña con Forza: "sl" deslizamiento combinado y "su" recorrido de suspensión
/// (0–1) por rueda; con el formato Dash, además "kw" potencia, "nm" par y "str" dirección (−1 izquierda … 1 derecha).
/// </summary>
public static class ForzaWire
{
    /// <summary>"mrs" del móvil: RPM máximas sacadas de EngineMaxRpm del paquete.</summary>
    public const int MaxRpmFromPacket = 3;
    /// <summary>"mrs": lo máximo visto (si el paquete trae 0).</summary>
    public const int MaxRpmObserved = 2;

    /// <summary>Id de coche para los temas: con él se puede fijar un tema a un coche de Forza.</summary>
    public static string CarId(in ForzaPacket f) => Themes.ThemeResolver.ForzaIdPrefix + f.CarOrdinal.ToString(CultureInfo.InvariantCulture);

    /// <summary>"A 800 · #3412": sin tabla de coches no hay nombre, solo clase, PI y número de coche (el móvil ya pone «FORZA» al lado).</summary>
    public static string CarLabel(in ForzaPacket f)
    {
        var parts = new List<string>();
        string cls = f.ClassLetter;
        if (f.CarPerformanceIndex is > 0 and < 10000) parts.Add(cls.Length > 0 ? $"{cls} {f.CarPerformanceIndex}" : $"PI {f.CarPerformanceIndex}");
        if (f.CarOrdinal > 0) parts.Add("#" + f.CarOrdinal.ToString(CultureInfo.InvariantCulture));
        return parts.Count > 0 ? string.Join(" · ", parts) : "Forza";
    }

    /// <summary>Para la consola: tracción, cilindros y formato del paquete.</summary>
    public static string Describe(in ForzaPacket f)
    {
        string drive = f.DrivetrainType switch { 0 => "FWD", 1 => "RWD", 2 => "AWD", _ => "?" };
        string cyl = f.NumCylinders > 0 ? $", {f.NumCylinders} cil." : "";
        return $"{drive}{cyl}, paquete {ForzaPacketReader.Describe(f.Layout)} de {f.Length} bytes{(f.Guessed ? " (formato deducido)" : "")}";
    }

    /// <summary>Lo de Forza en el mensaje «info»: "forza":{"ord","cls","pi","dt","cyl","fmt","len"}.</summary>
    public static void WriteCar(Utf8JsonWriter w, in ForzaPacket f)
    {
        w.WriteStartObject("forza");
        w.WriteNumber("ord", f.CarOrdinal);
        w.WriteString("cls", f.ClassLetter);
        w.WriteNumber("pi", f.CarPerformanceIndex);
        w.WriteNumber("dt", f.DrivetrainType);
        w.WriteNumber("cyl", f.NumCylinders);
        w.WriteString("fmt", f.Layout switch
        {
            ForzaLayout.Sled => "sled",
            ForzaLayout.Horizon => "horizon",
            ForzaLayout.MotorsportDash => "fm7",
            _ => "fm2023",
        });
        w.WriteNumber("len", f.Length);
        w.WriteEndObject();
    }

    /// <param name="observedMaxRpm">Lo máximo visto en este coche, por si el paquete no trae EngineMaxRpm.</param>
    /// <param name="fuelPerLap">Consumo por vuelta en % (FuelTracker con la gasolina en %).</param>
    /// <param name="fuelPer100Km">% de depósito cada 100 km.</param>
    public static void WriteFrame(Utf8JsonWriter w, in ForzaPacket f, int observedMaxRpm, double? fuelPerLap, double? fuelPer100Km)
    {
        var (maxRpm, maxRpmSource) = f.EngineMaxRpm is > 500 and < 100000
            ? ((int)Math.Round(f.EngineMaxRpm), MaxRpmFromPacket)
            : (Math.Max(observedMaxRpm, 1000), MaxRpmObserved);
        bool dash = f.HasDash;

        w.WriteStartObject();
        w.WriteString("t", "tel");
        w.WriteNumber("on", 1);
        w.WriteString("gm", "forza");
        w.WriteNumber("st", 2); // como AC «live»: Forza no manda nada en pausa
        w.WriteNumber("spd", R(f.SpeedMs * 3.6f, 1));
        w.WriteNumber("g", f.PhoneGear);
        w.WriteNumber("rpm", (int)Math.Round(Clamp(f.CurrentEngineRpm, 0, 100000)));
        w.WriteNumber("mrpm", maxRpm);
        w.WriteNumber("mrs", maxRpmSource);
        w.WriteNumber("thr", R(f.Accel / 255f, 2));
        w.WriteNumber("brk", R(f.Brake / 255f, 2));
        w.WriteNumber("clu", R(f.Clutch / 255f, 2));
        w.WriteNumber("hbk", R(f.HandBrake / 255f, 2));
        if (!dash) w.WriteNumber("sled", 1);

        w.WriteNumber("fuel", dash ? R(Clamp(f.Fuel, 0, 1) * 100, 1) : 0);
        w.WriteNumber("fmax", dash ? 100 : 0);
        w.WriteString("fu", "%");
        Opt(w, "fpl", fuelPerLap, 2);
        Opt(w, "l100", fuelPer100Km, 1);

        w.WriteNumber("cur", Ms(f.CurrentLap));
        w.WriteNumber("last", Ms(f.LastLap));
        w.WriteNumber("best", Ms(f.BestLap));
        w.WriteNumber("laps", f.LapNumber);
        w.WriteNumber("pos", f.RacePosition);
        w.WriteNumber("nlaps", 0);
        w.WriteNumber("lp", 0);
        w.WriteNull("d"); // sin posición en la vuelta no hay delta

        w.WriteStartArray("tt");
        for (int i = 0; i < 4; i++) w.WriteNumberValue(dash ? R(FahrenheitToCelsius(f.TireTemp[i]), 0) : 0);
        w.WriteEndArray();
        Zeros(w, "tp");
        w.WriteStartArray("tw");
        for (int i = 0; i < 4; i++) w.WriteNumberValue(f.HasTireWear ? R(f.TireWear[i] * 100, 1) : 0);
        w.WriteEndArray();
        Zeros(w, "bt");

        w.WriteNumber("tc", 0);
        w.WriteNumber("abs", 0);
        w.WriteNumber("pit", 0);
        w.WriteNumber("inpit", 0);
        w.WriteNumber("gx", R(f.AccelerationX / 9.81f, 2));
        w.WriteNumber("gz", R(f.AccelerationZ / 9.81f, 2));
        w.WriteNumber("turbo", dash ? R(f.Boost * 0.0689476f, 2) : 0); // psi → bar, como AC
        w.WriteNumber("air", 0);
        w.WriteNumber("road", 0);
        w.WriteNumber("flag", 0);
        w.WriteNumber("csp", 0);

        w.WriteStartArray("sl");
        for (int i = 0; i < 4; i++) w.WriteNumberValue(R(Clamp(f.TireCombinedSlip[i], 0, 50), 2));
        w.WriteEndArray();
        w.WriteStartArray("su");
        for (int i = 0; i < 4; i++) w.WriteNumberValue(R(Clamp(f.SuspensionTravel[i], 0, 1), 2));
        w.WriteEndArray();
        if (dash)
        {
            w.WriteNumber("kw", R(f.Power / 1000, 0));
            w.WriteNumber("nm", R(f.Torque, 0));
            w.WriteNumber("str", R(f.Steer / 127f, 2));
        }
        w.WriteEndObject();
    }

    /// <summary>
    /// La documentación no da la unidad; FM7/FH4/FH5 las mandan en °F (lo que usan todos los lectores conocidos).
    /// </summary>
    public static float FahrenheitToCelsius(float f) => (f - 32) * 5 / 9;

    private static int Ms(float seconds) => float.IsFinite(seconds) && seconds is > 0 and < 1e6f ? (int)Math.Round(seconds * 1000) : 0;

    private static float Clamp(float v, float min, float max) => float.IsFinite(v) ? Math.Clamp(v, min, max) : min;

    private static double R(float v, int digits) => float.IsFinite(v) ? Math.Round(v, digits) : 0;

    private static void Opt(Utf8JsonWriter w, string name, double? v, int digits)
    {
        if (v is { } x && double.IsFinite(x)) w.WriteNumber(name, Math.Round(x, digits)); else w.WriteNull(name);
    }

    private static void Zeros(Utf8JsonWriter w, string name)
    {
        w.WriteStartArray(name);
        for (int i = 0; i < 4; i++) w.WriteNumberValue(0);
        w.WriteEndArray();
    }
}
