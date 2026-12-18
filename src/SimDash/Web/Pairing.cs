using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimDash.Web;

/// <summary>Un móvil emparejado tal como se guarda en simdash-datos/dispositivos.json (sin el token: solo su hash).</summary>
public sealed class PairedDevice
{
    /// <summary>Corto y legible, para olvidarlo: «simdash --olvidar 3f9a1c».</summary>
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("nombre")] public string Name { get; set; } = "";
    /// <summary>SHA-256 del token, en hexadecimal. El token en claro solo lo tiene el móvil.</summary>
    [JsonPropertyName("hash")] public string Hash { get; set; } = "";
    [JsonPropertyName("emparejado")] public DateTimeOffset PairedAt { get; set; }
    [JsonPropertyName("visto")] public DateTimeOffset LastSeen { get; set; }
    /// <summary>Módulos que este móvil ha apagado desde sus ajustes (ver <see cref="DevicePairing.Modules"/>). Null = ninguno.</summary>
    [JsonPropertyName("modulosOff")] public List<string>? DisabledModules { get; set; }
    /// <summary>
    /// Layout de la botonera elegido en este móvil (ver <see cref="DevicePairing.Layouts"/>). Null = aún no ha elegido:
    /// el móvil usa el que tuviera guardado él (y lo sube) o el clásico.
    /// </summary>
    [JsonPropertyName("botonera")] public string? Layout { get; set; }
}

/// <summary>Qué pasó al meter un código en el móvil.</summary>
public enum PairResult
{
    Ok,
    /// <summary>Código equivocado; quedan <see cref="PairAttempt.Left"/> intentos con este código.</summary>
    Wrong,
    /// <summary>No hay código vigente: caducó, se gastó o nadie lo ha pedido. Hay que pedir otro.</summary>
    Expired,
    /// <summary>Demasiados fallos seguidos: el emparejamiento está bloqueado un rato.</summary>
    Locked,
}

public sealed record PairAttempt(PairResult Result, string? Token = null, PairedDevice? Device = null, int Left = 0, int RetryAfterSeconds = 0);

