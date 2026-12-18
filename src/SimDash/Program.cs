using System.Net;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SimDash;
using SimDash.Input;
using SimDash.Mirror;
using SimDash.Music;
using SimDash.Obs;
using SimDash.Setup;
using SimDash.Telemetry;
using SimDash.Themes;
using SimDash.Web;

Console.OutputEncoding = Encoding.UTF8;
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    if (e.ExceptionObject is Exception ex) Log.Exception("Error inesperado", ex);
    else Log.Error($"Error inesperado: {e.ExceptionObject}");
    Log.StopFile(); // que llegue al disco antes de que se cierre el proceso
    Program.PauseIfDoubleClicked(1);
};
// Una tarea que falló sin que nadie mirase su error: no tumba simdash, pero queda en el log.
TaskScheduler.UnobservedTaskException += (_, e) => Log.File($"Error en segundo plano: {e.Exception.GetBaseException()}", FileLogLevel.Error);
ConsoleSetup.DisableQuickEdit();

// «simdash --dispositivos» / «--olvidar id»: gestionar los móviles emparejados y salir.
if (DeviceCli.TryRun(args, AppContext.BaseDirectory, Console.Out) is { } devicesExit) return devicesExit;

var cli = Cli.Parse(args);
if (cli.Error is not null)
{
    Console.Error.WriteLine(cli.Error);
    Console.Error.WriteLine();
    Cli.PrintHelp();
    return 2;
}
if (cli.Help)
{
    Cli.PrintHelp();
    return 0;
}
if (cli.SummaryFile is { } summaryFile)
{
    // --forza-resumen: el resumen de un volcado (o de una captura con el mismo formato), sin arrancar nada más.
    if (!File.Exists(summaryFile)) { Console.Error.WriteLine($"No existe {summaryFile}."); return 2; }
    Console.WriteLine(ForzaFieldSummary.Build(ForzaDump.ReadFile(summaryFile)));
    return 0;
}

if (cli.ReplayFile is { } replayFile && !File.Exists(replayFile))
{
    Console.Error.WriteLine($"No existe {replayFile}.");
    return 2;
}

// Carpeta del exe (en single-file, BaseDirectory es la del .exe; con «dotnet simdash.dll», la del dll).
string appDir = AppContext.BaseDirectory;
string configPath = Path.GetFullPath(cli.ConfigPath ?? Path.Combine(appDir, "simdash.json"));

string logPath = Path.Combine(appDir, "simdash-datos", "simdash.log");
SimDashConfig config;
bool created, addedForza;
try
{
    config = SimDashConfig.LoadOrCreate(configPath, out created, out addedForza);
    Log.StartFile(logPath, config.Log);
}
catch (ConfigException e)
{
    // Sin config no hay "log" que leer: el error se guarda con las opciones por defecto.
    Log.StartFile(logPath, new LogConfig());
    Log.Error(e.Message);
    Log.StopFile();
    return Program.PauseIfDoubleClicked(1);
}
if (cli.Port is { } port) config.Port = port;
if (cli.Game is { } game) config.Game = game;
if (cli.DumpForza is { } dumpForza) config.Forza.DumpPackets = dumpForza;
Program.LogStartup(config, configPath, cli);
if (created) Log.Ok($"Creado {configPath} con las teclas por defecto.");
if (config.AddedMenuActions > 0) Log.Ok($"Añadidos a \"accionesForza\" {config.AddedMenuActions} botones de menú de Forza (Esc, Espacio, flechas). Los que ya tenías no se duplican.");
if (addedForza) Log.Ok($"Añadida a {configPath} la botonera de Forza (\"accionesForza\") con las teclas de fábrica de Forza Horizon 6.");

if (cli.Firewall) return Firewall.Install(config);

bool demo = cli.Demo;
if (!demo && !OperatingSystem.IsWindows())
{
    Log.Warn("Sin Windows no hay Assetto Corsa que leer: arrancando en modo demo (usa --demo para no ver este aviso).");
    demo = true;
}

var (actions, actionErrors) = ActionDef.FromConfig(config.Actions);
foreach (var err in actionErrors) Log.Warn($"simdash.json: {err}");
var (forzaActions, forzaErrors) = ActionDef.FromConfig(config.ForzaActions, byPosition: config.Forza.KeysByPosition);
foreach (var err in forzaErrors) Log.Warn($"simdash.json → accionesForza: {err}");

