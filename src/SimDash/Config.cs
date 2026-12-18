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

    /// <summary>
    /// Solo los móviles emparejados (con el código de 6 cifras que enseña el PC) pueden pulsar teclas, OBS, música,
    /// temas o ver el retrovisor; los demás solo ven la telemetría. false = cualquiera de la red puede con todo.
    /// </summary>
    [JsonPropertyName("emparejamiento")] public bool Pairing { get; set; } = true;

    /// <summary>Nombres extra con los que abres simdash en el móvil (además de la IP, el nombre del PC y localhost).</summary>
    [JsonPropertyName("hostsPermitidos")] public List<string>? AllowedHosts { get; set; }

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

    /// <summary>Pestaña «Drift» del móvil: lo que calcula el PC (ver README → Drift).</summary>
    [JsonPropertyName("drift")] public DriftConfig Drift { get; set; } = new();

    /// <summary>Log a fichero (simdash-datos/simdash.log junto al exe): eventos, nunca telemetría. Ver README → Log.</summary>
    [JsonPropertyName("log")] public LogConfig Log { get; set; } = new();

    [JsonPropertyName("acciones")] public List<ActionConfig> Actions { get; set; } = DefaultActions();

    /// <summary>
    /// Botonera de Forza: se enseña en el móvil cuando el juego que se lee es Forza (con AC, la de "acciones"). Mismo
    /// formato. Si falta en un simdash.json antiguo, se añade con las teclas de fábrica de Forza Horizon 6.
    /// </summary>
    [JsonPropertyName("accionesForza")] public List<ActionConfig> ForzaActions { get; set; } = DefaultForzaActions();

    /// <summary>
    /// Botones de menú de Forza (Esc, Espacio, flechas), nuevos en la botonera: se añaden al final de un
    /// "accionesForza" que ya existía y no los tenía. Los que ya estén (por id, p. ej. añadidos a mano) no se duplican.
    /// Para no verlos, "visible": false (si se borran, vuelven al arrancar). Devuelve cuántos se han añadido.
    /// </summary>
    public int AddMissingMenuActions()
    {
        var have = new HashSet<string>(ForzaActions.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
        var missing = DefaultForzaActions().Where(a => MenuActionIds.Contains(a.Id) && !have.Contains(a.Id)).ToList();
        ForzaActions.AddRange(missing);
        return missing.Count;
    }

    /// <summary>Cuántos botones de menú añadió <see cref="LoadOrCreate(string, out bool, out bool)"/> (para decirlo en consola).</summary>
    [JsonIgnore] public int AddedMenuActions { get; private set; }

    public static readonly string[] MenuActionIds = ["menu_esc", "menu_espacio", "menu_arriba", "menu_abajo", "menu_izq", "menu_der"];

    /// <summary>La botonera del juego que se está leyendo.</summary>
    public List<ActionConfig> ActionsFor(Telemetry.Game game) => game == Telemetry.Game.Forza ? ForzaActions : Actions;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static SimDashConfig LoadOrCreate(string path, out bool created) => LoadOrCreate(path, out created, out _);

    /// <param name="addedForza">
    /// El fichero no tenía "accionesForza" (es de antes de la botonera de Forza) y se ha reescrito con ella. Al
    /// reescribirlo se pierden sus comentarios, como cuando se guarda algo desde el móvil.
    /// </param>
    public static SimDashConfig LoadOrCreate(string path, out bool created, out bool addedForza)
    {
        addedForza = false;
        created = !File.Exists(path);
        if (created)
        {
            var fresh = new SimDashConfig();
            File.WriteAllText(path, JsonSerializer.Serialize(fresh, JsonOptions));
            return fresh;
        }
        SimDashConfig config;
        string text = File.ReadAllText(path);
        try
        {
            config = (JsonSerializer.Deserialize<SimDashConfig>(text, JsonOptions)
                ?? throw new ConfigException($"{path} está vacío.")).Normalized();
        }
        catch (JsonException e)
        {
            throw new ConfigException($"{path} no es JSON válido (línea {e.LineNumber + 1}): {e.Message}");
        }
        if (!HasProperty(text, "accionesForza"))
        {
            config.Save(path);
            addedForza = true;
        }
        else if ((config.AddedMenuActions = config.AddMissingMenuActions()) > 0) config.Save(path);
        return config;
    }

    private static bool HasProperty(string json, string name)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return doc.RootElement.ValueKind == JsonValueKind.Object
            && doc.RootElement.EnumerateObject().Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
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
        Drift ??= new();
        Drift.MinSpeedKmh = Math.Clamp(Drift.MinSpeedKmh, 0, 200);
        Drift.SmoothingMs = Math.Clamp(Drift.SmoothingMs, 0, 1000);
        Log ??= new();
        Forza.Host ??= "127.0.0.1";
        Forza.Forward ??= "";
        Forza.DumpPackets = Math.Clamp(Forza.DumpPackets, 0, 100_000);
        Actions = NormalizedActions(Actions, DefaultActions);
        ForzaActions = NormalizedActions(ForzaActions, DefaultForzaActions);
        return this;
    }

    private static List<ActionConfig> NormalizedActions(List<ActionConfig>? list, Func<List<ActionConfig>> defaults)
    {
        list ??= defaults();
        list.RemoveAll(a => a is null);
        foreach (var a in list)
        {
            a.Id ??= "";
            a.Name ??= "";
            a.Keys ??= "";
        }
        return list;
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

    // Las dos botoneras comparten algunos ids (claxon, camara, mirar_atras) con el mismo nombre de fábrica: un test lo vigila.
    private static readonly Dictionary<string, string> DefaultNames = DefaultActions().Concat(DefaultForzaActions())
        .DistinctBy(a => a.Id, StringComparer.Ordinal).ToDictionary(a => a.Id, a => a.Name, StringComparer.Ordinal);

    /// <summary>
    /// ¿Es el nombre de fábrica de una acción incluida? (Los de simdash.json que nadie ha cambiado.) Entonces el
    /// móvil lo enseña en su idioma; si el usuario lo ha cambiado, se respeta su texto.
    /// </summary>
    public static bool IsDefaultName(string id, string name) =>
        DefaultNames.TryGetValue(id, out var def) && string.Equals(def.Trim(), name.Trim(), StringComparison.Ordinal)
        // Nombre de fábrica anterior: antes de OBS, el clip de CSP se llamaba «Guardar clip».
        || (id == "guardar_clip" && name.Trim() == "Guardar clip");

    /// <summary>Grupos conocidos (el móvil los traduce y los pinta con su color), en el orden en que salen sus zonas.</summary>
    public static readonly string[] KnownGroups = ["coche", "menu", "vista", "ayudas", "extra", "personalizado", "obs"];

    public const string CustomGroup = "personalizado";

    // Grupo de fábrica de cada id (de las dos botoneras; los ids compartidos van en el mismo grupo: un test lo vigila).
    private static readonly Dictionary<string, string> DefaultGroups = DefaultActions().Concat(DefaultForzaActions())
        .DistinctBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(a => a.Id, a => a.Group ?? CustomGroup, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Botones grandes de fábrica en los layouts de volante: lo que se pulsa a ciegas y a menudo (claxon,
    /// intermitentes, warning; en Forza rebobinar, freno de mano y Esc).
    /// </summary>
    private static readonly HashSet<string> BigByDefault = new(StringComparer.OrdinalIgnoreCase)
    {
        "claxon", "intermitente_izq", "intermitente_der", "warning", "rebobinar", "freno_mano", "menu_esc",
    };

    /// <summary>
    /// El grupo de una acción: el de simdash.json → "grupo" (los conocidos, en minúsculas; uno propio, tal cual); sin
    /// poner, el de fábrica de su id; si el id tampoco es de fábrica, "personalizado".
    /// </summary>
    public static string GroupOf(string id, string? group)
    {
        var g = group?.Trim();
        if (string.IsNullOrEmpty(g)) return DefaultGroups.GetValueOrDefault(id, CustomGroup);
        var known = KnownGroups.FirstOrDefault(k => string.Equals(k, g, StringComparison.OrdinalIgnoreCase));
        if (known is not null) return known;
        return g.Length > 24 ? g[..24] : g;
    }

    /// <summary>"grande" o "normal": el de simdash.json → "tamano" si es uno de los dos; si no, el de fábrica de su id.</summary>
    public static bool IsBig(string id, string? size)
    {
        var s = size?.Trim();
        if (string.Equals(s, "grande", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(s, "normal", StringComparison.OrdinalIgnoreCase)) return false;
        return BigByDefault.Contains(id);
    }

    /// <summary>
    /// Teclas por defecto. Las de AC y CSP son las suyas de fábrica; las acciones que no traen tecla
    /// de fábrica usan F13–F24, que no existen en ningún teclado físico y por eso no chocan con nada:
    /// se asignan en Content Manager pulsando el botón del móvil (ver README).
    /// </summary>
    public static List<ActionConfig> DefaultActions() =>
    [
        new("luces", "Luces", "L", group: "coche", note: "AC · Headlights (L de fábrica)"),
        new("largas", "Largas", "Alt+L", group: "coche", note: "CSP · High/low beams (Alt+L de fábrica)"),
        new("rafagas", "Ráfagas", "F13", ActionMode.Hold, group: "coche", note: "AC · Flash headlights: asígnale F13 en Content Manager"),
        new("intermitente_izq", "Intermitente izquierdo", "Alt+Left", group: "coche", note: "CSP · Left turn signal (Alt+← de fábrica)"),
        new("warning", "Warning", "Alt+Down", group: "coche", note: "CSP · Hazards (Alt+↓ de fábrica)"),
        new("intermitente_der", "Intermitente derecho", "Alt+Right", group: "coche", note: "CSP · Right turn signal (Alt+→ de fábrica)"),
        new("claxon", "Claxon", "H", ActionMode.Hold, group: "coche", note: "AC · Horn (H de fábrica)"),
        new("limpias_mas", "Limpias +", "Alt+NumPad2", group: "coche", note: "CSP · Speed up wipers (Alt+Num2 de fábrica)"),
        new("limpias_menos", "Limpias −", "Alt+NumPad1", group: "coche", note: "CSP · Slow down wipers (Alt+Num1 de fábrica)"),
        new("limpias_off", "Limpias off", "Alt+NumPad0", group: "coche", note: "CSP · Stop wipers (Alt+Num0 de fábrica)"),
        new("limitador", "Limitador de boxes", "F14", group: "coche", note: "CSP · Pit limiter: asígnale F14 en Content Manager"),
        new("extra_a", "Antinieblas (extra A)", "Alt+NumPad7", group: "coche", note: "CSP · Extra option A (Alt+Num7 de fábrica); según el coche es antinieblas, luz extra…"),
        new("camara", "Cámara", "F1", group: "vista", note: "AC · Cambiar cámara (F1)"),
        new("retrovisor", "Retrovisor virtual", "F11", group: "vista", note: "AC · Virtual mirror (F11)"),
        new("mirar_atras", "Mirar atrás", "F15", ActionMode.Hold, group: "vista", note: "AC · Look back: asígnale F15 en Content Manager"),
        new("tc_mas", "TC +", "Ctrl+T", group: "ayudas", note: "AC · TC arriba (Ctrl+T)"),
        new("tc_menos", "TC −", "Ctrl+Shift+T", group: "ayudas", note: "AC · TC abajo (Ctrl+Shift+T)"),
        new("abs_mas", "ABS +", "Ctrl+A", group: "ayudas", note: "AC · ABS arriba (Ctrl+A)"),
        new("abs_menos", "ABS −", "Ctrl+Shift+A", group: "ayudas", note: "AC · ABS abajo (Ctrl+Shift+A)"),
        new("guardar_clip", "Clip CSP", "Ctrl+Shift+S", group: "obs", note: "CSP · Guarda la repetición de AC de los últimos 30 s (Ctrl+Shift+S). El clip de vídeo de OBS va aparte (pantalla OBS)"),
    ];

    /// <summary>
    /// Botonera de Forza: las teclas de fábrica de Forza Horizon 6 en teclado (techwiser.com/forza-horizon-6-controls,
    /// mayo de 2026). Se comprueban en el juego en Ajustes → Controles → Cambiar asignación. FH6 no trae tecla de
    /// luces ni de GPS, así que no van; quedan tres huecos «Personalizado» para lo que cada uno asigne.
    /// Teclado y no mando virtual: con un volante conectado, Forza cambia de dispositivo activo (y de perfil de
    /// controles) en cuanto ve un botón de mando; el teclado convive con el volante.
    /// </summary>
    public static List<ActionConfig> DefaultForzaActions() =>
    [
        new("claxon", "Claxon", "H", ActionMode.Hold, group: "coche", note: "FH6 · Horn (H)"),
        new("rebobinar", "Rebobinar", "R", ActionMode.Hold, group: "coche", note: "FH6 · Rewind (R)"),
        new("ping", "Ping / ChaseBreaker", "R", group: "coche", note: "FH6 · Ping / ChaseBreaker (R, la misma que rebobinar: el juego usa una u otra según el momento)"),
        new("camara", "Cámara", "Tab", group: "vista", note: "FH6 · Change camera (Tab)"),
        new("mirar_atras", "Mirar atrás", "Down", ActionMode.Hold, group: "vista", note: "FH6 · Look back (↓)"),
        new("mirar_izq", "Mirar izquierda", "Left", ActionMode.Hold, group: "vista", note: "FH6 · Look left (←)"),
        new("mirar_der", "Mirar derecha", "Right", ActionMode.Hold, group: "vista", note: "FH6 · Look right (→)"),
        new("freno_mano", "Freno de mano", "Space", ActionMode.Hold, group: "coche", note: "FH6 · Handbrake (Espacio)"),
        new("modo_foto", "Modo foto", "P", group: "vista", note: "FH6 · Photo mode (P)"),
        new("mapa", "Mapa", "M", group: "menu", note: "FH6 · Map (M)"),
        new("mini_clasificacion", "Mini clasificación", "L", group: "extra", note: "FH6 · Mini leaderboard (L)"),
        new("telemetria", "Telemetría", "T", group: "extra", note: "FH6 · Telemetry (T)"),
        new("telemetria_ant", "Telemetría anterior", "PageDown", group: "extra", note: "FH6 · Previous telemetry page (AvPág)"),
        new("telemetria_sig", "Telemetría siguiente", "PageUp", group: "extra", note: "FH6 · Next telemetry page (RePág)"),
        new("anna", "ANNA", "C", group: "extra", note: "FH6 · ANNA (C)"),
        new("forza_link", "Forza Link", "V", group: "extra", note: "FH6 · Forza Link (V)"),
        new("opcion_1", "Opción 1", "1", group: "menu", note: "FH6 · ANNA / Forza Link: opción 1 (1)"),
        new("opcion_2", "Opción 2", "2", group: "menu", note: "FH6 · ANNA / Forza Link: opción 2 (2)"),
        new("opcion_3", "Opción 3", "3", group: "menu", note: "FH6 · ANNA / Forza Link: opción 3 (3)"),
        new("opcion_4", "Opción 4", "4", group: "menu", note: "FH6 · ANNA / Forza Link: opción 4 (4)"),
        new("capota", "Capota", "G", group: "coche", note: "FH6 · Convertible roof (G)"),
        new("radio_sig", "Radio siguiente", "Oemplus", group: "extra", note: "FH6 · Next radio station (=)"),
        new("radio_ant", "Radio anterior", "OemMinus", group: "extra", note: "FH6 · Previous radio station (-)"),
        new("activar", "Activar", "Enter", group: "menu", note: "FH6 · Activate (Intro)"),
        // Menús: Forza no manda datos en ellos, pero su botonera sigue activa mientras el juego esté abierto.
        new("menu_esc", "Atrás / Pausa", "Escape", group: "menu", note: "Menús · Atrás y menú de pausa (Esc)"),
        new("menu_espacio", "Espacio", "Space", group: "menu", note: "Menús · Espacio (en carrera es el freno de mano)"),
        new("menu_arriba", "Arriba", "Up", group: "menu", note: "Menús · Flecha arriba"),
        new("menu_abajo", "Abajo", "Down", group: "menu", note: "Menús · Flecha abajo (en carrera, mirar atrás)"),
        new("menu_izq", "Izquierda", "Left", group: "menu", note: "Menús · Flecha izquierda (en carrera, mirar a la izquierda)"),
        new("menu_der", "Derecha", "Right", group: "menu", note: "Menús · Flecha derecha (en carrera, mirar a la derecha)"),
        new("personalizado_1", "Personalizado 1", "", group: "personalizado", note: "Sin tecla: pon aquí una que hayas asignado en el juego"),
        new("personalizado_2", "Personalizado 2", "", group: "personalizado", note: "Sin tecla: pon aquí una que hayas asignado en el juego"),
        new("personalizado_3", "Personalizado 3", "", group: "personalizado", note: "Sin tecla: pon aquí una que hayas asignado en el juego"),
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

    /// <summary>
    /// Las teclas de "accionesForza" se pulsan por posición, como en un teclado US: Forza lee scancodes (la tecla
    /// física), no el carácter. Así su «=» de fábrica es la tecla a la izquierda de Retroceso también en un teclado
    /// español. false = la tecla que escribe ese carácter con tu distribución, como en la botonera de AC.
    /// </summary>
    [JsonPropertyName("teclasPorPosicion")] public bool KeysByPosition { get; set; } = true;

    /// <summary>
    /// "IP:puerto" al que reenviar cada paquete tal cual (otra app de telemetría a la vez que simdash, porque el
    /// juego solo manda a un sitio). Vacío = no se reenvía.
    /// </summary>
    [JsonPropertyName("reenviar")] public string Forward { get; set; } = "";

    /// <summary>
    /// Guardar los N primeros paquetes con el coche en marcha en simdash-datos/forza-muestras-FECHA.bin, con un
    /// resumen de qué campos traen datos en el .txt de al lado. 0 = no (por defecto). También --volcar-forza N.
    /// </summary>
    [JsonPropertyName("volcarPaquetes")] public int DumpPackets { get; set; }
}

/// <summary>
/// Lo que calcula el PC para la pestaña «Drift». La zona buena y el bloqueo de dirección son de cada móvil (Ajustes →
/// Drift), no de aquí.
/// </summary>
public sealed class DriftConfig
{
    /// <summary>Mandar los datos de la pestaña Drift. false = no se calculan ni se mandan (la pestaña se queda esperando).</summary>
    [JsonPropertyName("activo")] public bool Enabled { get; set; } = true;

    /// <summary>Por debajo de esta velocidad (km/h) el ángulo es 0: parado o maniobrando no tiene sentido.</summary>
    [JsonPropertyName("velocidadMinKmh")] public float MinSpeedKmh { get; set; } = 20;

    /// <summary>Suavizado del ángulo: constante de tiempo en ms (0 = sin suavizar). Más, más estable pero con retraso.</summary>
    [JsonPropertyName("suavizadoMs")] public float SmoothingMs { get; set; } = 80;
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

    public ActionConfig(string id, string name, string keys, ActionMode mode = ActionMode.Tap, string? group = null, string? note = null)
    {
        Id = id; Name = name; Keys = keys; Mode = mode; Group = group; Note = note;
    }

    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("nombre")] public string Name { get; set; } = "";
    /// <summary>Combinación como en CSP: "L", "Alt+Left", "Ctrl+Shift+T", "F13"… Vacío = sin tecla.</summary>
    [JsonPropertyName("teclas")] public string Keys { get; set; } = "";
    [JsonPropertyName("modo")] public ActionMode Mode { get; set; } = ActionMode.Tap;
    /// <summary>Botón del mando virtual (A, B, X, Y, LB, RB, Back, Start, LS, RS, Arriba, Abajo, Izquierda, Derecha).</summary>
    [JsonPropertyName("boton")] public string? PadButton { get; set; }
    /// <summary>
    /// Zona de la botonera en la que sale el botón (los layouts «Volante» y «Compacto» del móvil): "coche", "menu",
    /// "vista", "ayudas", "extra", "obs", "personalizado" o un nombre propio (sale como su propia zona, con ese
    /// título). Sin poner (simdash.json de antes), el de fábrica de ese id; si el id no es de fábrica, "personalizado".
    /// </summary>
    [JsonPropertyName("grupo")] public string? Group { get; set; }
    /// <summary>"grande" o "normal": los grandes ocupan el doble en los layouts de volante. Sin poner, el de fábrica de ese id.</summary>
    [JsonPropertyName("tamano")] public string? Size { get; set; }
    /// <summary>Ocultar el botón en la botonera sin borrar la acción.</summary>
    [JsonPropertyName("visible")] public bool Visible { get; set; } = true;
    [JsonPropertyName("nota")] public string? Note { get; set; }
}

public sealed class ConfigException(string message) : Exception(message);
