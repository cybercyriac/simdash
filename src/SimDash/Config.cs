using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SimDash.Telemetry;

namespace SimDash;

/// <summary>Contenido de <c>simdash.json</c>. Se crea con valores por defecto la primera vez.</summary>
public sealed class SimDashConfig
{
    [JsonPropertyName("puerto")] public int Port { get; set; } = 8080;

    /// <summary>HTTPS con certificado propio: necesario para instalar la web como app de verdad (ver README).</summary>
    [JsonPropertyName("https")] public bool Https { get; set; } = true;
    [JsonPropertyName("puertoHttps")] public int HttpsPort { get; set; } = 8443;

    /// <summary>Envíos de telemetría por segundo al móvil.</summary>
    [JsonPropertyName("frecuenciaHz")] public int RateHz { get; set; } = 30;

    /// <summary>Cuánto se mantiene pulsada una tecla en las acciones de «pulsar». AC lee el teclado una vez por fotograma: menos de ~40 ms puede perderse.</summary>
    [JsonPropertyName("pulsacionMs")] public int TapMs { get; set; } = 70;

    /// <summary>Seguridad: una acción de «mantener» (claxon, ráfagas) se suelta sola pasado este tiempo.</summary>
    [JsonPropertyName("mantenerMaxMs")] public int HoldMaxMs { get; set; } = 8000;

    [JsonPropertyName("lucesCambio")] public ShiftLightsConfig ShiftLights { get; set; } = new();

    /// <summary>Copiar la app de CSP (testigos de luces/intermitentes) a assettocorsa\apps\lua al arrancar.</summary>
    [JsonPropertyName("instalarAppCsp")] public bool InstallCspApp { get; set; } = true;

    /// <summary>Carpeta de Assetto Corsa si no está en Steam por defecto, p. ej. "D:\\Juegos\\steamapps\\common\\assettocorsa".</summary>
    [JsonPropertyName("carpetaAC")] public string? AcFolder { get; set; }

    [JsonPropertyName("mandoVirtual")] public VirtualPadConfig VirtualPad { get; set; } = new();

    [JsonPropertyName("retrovisor")] public MirrorConfig Mirror { get; set; } = new();

    [JsonPropertyName("temas")] public ThemesConfig Themes { get; set; } = new();

    [JsonPropertyName("obs")] public ObsConfig Obs { get; set; } = new();

    /// <summary>Qué juego leer: "auto" (Forza si llegan sus paquetes; si no, Assetto Corsa), "ac" o "forza".</summary>
    [JsonPropertyName("juego")] public GameMode Game { get; set; } = GameMode.Auto;

    [JsonPropertyName("forza")] public ForzaConfig Forza { get; set; } = new();

    [JsonPropertyName("acciones")] public List<ActionConfig> Actions { get; set; } = DefaultActions();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static SimDashConfig LoadOrCreate(string path, out bool created)
    {
        created = !File.Exists(path);
        if (created)
        {
            var fresh = new SimDashConfig();
            File.WriteAllText(path, JsonSerializer.Serialize(fresh, JsonOptions));
            return fresh;
        }
        try
        {
            return (JsonSerializer.Deserialize<SimDashConfig>(File.ReadAllText(path), JsonOptions)
                ?? throw new ConfigException($"{path} está vacío.")).Normalized();
        }
        catch (JsonException e)
        {
            throw new ConfigException($"{path} no es JSON válido (línea {e.LineNumber + 1}): {e.Message}");
        }
    }

    /// <summary>
    /// Un <c>null</c> escrito a mano en simdash.json («"obs": null», «"acciones": [null]»…) no debe tumbar simdash al
    /// arrancar: cada sección nula vuelve a su valor por defecto.
    /// </summary>
    internal SimDashConfig Normalized()
    {
        ShiftLights ??= new();
        VirtualPad ??= new();
        Mirror ??= new();
        Mirror.Region ??= new();
        Themes ??= new();
        Themes.PerCar ??= [];
        Obs ??= new();
        Obs.Host ??= "127.0.0.1";
        Obs.Password ??= "";
        Obs.Mic ??= "";
        Forza ??= new();
        Forza.Host ??= "127.0.0.1";
        Actions ??= DefaultActions();
        Actions.RemoveAll(a => a is null);
        foreach (var a in Actions)
        {
            a.Id ??= "";
            a.Name ??= "";
            a.Keys ??= "";
        }
        return this;
    }

    private static readonly Lock SaveGate = new();