DemoSource? demoSource = demo ? new DemoSource(cli.DemoRotateSeconds) : null;
// Forza: se escucha su UDP con "juego": "forza", o en automático si "forza" → "activo" (por defecto sí).
bool listenForza = !demo && (config.Game == GameMode.Forza || (config.Game == GameMode.Auto && config.Forza.Enabled));
GameMode waitFor = demo ? (cli.DemoForza ? GameMode.Forza : GameMode.Ac) : listenForza ? config.Game : GameMode.Ac;
ITelemetrySource source;
IKeySender keys;
IVirtualPad? pad = null;
IMusicSource music;
IMirrorSource mirror;
IObsSource obs = demoSource is not null ? new DemoObsSource() : new ObsClient(config.Obs);
#if WINDOWS
if (demoSource is not null)
{
    source = Program.CreateDemoSource(cli, demoSource);
    keys = new ConsoleKeySender();
    music = new DemoMusicSource();
    mirror = new DemoMirrorSource();
}
else
{
    source = new GameSelector(
        config.Game == GameMode.Forza ? null : new AcSharedMemorySource(),
        listenForza ? Program.CreateForzaSource(config.Forza, appDir) : null,
        config.Game);
    keys = new WindowsKeySender();
    music = new WindowsMusicSource();
    mirror = new WgcMirrorSource();
    if (config.VirtualPad.Enabled) pad = VigemPad.TryCreate();
    if (config.InstallCspApp && config.Game != GameMode.Forza) CspAppInstaller.Run(config, appDir);
}
#else
source = Program.CreateDemoSource(cli, demoSource!);
keys = new ConsoleKeySender();
music = new DemoMusicSource();
mirror = new DemoMirrorSource();
#endif

// Una botonera por juego: la de AC ("acciones") o la de Forza ("accionesForza"), según lo que se lea.
await using var actionService = new ActionService(actions, forzaActions, waitFor == GameMode.Forza ? Game.Forza : Game.Ac,
    keys, pad, config.TapMs, config.HoldMaxMs, demo ? source.OnAction : null);

var lan = Network.LanAddresses();
var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = appDir });
builder.WebHost.UseKestrelHttpsConfiguration();
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; });
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Logging.AddProvider(new FileLoggerProvider()); // avisos y errores de Kestrel/ASP.NET también al log

System.Security.Cryptography.X509Certificates.X509Certificate2? ca = null;
if (config.Https)
{
    try
    {
        ca = Certificates.LoadOrCreateCa(Path.Combine(appDir, "simdash-datos", "simdash-ca.pfx"));
        var serverCert = Certificates.CreateServer(ca, lan);
        builder.WebHost.ConfigureKestrel(k => k.ListenAnyIP(config.HttpsPort, l => l.UseHttps(serverCert)));
    }
    catch (Exception e)
    {
        Log.Warn($"HTTPS desactivado: {e.Message}");
        ca = null;
    }
}
builder.WebHost.ConfigureKestrel(k => k.ListenAnyIP(config.Port));

var hub = new ClientHub { Music = music.CommandAsync, Obs = obs.CommandAsync, DemoCar = demoSource is null ? null : demoSource.NextCar };
var themeWarnings = new List<string>();
var catalog = ThemeCatalog.Load(Path.Combine(appDir, "simdash-temas"), themeWarnings);
foreach (var w in themeWarnings) Log.Warn(w);
var themes = new ThemeService(catalog, demoSource ?? (ICarInfoSource)new AcCarInfoSource(config.AcFolder), config, configPath, hub, demo);
hub.Theme = themes.HandleCommand;
// Emparejamiento: sin él, cualquiera en la red podría pulsar teclas en este PC. Los tokens (hasheados) en simdash-datos.
using var pairing = new DevicePairing(DeviceCli.DevicesPath(appDir), config.Pairing);
pairing.CodeRequested += (code, expires, who) => PairingConsole.ShowCode(code, who, (int)(expires - DateTimeOffset.UtcNow).TotalSeconds);
pairing.WatchFile();
hub.Pairing = pairing;
Program.PairingNote = config.Pairing
    ? $"  Móviles emparejados: {pairing.Devices.Count} (simdash --dispositivos). Uno nuevo pide un código que sale aquí."
    : "  Emparejamiento desactivado en simdash.json: cualquiera en tu red puede pulsar los botones.";
