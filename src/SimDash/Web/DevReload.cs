namespace SimDash.Web;

/// <summary>
/// Solo con <c>--dev</c>: vigila la carpeta de la web (la del repo, no la embebida) y avisa a los móviles por el
/// WebSocket de siempre: {"t":"dev","cmd":"css"} si solo ha cambiado CSS (el móvil cambia la hoja sin recargar)
/// o {"t":"dev","cmd":"reload"} para todo lo demás. Sin <c>--dev</c> no existe y el exe se porta como siempre.
/// </summary>
public sealed class DevReload : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly ClientHub _hub;
    private readonly Lock _gate = new();
    private Timer? _timer;
    private bool _onlyCss = true;

    public DevReload(string folder, ClientHub hub)
    {
        _hub = hub;
        _watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        _watcher.Changed += OnChange;
        _watcher.Created += OnChange;
        _watcher.Renamed += OnChange;
        _watcher.Deleted += OnChange;
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Lo que hay que mandar para un cambio en <paramref name="paths"/>: "css" si todos son .css, si no "reload".</summary>
    internal static string CommandFor(IEnumerable<string> paths) =>
        paths.All(p => p.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) ? "css" : "reload";

    private void OnChange(object sender, FileSystemEventArgs e)
    {
        // Los editores guardan con ficheros temporales (~, .tmp, .swp): no cuentan.
        if (e.Name is null || e.Name.EndsWith('~') || e.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
            || e.Name.EndsWith(".swp", StringComparison.OrdinalIgnoreCase)) return;
        lock (_gate)
        {
            _onlyCss &= CommandFor([e.FullPath]) == "css";
            // Un guardado dispara varios eventos seguidos: se espera a que se calme.
            _timer ??= new Timer(_ => Fire(), null, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(150, Timeout.Infinite);
        }
    }

    private void Fire()
    {
        string cmd;
        lock (_gate)
        {
            cmd = _onlyCss ? "css" : "reload";
            _onlyCss = true;
        }
        Log.Info($"--dev: web cambiada → {(cmd == "css" ? "recargo el CSS" : "recargo la página")} en {_hub.Count} móvil(es).");
        _hub.Broadcast(System.Text.Encoding.UTF8.GetBytes($$"""{"t":"dev","cmd":"{{cmd}}"}"""));
    }

    /// <summary>La carpeta src/SimDash/web del repo, buscando hacia arriba desde el exe y desde la carpeta actual.</summary>
    public static string? FindRepoWeb()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                foreach (var rel in new[] { Path.Combine("src", "SimDash", "web"), "web" })
                {
                    var candidate = Path.Combine(dir.FullName, rel);
                    if (File.Exists(Path.Combine(candidate, "index.html")) && File.Exists(Path.Combine(candidate, "app.js"))) return candidate;
                }
            }
        }
        return null;
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _timer?.Dispose();
    }
}