    /// <summary>Guarda los cambios hechos desde el móvil (zona del retrovisor, temas fijados). Se pierden los comentarios del fichero.</summary>
    public void Save(string path)
    {
        lock (SaveGate)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(tmp, path, overwrite: true);
        }
    }

    private static readonly Dictionary<string, string> DefaultNames =
        DefaultActions().ToDictionary(a => a.Id, a => a.Name, StringComparer.Ordinal);

    /// <summary>
    /// ¿Es el nombre de fábrica de una acción incluida? (Los de simdash.json que nadie ha cambiado.) Entonces el
    /// móvil lo enseña en su idioma; si el usuario lo ha cambiado, se respeta su texto.
    /// </summary>
    public static bool IsDefaultName(string id, string name) =>
        DefaultNames.TryGetValue(id, out var def) && string.Equals(def.Trim(), name.Trim(), StringComparison.Ordinal)
        // Nombre de fábrica anterior: antes de OBS, el clip de CSP se llamaba «Guardar clip».
        || (id == "guardar_clip" && name.Trim() == "Guardar clip");

    /// <summary>
    /// Teclas por defecto. Las de AC y CSP son las suyas de fábrica; las acciones que no traen tecla
    /// de fábrica usan F13–F24, que no existen en ningún teclado físico y por eso no chocan con nada:
    /// se asignan en Content Manager pulsando el botón del móvil (ver README).
    /// </summary>
    public static List<ActionConfig> DefaultActions() =>
    [
        new("luces", "Luces", "L", note: "AC · Headlights (L de fábrica)"),
        new("largas", "Largas", "Alt+L", note: "CSP · High/low beams (Alt+L de fábrica)"),
        new("rafagas", "Ráfagas", "F13", ActionMode.Hold, note: "AC · Flash headlights: asígnale F13 en Content Manager"),
        new("intermitente_izq", "Intermitente izquierdo", "Alt+Left", note: "CSP · Left turn signal (Alt+← de fábrica)"),
        new("warning", "Warning", "Alt+Down", note: "CSP · Hazards (Alt+↓ de fábrica)"),
        new("intermitente_der", "Intermitente derecho", "Alt+Right", note: "CSP · Right turn signal (Alt+→ de fábrica)"),
        new("claxon", "Claxon", "H", ActionMode.Hold, note: "AC · Horn (H de fábrica)"),
        new("limpias_mas", "Limpias +", "Alt+NumPad2", note: "CSP · Speed up wipers (Alt+Num2 de fábrica)"),
        new("limpias_menos", "Limpias −", "Alt+NumPad1", note: "CSP · Slow down wipers (Alt+Num1 de fábrica)"),
        new("limpias_off", "Limpias off", "Alt+NumPad0", note: "CSP · Stop wipers (Alt+Num0 de fábrica)"),
        new("limitador", "Limitador de boxes", "F14", note: "CSP · Pit limiter: asígnale F14 en Content Manager"),
        new("extra_a", "Antinieblas (extra A)", "Alt+NumPad7", note: "CSP · Extra option A (Alt+Num7 de fábrica); según el coche es antinieblas, luz extra…"),
        new("camara", "Cámara", "F1", note: "AC · Cambiar cámara (F1)"),
        new("retrovisor", "Retrovisor virtual", "F11", note: "AC · Virtual mirror (F11)"),
        new("mirar_atras", "Mirar atrás", "F15", ActionMode.Hold, note: "AC · Look back: asígnale F15 en Content Manager"),
        new("tc_mas", "TC +", "Ctrl+T", note: "AC · TC arriba (Ctrl+T)"),
        new("tc_menos", "TC −", "Ctrl+Shift+T", note: "AC · TC abajo (Ctrl+Shift+T)"),
        new("abs_mas", "ABS +", "Ctrl+A", note: "AC · ABS arriba (Ctrl+A)"),
        new("abs_menos", "ABS −", "Ctrl+Shift+A", note: "AC · ABS abajo (Ctrl+Shift+A)"),
        new("guardar_clip", "Clip CSP", "Ctrl+Shift+S", note: "CSP · Guarda la repetición de AC de los últimos 30 s (Ctrl+Shift+S). El clip de vídeo de OBS va aparte (pantalla OBS)"),
    ];
}

public sealed class ShiftLightsConfig
{
    /// <summary>Fracción de las RPM máximas a la que se enciende la primera luz.</summary>
    [JsonPropertyName("inicio")] public double Start { get; set; } = 0.70;
    /// <summary>Fracción a la que están todas encendidas y empiezan a parpadear: ¡cambia!</summary>
    [JsonPropertyName("cambio")] public double Shift { get; set; } = 0.94;
}

/// <summary>Zona de la pantalla que se manda al móvil como retrovisor.</summary>
public sealed class MirrorConfig
{
    /// <summary>Monitor a capturar: -1 = donde esté la ventana de AC (o el principal); 0, 1… = por orden de Windows.</summary>
    [JsonPropertyName("monitor")] public int Monitor { get; set; } = -1;
    /// <summary>Zona en fracción de la pantalla (0–1), para que no dependa de la resolución. Se ajusta desde el móvil.</summary>
    [JsonPropertyName("zona")] public MirrorRegion Region { get; set; } = new();
    [JsonPropertyName("fps")] public int Fps { get; set; } = 30;
    /// <summary>Calidad JPEG (1–100).</summary>
    [JsonPropertyName("calidad")] public int Quality { get; set; } = 70;
    /// <summary>Si la zona es más ancha, se reduce a este ancho antes de mandarla (menos Wi-Fi, menos retraso).</summary>
    [JsonPropertyName("anchoMax")] public int MaxWidth { get; set; } = 960;
}