// --dev: la web sale de la carpeta del repo y se recarga sola en el móvil al guardar (nunca en el exe normal).
string? webFolder = cli.WebFolder ?? (cli.Dev ? DevReload.FindRepoWeb() : null);
if (cli.Dev && webFolder is null) Log.Warn("--dev: no encuentro src/SimDash/web; uso la web incluida y sin recarga en vivo (pasa --web carpeta).");
using var devReload = cli.Dev && webFolder is not null ? new DevReload(webFolder, hub) : null;
if (devReload is not null) Log.Ok($"--dev: sirviendo y vigilando {webFolder} (el móvil se recarga solo al guardar).");
var files = new StaticFiles(webFolder);
builder.Services.AddSingleton(hub);
builder.Services.AddHostedService(_ => new TelemetryService(source, hub, config, actionService, themes, demo, waitFor, config.Forza.Port));
builder.Services.AddHostedService(_ => new MusicService(music, hub));
builder.Services.AddHostedService(_ => new ObsService(obs, hub));
var mirrorService = new MirrorService(mirror, config, configPath);
// El retrovisor solo captura con un juego abierto (lo dice la telemetría): sin juego no se gasta CPU/GPU ni se enseña el escritorio.
hub.GameRunningChanged += running => mirrorService.SetGameRunning(running);

var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(5) });
// Contra el DNS rebinding: solo se responde si llaman a este PC por su IP, su nombre o localhost.
var hostCheck = new HostCheck(config.AllowedHosts);
app.Use((ctx, next) => hostCheck.InvokeAsync(ctx, next));

app.Map("/ws", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    if (!OriginCheck.IsAllowed(ctx.Request)) { Log.Warn($"WebSocket rechazado: Origin «{ctx.Request.Headers.Origin}» no es esta web."); ctx.Response.StatusCode = 403; return; }
    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
    await hub.RunAsync(socket, ctx.Connection.RemoteIpAddress?.ToString() ?? "?", actionService, ctx.RequestAborted, PairingEndpoints.IsLocal(ctx));
});

// Retrovisor: imágenes binarias en su propio WebSocket para no frenar la telemetría.
app.Map("/ws/retrovisor", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    if (!OriginCheck.IsAllowed(ctx.Request)) { Log.Warn($"WebSocket rechazado: Origin «{ctx.Request.Headers.Origin}» no es esta web."); ctx.Response.StatusCode = 403; return; }
    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
    // La pantalla del PC solo para móviles emparejados con el retrovisor encendido: su primer mensaje es {"t":"hola","token":…}.
    // Se vuelve a mirar antes de cada imagen: olvidar el móvil o apagarle el retrovisor lo corta al momento.
    bool localMirror = PairingEndpoints.IsLocal(ctx);
    if (await PairingProtocol.GateAsync(socket, pairing, ctx.RequestAborted, localMirror) is not { } mirrorToken) return;
    await mirrorService.RunViewerAsync(socket, ctx.Connection.RemoteIpAddress?.ToString() ?? "?", ctx.RequestAborted,
        () => (localMirror && !pairing.IsPaired(mirrorToken)) || pairing.Allows(mirrorToken, "retrovisor"));
});

// Carátula de lo que suena. El móvil la pide con ?k=<hash> para no quedarse con una vieja en caché.
app.MapGet("/api/caratula", (HttpContext ctx) =>
{
    if (music.Artwork is not { } art) return Results.NotFound();
    ctx.Response.Headers.CacheControl = "public, max-age=86400";
    return Results.Bytes(art.Data, art.ContentType);
});

app.MapPairing(pairing);

app.MapGet("/certificado", (HttpContext ctx) =>
{
    if (ca is null) return Results.NotFound("HTTPS desactivado en simdash.json");
    ctx.Response.Headers.ContentDisposition = "attachment; filename=simdash-ca.crt";
    return Results.Bytes(ca.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Cert), "application/x-x509-ca-cert");
});

app.MapGet("/api/estado", () => Results.Json(new
{
    version = Program.Version,
    httpPort = config.Port,
    httpsPort = ca is not null ? config.HttpsPort : (int?)null,
}));