/// <summary>
/// Emparejamiento de móviles. La primera vez, el móvil pide un código; el PC lo enseña en su consola (y en /qr si se
/// abre en el propio PC). Quien lo teclea en el móvil recibe un token largo y aleatorio que guarda en su localStorage y
/// manda en cada conexión. Solo un móvil emparejado puede pulsar teclas, OBS, música, temas o ver el retrovisor; sin
/// emparejar se ve la telemetría y nada más.
/// <para>
/// Anti fuerza bruta: un único código vigente a la vez, de 6 cifras, de un solo uso, que caduca a los
/// <see cref="CodeLifetime"/> y se gasta tras <see cref="MaxTriesPerCode"/> fallos. Tras <see cref="MaxFailures"/>
/// fallos en <see cref="FailureWindow"/> se bloquea el emparejamiento durante <see cref="LockTime"/>.
/// </para>
/// </summary>
public sealed class DevicePairing : IDisposable
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(2);
    public const int MaxTriesPerCode = 5;
    public const int MaxFailures = 15;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);
    /// <summary>«visto» se guarda como mucho una vez por este intervalo y móvil, para no escribir el disco a cada conexión.</summary>
    private static readonly TimeSpan SeenGranularity = TimeSpan.FromHours(1);
    public const int MaxDevices = 50;

    /// <summary>
    /// Módulos que cada móvil emparejado puede apagar para sí mismo: conduccion (telemetría y paneles), drift (la
    /// pestaña Drift), botonera, musica, retrovisor, obs. Apagado, el PC no le manda nada de ese módulo ni le acepta
    /// órdenes de él.
    /// </summary>
    public static readonly string[] Modules = ["conduccion", "drift", "botonera", "musica", "retrovisor", "obs"];

    /// <summary>
    /// Layouts de la botonera que cada móvil elige para sí mismo: clasico (la rejilla de siempre), volante (dos zonas,
    /// cruceta de menú y botones grandes), zurdo (el volante en espejo) y compacto (todos los grupos a la vez).
    /// </summary>
    public static readonly string[] Layouts = ["clasico", "volante", "zurdo", "compacto"];

    private readonly string? _path;
    private readonly Func<DateTimeOffset> _now;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, PairedDevice> _byHash = new(StringComparer.Ordinal);
    private readonly Queue<DateTimeOffset> _failures = new();
    private FileSystemWatcher? _watcher;
    private string? _code;
    private DateTimeOffset _codeExpires;
    private int _codeTries;
    private DateTimeOffset _lockedUntil;

    /// <param name="path">simdash-datos/dispositivos.json, o null para no guardar nada (tests).</param>
    /// <param name="enabled">false = "emparejamiento": false en simdash.json: todos los móviles pueden con todo, como antes.</param>
    public DevicePairing(string? path, bool enabled = true, Func<DateTimeOffset>? now = null)
    {
        _path = path;
        Enabled = enabled;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        Load();
    }

    public bool Enabled { get; }

    /// <summary>Se avisa cuando cambia la lista (emparejado, olvidado, o editado el fichero desde fuera): el hub revisa los permisos.</summary>
    public event Action? Changed;

    /// <summary>Aviso de un código nuevo o pedido otra vez: (código, caduca, quién lo pide). Program lo pinta en la consola.</summary>
    public event Action<string, DateTimeOffset, string>? CodeRequested;

    public IReadOnlyList<PairedDevice> Devices
    {
        get { lock (_gate) return [.. _byHash.Values.OrderBy(d => d.PairedAt)]; }
    }

    /// <summary>El código vigente (para enseñarlo en el propio PC), o null.</summary>
    public (string Code, DateTimeOffset Expires)? CurrentCode
    {
        get
        {
            lock (_gate)
            {
                ExpireCode();
                return _code is null ? null : (_code, _codeExpires);
            }
        }
    }

    /// <summary>¿Este token es de un móvil emparejado? Con el emparejamiento desactivado, siempre.</summary>
    public bool IsPaired(string? token) => !Enabled || Find(token) is not null;

    /// <summary>El móvil de ese token, o null. Actualiza «visto».</summary>
    public PairedDevice? Find(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 200) return null;
        string hash = Hash(token);
        bool save = false;
        PairedDevice? device;
        lock (_gate)
        {
            if (!_byHash.TryGetValue(hash, out device)) return null;
            var now = _now();
            if (now - device.LastSeen >= SeenGranularity) { device.LastSeen = now; save = true; }
        }
        if (save) Save();
        return device;
    }

    /// <summary>Módulos apagados por el móvil de ese token (vacío si no está emparejado o no ha apagado nada).</summary>
    public IReadOnlySet<string> DisabledModules(string? token)
    {
        var d = Find(token);
        lock (_gate) return d?.DisabledModules is { Count: > 0 } off ? off.ToHashSet(StringComparer.Ordinal) : EmptySet;
    }

    private static readonly IReadOnlySet<string> EmptySet = new HashSet<string>();

    /// <summary>¿Puede ese móvil usar ese módulo? Hace falta estar emparejado (o el emparejamiento desactivado) y no haberlo apagado.</summary>
    public bool Allows(string? token, string module) => IsPaired(token) && !DisabledModules(token).Contains(module);

    /// <summary>
    /// El móvil apaga o enciende módulos para sí mismo. Solo uno emparejado; se ignoran los nombres que no son módulos y
    /// siempre queda al menos uno encendido. Devuelve si ha cambiado algo.
    /// </summary>
    public bool SetDisabledModules(string? token, IEnumerable<string> off)
    {
        var device = Find(token);
        if (device is null) return false;
        var list = off.Where(Modules.Contains).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (list.Count >= Modules.Length) list.Remove("conduccion");
        lock (_gate)
        {
            var before = device.DisabledModules ?? [];
            if (before.Order(StringComparer.Ordinal).SequenceEqual(list)) return false;
            device.DisabledModules = list.Count == 0 ? null : list;
        }
        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>El layout de la botonera del móvil de ese token, o null (no emparejado o sin elegir).</summary>
    public string? Layout(string? token)
    {
        var d = Find(token);
        lock (_gate) return d?.Layout is { } l && Layouts.Contains(l) ? l : null;
    }

    /// <summary>
    /// El móvil elige layout de botonera para sí mismo. Solo uno emparejado y solo uno de <see cref="Layouts"/>.
    /// Devuelve si ha cambiado algo.
    /// </summary>
    public bool SetLayout(string? token, string? layout)
    {
        var device = Find(token);
        if (device is null || layout is null || !Layouts.Contains(layout)) return false;
        lock (_gate)
        {
            if (device.Layout == layout) return false;
            device.Layout = layout;
        }
        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// El móvil pide código. Si ya hay uno vigente se reutiliza (así, pedirlo muchas veces no da más intentos): solo se
    /// vuelve a enseñar en la consola. Devuelve cuándo caduca, o null si el emparejamiento está bloqueado.
    /// </summary>
    public DateTimeOffset? RequestCode(string requester)
    {
        string code;
        DateTimeOffset expires;
        lock (_gate)
        {
            var now = _now();
            if (now < _lockedUntil) return null;
            ExpireCode();
            if (_code is null)
            {
                _code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
                _codeExpires = now + CodeLifetime;
                _codeTries = 0;
            }
            code = _code;
            expires = _codeExpires;
        }
        CodeRequested?.Invoke(code, expires, requester);
        return expires;
    }

    /// <summary>El móvil teclea el código. Si es el bueno, se gasta y se emite un token nuevo para ese móvil.</summary>
    public PairAttempt TryPair(string? code, string deviceName)
    {
        code = new string((code ?? "").Where(char.IsAsciiDigit).ToArray());
        PairedDevice device;
        string token;
        lock (_gate)
        {
            var now = _now();
            if (now < _lockedUntil) return new PairAttempt(PairResult.Locked, RetryAfterSeconds: (int)Math.Ceiling((_lockedUntil - now).TotalSeconds));
            ExpireCode();
            if (_code is null) return new PairAttempt(PairResult.Expired);
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code.PadRight(6)), Encoding.ASCII.GetBytes(_code)))
            {
                _codeTries++;
                _failures.Enqueue(now);
                while (_failures.Count > 0 && now - _failures.Peek() > FailureWindow) _failures.Dequeue();
                if (_failures.Count >= MaxFailures)
                {
                    _lockedUntil = now + LockTime;
                    _failures.Clear();
                    _code = null;
                    Log.Warn($"Demasiados códigos de emparejamiento equivocados: emparejar queda bloqueado {LockTime.TotalMinutes:0} min.");
                    return new PairAttempt(PairResult.Locked, RetryAfterSeconds: (int)LockTime.TotalSeconds);
                }
                int left = MaxTriesPerCode - _codeTries;
                if (left <= 0)
                {
                    _code = null;
                    return new PairAttempt(PairResult.Expired);
                }
                return new PairAttempt(PairResult.Wrong, Left: left);
            }

            _code = null;
            token = Base64Url(RandomNumberGenerator.GetBytes(32));
            device = new PairedDevice { Id = NewId(), Name = Clean(deviceName), Hash = Hash(token), PairedAt = now, LastSeen = now };
            _byHash[device.Hash] = device;
            // Un tope por si algo se vuelve loco: se van los que llevan más tiempo sin conectarse.
            while (_byHash.Count > MaxDevices) _byHash.Remove(_byHash.Values.MinBy(d => d.LastSeen)!.Hash);
        }
        Save();
        Changed?.Invoke();
        return new PairAttempt(PairResult.Ok, token, device);
    }

    /// <summary>Olvida un móvil por su id («todos» = todos). Devuelve cuántos se han olvidado.</summary>
    public int Revoke(string id)
    {
        int removed;
        lock (_gate)
        {
            var victims = id == "todos" || id == "all"
                ? _byHash.Keys.ToList()
                : _byHash.Values.Where(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)).Select(d => d.Hash).ToList();
            foreach (var h in victims) _byHash.Remove(h);
            removed = victims.Count;
        }
        if (removed > 0)
        {
            Save();
            Changed?.Invoke();
        }
        return removed;
    }

    /// <summary>
    /// Vigila el fichero: «simdash --olvidar» desde otra ventana, o borrarlo a mano, se aplica al momento en el simdash
    /// que está en marcha.
    /// </summary>
    public void WatchFile()
    {
        if (_path is null || _watcher is not null) return;
        var dir = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(dir);
        _watcher = new FileSystemWatcher(dir, Path.GetFileName(_path)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        FileSystemEventHandler reload = (_, _) =>
        {
            Thread.Sleep(100); // que termine de escribirse
            if (Load()) Changed?.Invoke();
        };
        _watcher.Changed += reload;
        _watcher.Created += reload;
        _watcher.Deleted += reload;
        _watcher.Renamed += (s, e) => reload(s, e);
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose() => _watcher?.Dispose();

    /// <summary>Relee el fichero. Devuelve si la lista ha cambiado.</summary>
    private bool Load()
    {
        if (_path is null) return false;
        List<PairedDevice> list = [];
        try
        {
            if (File.Exists(_path))
                list = JsonSerializer.Deserialize<DevicesFile>(File.ReadAllText(_path), SimDashConfig.JsonOptions)?.Devices ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // se está escribiendo: ya llegará otro aviso
        }
        catch (JsonException e)
        {
            Log.Warn($"{_path} no es JSON válido ({e.Message}): ningún móvil queda emparejado hasta que lo arregles o lo borres.");
        }
        lock (_gate)
        {
            var before = _byHash.Keys.ToHashSet(StringComparer.Ordinal);
            _byHash.Clear();
            foreach (var d in list)
                if (d is not null && IsHexHash(d.Hash)) _byHash[d.Hash.ToLowerInvariant()] = d;
            return !before.SetEquals(_byHash.Keys);
        }
    }

    private void Save()
    {
        if (_path is null) return;
        try
        {
            string json;
            lock (_gate) json = JsonSerializer.Serialize(new DevicesFile { Devices = [.. _byHash.Values.OrderBy(d => d.PairedAt)] }, SimDashConfig.JsonOptions);
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"No pude guardar {_path}: {e.Message}");
        }
    }

    private void ExpireCode()
    {
        if (_code is not null && _now() >= _codeExpires) _code = null;
    }

    private string NewId()
    {
        string id;
        do id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3));
        while (_byHash.Values.Any(d => d.Id == id));
        return id;
    }

    internal static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static bool IsHexHash(string? h) => h is { Length: 64 } && h.All(char.IsAsciiHexDigit);

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Clean(string name)
    {
        var s = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (s.Length > 60) s = s[..60];
        return s.Length == 0 ? "?" : s;
    }

    /// <summary>
    /// Nombre para reconocer el móvil en la lista: «Android · Chrome», «iPhone · Safari»… sacado del User-Agent. No es
    /// un dato de seguridad: solo ayuda a saber cuál olvidar.
    /// </summary>
    public static string DeviceName(string? userAgent)
    {
        string ua = userAgent ?? "";
        string os = ua.Contains("iPhone") ? "iPhone" : ua.Contains("iPad") ? "iPad" : ua.Contains("Android") ? "Android"
            : ua.Contains("Windows") ? "Windows" : ua.Contains("Mac OS X") ? "Mac" : ua.Contains("CrOS") ? "ChromeOS" : ua.Contains("Linux") ? "Linux" : "";
        string browser = ua.Contains("Edg/") || ua.Contains("EdgA/") ? "Edge" : ua.Contains("SamsungBrowser") ? "Samsung Internet"
            : ua.Contains("Firefox/") || ua.Contains("FxiOS") ? "Firefox" : ua.Contains("OPR/") ? "Opera"
            : ua.Contains("Chrome/") || ua.Contains("CriOS") ? "Chrome" : ua.Contains("Safari/") ? "Safari" : "";
        var parts = new[] { os, browser }.Where(p => p.Length > 0).ToArray();
        return parts.Length == 0 ? "?" : string.Join(" · ", parts);
    }

    private sealed class DevicesFile
    {
        [JsonPropertyName("dispositivos")] public List<PairedDevice> Devices { get; set; } = [];
    }
}