/// <summary>Temas del móvil: el automático se elige por coche/marca; aquí se guardan los fijados desde el móvil.</summary>
public sealed class ThemesConfig
{
    /// <summary>Id del coche de AC → id del tema, p. ej. "ks_toyota_supra_mkiv": "toyota_supra_mkiv".</summary>
    [JsonPropertyName("porCoche")] public Dictionary<string, string> PerCar { get; set; } = [];
}

public sealed class MirrorRegion
{
    // Por defecto: franja centrada arriba, donde AC dibuja el retrovisor virtual (F11).
    [JsonPropertyName("x")] public double X { get; set; } = 0.33;
    [JsonPropertyName("y")] public double Y { get; set; } = 0.0;
    [JsonPropertyName("ancho")] public double Width { get; set; } = 0.34;
    [JsonPropertyName("alto")] public double Height { get; set; } = 0.13;
}

/// <summary>OBS Studio por obs-websocket 5 (Herramientas → Ajustes del servidor WebSocket en OBS).</summary>
public sealed class ObsConfig
{
    /// <summary>Conectarse a OBS. Si OBS está cerrado no pasa nada: simdash lo reintenta solo.</summary>
    [JsonPropertyName("activo")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("host")] public string Host { get; set; } = "127.0.0.1";
    [JsonPropertyName("puerto")] public int Port { get; set; } = 4455;
    /// <summary>La de OBS (Herramientas → Ajustes del servidor WebSocket). Vacía si OBS no pide contraseña.</summary>
    [JsonPropertyName("password")] public string Password { get; set; } = "";
    /// <summary>Entrada de audio que silencia el botón Micro. Vacío = la de Mic/Aux de OBS o la primera captura de entrada de audio.</summary>
    [JsonPropertyName("micro")] public string Mic { get; set; } = "";
}

/// <summary>
/// Forza Horizon/Motorsport: el juego manda la telemetría («Data Out») por UDP a esta IP y puerto. Hay que poner los
/// mismos en el juego (Ajustes → HUD y juego). Ver README → Forza Horizon.
/// </summary>
public sealed class ForzaConfig
{
    /// <summary>Escuchar a Forza en el modo automático. Con "juego": "forza" se escucha siempre.</summary>
    [JsonPropertyName("activo")] public bool Enabled { get; set; } = true;
    /// <summary>IP local en la que escuchar. 127.0.0.1 si Forza va en este mismo PC; "0.0.0.0" para recibir de otro.</summary>
    [JsonPropertyName("ip")] public string Host { get; set; } = "127.0.0.1";
    /// <summary>
    /// 5301 y no el 5300 de siempre: la documentación oficial de FH6 pide evitar del 5200 al 5300, porque el juego
    /// abre ahí su propio socket de salida.
    /// </summary>
    [JsonPropertyName("puerto")] public int Port { get; set; } = 5301;
}

public sealed class VirtualPadConfig
{
    /// <summary>Usar un mando de Xbox virtual (ViGEmBus) en las acciones que tengan "boton".</summary>
    [JsonPropertyName("activo")] public bool Enabled { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<ActionMode>))]
public enum ActionMode
{
    /// <summary>Un toque: pulsar y soltar.</summary>
    [JsonStringEnumMemberName("pulsar")] Tap,
    /// <summary>Mientras mantienes el dedo (claxon, ráfagas).</summary>
    [JsonStringEnumMemberName("mantener")] Hold,
}

public sealed class ActionConfig
{
    public ActionConfig() { }

    public ActionConfig(string id, string name, string keys, ActionMode mode = ActionMode.Tap, string? note = null)
    {
        Id = id; Name = name; Keys = keys; Mode = mode; Note = note;
    }

    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("nombre")] public string Name { get; set; } = "";
    /// <summary>Combinación como en CSP: "L", "Alt+Left", "Ctrl+Shift+T", "F13"… Vacío = sin tecla.</summary>
    [JsonPropertyName("teclas")] public string Keys { get; set; } = "";
    [JsonPropertyName("modo")] public ActionMode Mode { get; set; } = ActionMode.Tap;
    /// <summary>Botón del mando virtual (A, B, X, Y, LB, RB, Back, Start, LS, RS, Arriba, Abajo, Izquierda, Derecha).</summary>
    [JsonPropertyName("boton")] public string? PadButton { get; set; }
    /// <summary>Ocultar el botón en la botonera sin borrar la acción.</summary>
    [JsonPropertyName("visible")] public bool Visible { get; set; } = true;
    [JsonPropertyName("nota")] public string? Note { get; set; }
}

public sealed class ConfigException(string message) : Exception(message);