app.MapGet("/qr", (HttpContext ctx) =>
{
    string url = Program.PhoneUrl(lan, config.Port);
    // Abierta en el propio PC, la página enseña también el código de emparejamiento y los móviles emparejados.
    string html = QrPage.Html(url, Network.SvgQr(url), ctx.Request.Headers.AcceptLanguage, pairing.Enabled && PairingEndpoints.IsLocal(ctx));
    return Results.Content(html, "text/html; charset=utf-8");
});

// Con patrón explícito: el MapFallback() sin patrón no recibe rutas con extensión (app.js, *.png…).
app.MapFallback("{**path}", async (HttpContext ctx) =>
{
    if (!await files.TryServeAsync(ctx)) ctx.Response.StatusCode = 404;
});

try
{
    await app.StartAsync();
}
catch (IOException e)
{
    Log.Error($"No se pudo abrir el puerto {config.Port}: {e.Message}. ¿Hay otro simdash abierto? Cambia \"puerto\" en simdash.json.");
    Log.StopFile();
    return Program.PauseIfDoubleClicked(1);
}
Log.File($"Web escuchando: http en el puerto {config.Port}{(ca is not null ? $", https en el {config.HttpsPort}" : ", sin https")}; {lan.Count} IP de red local. "
    + (demo ? "Modo demo." : listenForza ? $"Forza: UDP en {config.Forza.Host}:{config.Forza.Port}." : "Forza: no se escucha."));

string reading = demo
    ? cli.ReplayFile is not null ? "Reproduciendo un volcado de Forza en bucle; los botones no pulsan teclas."
    : cli.DemoForza ? "Modo DEMO de Forza: telemetría inventada como la manda Data Out; los botones no pulsan teclas." : "Modo DEMO: telemetría inventada, los botones no pulsan teclas."
    : !listenForza ? "Leyendo la memoria compartida de Assetto Corsa."
    : config.Game == GameMode.Forza ? $"Escuchando el Data Out de Forza (UDP) en {config.Forza.Host}:{config.Forza.Port}."
    : $"Leyendo Assetto Corsa (memoria compartida) o Forza (Data Out por UDP en {config.Forza.Host}:{config.Forza.Port}), el que esté en marcha.";
Program.PrintBanner(config, lan, demo, reading, ca is not null, configPath, files.Count);
await app.WaitForShutdownAsync();
Log.File("simdash se cierra.");
source.Dispose();
music.Dispose();
mirror.Dispose();
obs.Dispose();
Log.StopFile();
return 0;

public partial class Program
{
    public static string Version { get; } =
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0";

    /// <summary>Línea del emparejamiento en el cartel de arranque.</summary>
    public static string? PairingNote { get; set; }

    public static string PhoneUrl(IReadOnlyList<IPAddress> lan, int port) =>
        $"http://{(lan.Count > 0 ? lan[0] : IPAddress.Loopback)}:{port}/";

    public static void PrintBanner(SimDashConfig cfg, IReadOnlyList<IPAddress> lan, bool demo, string reading, bool https, string configPath, int webFiles)
    {
        string url = PhoneUrl(lan, cfg.Port);
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"  simdash {Version} · Assetto Corsa / Forza → móvil");
        Console.ResetColor();
        Console.WriteLine($"  {reading}");
        Console.WriteLine();
        Console.Write("  Abre en el móvil: ");
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine(url);
        Console.ResetColor();
        Console.WriteLine();
        foreach (var line in Network.ConsoleQr(url))
        {
            Console.Write("  ");
            Console.BackgroundColor = ConsoleColor.White;
            Console.ForegroundColor = ConsoleColor.Black;
            Console.Write(line);
            Console.ResetColor();
            Console.WriteLine();
        }
        Console.WriteLine();
        if (lan.Count > 1) Console.WriteLine($"  Otras IPs de este PC: {string.Join(", ", lan.Skip(1))}");
        if (https && lan.Count > 0)
            Console.WriteLine($"  Para instalarla como app (HTTPS): https://{lan[0]}:{cfg.HttpsPort}/   certificado: {url}certificado");
        Console.WriteLine($"  QR grande en el PC: http://localhost:{cfg.Port}/qr");
        Console.WriteLine($"  Teclas y opciones: {configPath}");
        if (PairingNote is not null) Console.WriteLine(PairingNote);
        if (OperatingSystem.IsWindows() && !demo)
            Console.WriteLine("  ¿El móvil no conecta? Ejecuta «simdash --firewall» una vez y mira que la red del PC sea privada.");
        if (webFiles == 0) Log.Warn("Este exe no lleva la web dentro (¿compilado sin la carpeta web?).");
        Console.WriteLine("  Ctrl+C para salir.");
        Console.WriteLine();
    }

    private static string JsonName<T>(T value) => System.Text.Json.JsonSerializer.Serialize(value, SimDashConfig.JsonOptions).Trim('"');

    /// <summary>Primeras líneas del log: versión, sistema y un resumen de simdash.json (sin la contraseña de OBS).</summary>
    internal static void LogStartup(SimDashConfig c, string configPath, Cli cli)
    {
        Log.File($"simdash {Version} arranca · {System.Runtime.InteropServices.RuntimeInformation.OSDescription} · .NET {Environment.Version}"
            + (cli.Demo ? (cli.DemoForza ? " · demo de Forza" : " · demo") : ""));
        Log.File($"Config: {configPath} · puerto {c.Port}, https {(c.Https ? $"sí ({c.HttpsPort})" : "no")}, {c.RateHz} Hz, juego {JsonName(c.Game)}, "
            + $"forza {(c.Forza.Enabled ? "sí" : "no")} {c.Forza.Host}:{c.Forza.Port}, obs {(c.Obs.Enabled ? "sí" : "no")} {c.Obs.Host}:{c.Obs.Port} "
            + $"({(c.Obs.Password.Length > 0 ? "con" : "sin")} contraseña), mando virtual {(c.VirtualPad.Enabled ? "sí" : "no")}, "
            + $"acciones {c.Actions.Count}, accionesForza {c.ForzaActions.Count}, pulsación {c.TapMs} ms, log {JsonName(c.Log.Level)}.");
    }

    /// <summary>La fuente de la demo: un volcado de Forza reproducido, la demo de Forza o la de AC.</summary>
    internal static ITelemetrySource CreateDemoSource(Cli cli, DemoSource demo)
    {
        if (cli.ReplayFile is { } file)
        {
            var replay = new ForzaReplaySource(ForzaDump.ReadFile(file));
            Log.Ok($"Reproduciendo {Path.GetFileName(file)}: {replay.Count} paquetes, {replay.LengthMs / 1000:0.0} s en bucle.");
            return replay;
        }
        return cli.DemoForza ? new DemoForzaSource(demo) : demo;
    }

    /// <summary>El UDP de Forza con el reenvío y el volcado opcionales de simdash.json.</summary>
    internal static ForzaUdpSource CreateForzaSource(ForzaConfig c, string appDir)
    {
        var src = new ForzaUdpSource(c.Host, c.Port);
        src.Forward = ForzaForwarder.TryCreate(c.Forward, c.Host, c.Port, out var error);
        if (error is not null) Log.Warn($"simdash.json: {error}");
        if (src.Forward is { } fwd) Log.Info($"Forza: reenvío cada paquete a {fwd.Target}.");
        if (c.DumpPackets > 0)
        {
            try
            {
                src.Dump = new ForzaDump(Path.Combine(appDir, "simdash-datos"), c.DumpPackets);
                Log.Info($"Forza: guardo los {c.DumpPackets} primeros paquetes con el coche en marcha en {src.Dump.BinPath}.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Forza: no puedo crear el volcado en simdash-datos ({e.Message}).");
            }
        }
        return src;
    }

    /// <summary>Si se abrió con doble clic, que no se cierre la ventana antes de leer el error.</summary>
    public static int PauseIfDoubleClicked(int code)
    {
        if (OperatingSystem.IsWindows() && !Console.IsInputRedirected)
        {
            Console.WriteLine("Pulsa una tecla para salir…");
            Console.ReadKey(true);
        }
        return code;
    }
}

sealed record Cli(bool Demo, bool Help, bool Firewall, int? Port, string? ConfigPath, string? WebFolder, string? Error, double DemoRotateSeconds = 0, bool Dev = false, bool DemoForza = false, GameMode? Game = null,
    int? DumpForza = null, string? SummaryFile = null, string? ReplayFile = null)
{
    /// <summary>--volcar-forza sin número: unos 10 s a 60 paquetes por segundo.</summary>
    public const int DefaultDumpPackets = 600;

    public static Cli Parse(string[] args)
    {
        bool demo = false, help = false, firewall = false, dev = false, demoForza = false;
        GameMode? game = null;
        int? port = null;
        double rotate = 0;
        string? config = null, web = null, summary = null, replay = null;
        int? dump = null;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (a)
            {
                case "--demo": demo = true; break;
                case "--demo-forza": demo = true; demoForza = true; break;
                case "--juego" or "--game":
                    game = Next()?.ToLowerInvariant() switch { "auto" => GameMode.Auto, "ac" => GameMode.Ac, "forza" => GameMode.Forza, _ => null };
                    if (game is null) return Fail("--juego necesita auto, ac o forza.");
                    break;
                case "-h" or "--help" or "/?" or "--ayuda": help = true; break;
                case "--firewall": firewall = true; break;
                case "--dev": dev = true; break;
                case "--volcar-forza" or "--dump-forza":
                    if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                    {
                        if (!int.TryParse(args[++i], out var nd) || nd is < 1 or > 100_000) return Fail("--volcar-forza necesita un número de paquetes (1-100000).");
                        dump = nd;
                    }
                    else dump = DefaultDumpPackets;
                    break;
                case "--forza-resumen" or "--forza-summary":
                    summary = Next(); if (summary is null) return Fail("--forza-resumen necesita la ruta de un .bin de volcado."); break;
                case "--reproducir-forza" or "--replay-forza":
                    replay = Next(); if (replay is null) return Fail("--reproducir-forza necesita la ruta de un .bin de volcado.");
                    demo = true; demoForza = true;
                    break;
                case "--puerto" or "--port":
                    if (!int.TryParse(Next(), out var p) || p is < 1 or > 65535) return Fail("--puerto necesita un número (1-65535).");
                    port = p;
                    break;
                case "--config": config = Next(); if (config is null) return Fail("--config necesita una ruta."); break;
                case "--web": web = Next(); if (web is null) return Fail("--web necesita una carpeta."); break;
                case "--demo-rotar":
                    if (!double.TryParse(Next(), System.Globalization.CultureInfo.InvariantCulture, out var s) || s < 5) return Fail("--demo-rotar necesita los segundos (5 o más).");
                    rotate = s;
                    demo = true;
                    break;
                default: return Fail($"Opción desconocida: {a}");
            }
        }
        return new Cli(demo, help, firewall, port, config, web, null, rotate, dev, demoForza, game, dump, summary, replay);

        static Cli Fail(string msg) => new(false, false, false, null, null, null, msg);
    }

    public static void PrintHelp() => Console.WriteLine("""
        simdash: dashboard en el móvil para Assetto Corsa y Forza.

          simdash                 Lee AC (o Forza, si llega su Data Out por UDP) y sirve la web del móvil (puerto 8080).
          simdash --juego forza   Solo Forza (también "ac" o "auto"; por defecto, "juego" de simdash.json).
          simdash --demo          Telemetría inventada, sin AC (para probar la web). Cambia de coche desde el móvil (🎨).
          simdash --demo-forza    Demo como la vería Forza: sin testigos de luces, gasolina en %, etc.
          simdash --demo-rotar 30 Demo que cambia de coche cada 30 s (Supra, Civic Type R, M3, RS 3, Evo) para ver los temas.
          simdash --volcar-forza 600  Guarda 600 paquetes de Forza (con el coche en marcha) y un resumen de sus campos en simdash-datos.
          simdash --forza-resumen f.bin  Resumen de campos de un volcado (qué llega con datos y qué a 0).
          simdash --reproducir-forza f.bin  Reproduce en bucle un volcado de Forza como si llegara del juego (sin pulsar teclas).
          simdash --firewall      Crea la regla del Firewall de Windows (solo redes privadas). Pide administrador.
          simdash --puerto 9000   Otro puerto (también se puede poner en simdash.json).
          simdash --config ruta   Usar otro simdash.json.
          simdash --web carpeta   Servir la web desde una carpeta en vez de la incluida (desarrollo).
          simdash --dev           Desarrollo: web de src/SimDash/web (o --web) y el móvil se recarga solo al guardar.
          simdash --dispositivos  Lista los móviles emparejados (los únicos que pueden pulsar botones).
          simdash --olvidar id    Olvida un móvil emparejado («todos» = todos); tendrá que emparejarse otra vez.
        """);
}
