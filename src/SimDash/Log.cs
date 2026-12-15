using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SimDash;

/// <summary>
/// Mensajes cortos en la consola de simdash, con hora y color; y, si está activo, el mismo mensaje en
/// <c>simdash-datos/simdash.log</c> (ver <see cref="LogFile"/>). Lo que solo interesa para averiguar un problema
/// (cada botón pulsado, IsRaceOn de Forza, paquetes raros…) va solo al fichero con <see cref="File"/> y <see cref="Debug"/>.
/// Nunca se registra nada por fotograma.
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static LogFile? _file;

    public static void Info(string msg) => Write(FileLogLevel.Info, msg, ConsoleColor.Gray);
    public static void Ok(string msg) => Write(FileLogLevel.Info, msg, ConsoleColor.Green);
    public static void Warn(string msg) => Write(FileLogLevel.Warn, msg, ConsoleColor.Yellow);
    public static void Error(string msg) => Write(FileLogLevel.Error, msg, ConsoleColor.Red);

    /// <summary>Solo a la consola: lo que no sirve para diagnosticar o es de tu vida (la canción que suena).</summary>
    public static void ConsoleOnly(string msg) => WriteConsole(msg, ConsoleColor.Gray);

    /// <summary>Solo al fichero (no ensucia la consola): eventos para diagnosticar.</summary>
    public static void File(string msg, FileLogLevel level = FileLogLevel.Info) => _file?.Write(level, msg);

    /// <summary>Solo al fichero y solo con "nivel": "detalle".</summary>
    public static void Debug(string msg) => _file?.Write(FileLogLevel.Debug, msg);

    /// <summary>Un error con excepción: en consola el mensaje; en el fichero, además, la traza.</summary>
    public static void Exception(string context, Exception e)
    {
        WriteConsole($"{context}: {e.Message}", ConsoleColor.Red);
        _file?.Write(FileLogLevel.Error, $"{context}: {e}");
    }

    /// <summary>Ruta del fichero de log abierto, o null.</summary>
    public static string? FilePath => _file?.Path;

    /// <summary>Abre (o cierra, con "activo": false) el fichero de log. Si no se puede abrir, simdash sigue sin él.</summary>
    public static void StartFile(string path, LogConfig config)
    {
        StopFile();
        if (!config.Enabled) return;
        try
        {
            _file = new LogFile(path, config.Level, (long)(Math.Clamp(config.MaxMB, 0.1, 100) * 1024 * 1024), Math.Clamp(config.Keep, 0, 9));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            WriteConsole($"No puedo escribir el log en {path} ({e.Message}); sigo sin él.", ConsoleColor.Yellow);
        }
    }

    /// <summary>Escribe lo pendiente y cierra el fichero (al salir, o antes de que un error tumbe el proceso).</summary>
    public static void StopFile()
    {
        var f = Interlocked.Exchange(ref _file, null);
        f?.Dispose();
    }

    public static void Flush() => _file?.Flush();

    /// <summary>Texto que viene de fuera (un id mandado por el móvil): corto y sin saltos de línea.</summary>
    public static string Safe(string? text, int max = 40)
    {
        if (text is null) return "(nada)";
        var sb = new StringBuilder(Math.Min(text.Length, max));
        foreach (char c in text)
        {
            if (sb.Length >= max) { sb.Append('…'); break; }
            sb.Append(char.IsControl(c) ? '·' : c);
        }
        return sb.ToString();
    }

    private static void Write(FileLogLevel level, string msg, ConsoleColor color)
    {
        WriteConsole(msg, color);
        _file?.Write(level, msg);
    }

    private static void WriteConsole(string msg, ConsoleColor color)
    {
        lock (Gate)
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.Write($"{DateTime.Now:HH:mm:ss} ");
            Console.ForegroundColor = color;
            Console.WriteLine(msg);
            Console.ResetColor();
        }
    }
}

/// <summary>Cuánto se escribe en el fichero de log.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FileLogLevel>))]
public enum FileLogLevel
{
    /// <summary>Todo, también lo de <see cref="Log.Debug"/>.</summary>
    [JsonStringEnumMemberName("detalle")] Debug,
    [JsonStringEnumMemberName("info")] Info,
    [JsonStringEnumMemberName("aviso")] Warn,
    [JsonStringEnumMemberName("error")] Error,
}

/// <summary><c>"log"</c> en simdash.json.</summary>
public sealed class LogConfig
{
    /// <summary>Escribir <c>simdash-datos/simdash.log</c> junto al exe.</summary>
    [JsonPropertyName("activo")] public bool Enabled { get; set; } = true;
    /// <summary>"error", "aviso", "info" (por defecto) o "detalle".</summary>
    [JsonPropertyName("nivel")] public FileLogLevel Level { get; set; } = FileLogLevel.Info;
    /// <summary>Al pasar de este tamaño, el log se renombra a simdash.1.log y se empieza otro.</summary>
    [JsonPropertyName("maxMB")] public double MaxMB { get; set; } = 2;
    /// <summary>Cuántos logs antiguos se guardan (simdash.1.log, simdash.2.log…).</summary>
    [JsonPropertyName("antiguos")] public int Keep { get; set; } = 2;
}

/// <summary>
/// El fichero de log: una línea por evento («2026-05-20 21:04:13.120 INFO  …»), en un búfer que se vuelca cada
/// segundo (y en el acto si es un aviso o un error), con rotación por tamaño. Antes de escribir quita lo personal:
/// el nombre de usuario de las rutas (C:\Users\…), las IP que no son locales y cualquier «password=…».
/// </summary>
internal sealed partial class LogFile : IDisposable
{
    private readonly Lock _gate = new();
    private readonly FileLogLevel _min;
    private readonly long _maxBytes;
    private readonly int _keep;
    private readonly Func<DateTime> _clock;
    private readonly Timer _flushTimer;
    private StreamWriter? _writer;
    private long _size;
    private bool _dirty;
    private bool _broken;

    public string Path { get; }

    public LogFile(string path, FileLogLevel min, long maxBytes, int keep, Func<DateTime>? clock = null)
    {
        Path = path;
        _min = min;
        _maxBytes = Math.Max(4096, maxBytes);
        _keep = keep;
        _clock = clock ?? (() => DateTime.Now);
        Open();
        _flushTimer = new Timer(_ => Flush(), null, 1000, 1000);
    }

    public void Write(FileLogLevel level, string msg)
    {
        if (level < _min) return;
        string line = $"{_clock():yyyy-MM-dd HH:mm:ss.fff} {Label(level),-5} {Redact(msg)}";
        lock (_gate)
        {
            if (_broken || _writer is null) return;
            try
            {
                _writer.WriteLine(line);
                _size += Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
                _dirty = true;
                if (level >= FileLogLevel.Warn) FlushLocked();
                if (_size >= _maxBytes) Rotate();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                // Disco lleno, fichero bloqueado…: el log no puede tumbar simdash. Se deja de escribir.
                _broken = true;
                Console.Error.WriteLine($"simdash: el log deja de escribirse ({e.Message}).");
            }
        }
    }

    public void Flush()
    {
        lock (_gate)
        {
            try { FlushLocked(); }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { _broken = true; }
        }
    }

    private void FlushLocked()
    {
        if (!_dirty || _writer is null) return;
        _writer.Flush();
        _dirty = false;
    }

    private void Open()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        var stream = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _size = stream.Length;
        _writer = new StreamWriter(stream, new UTF8Encoding(false), 8192);
    }

    /// <summary>simdash.log → simdash.1.log → simdash.2.log…; el más viejo se borra.</summary>
    private void Rotate()
    {
        _writer!.Dispose();
        _writer = null;
        try
        {
            if (_keep == 0) File.Delete(Path);
            else
            {
                File.Delete(Old(_keep));
                for (int i = _keep - 1; i >= 1; i--)
                    if (File.Exists(Old(i))) File.Move(Old(i), Old(i + 1));
                File.Move(Path, Old(1));
            }
        }
        catch (IOException)
        {
            // Otro simdash tiene el log abierto: se sigue en el mismo fichero.
        }
        Open();
    }

    internal string Old(int n) =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, $"{System.IO.Path.GetFileNameWithoutExtension(Path)}.{n}{System.IO.Path.GetExtension(Path)}");

    private static string Label(FileLogLevel level) => level switch
    {
        FileLogLevel.Debug => "DEBUG",
        FileLogLevel.Info => "INFO",
        FileLogLevel.Warn => "WARN",
        _ => "ERROR",
    };

    [GeneratedRegex(@"(?i)\b([a-z]:[\\/]+(?:users|usuarios|documents and settings)[\\/]+)[^\\/:*?""<>|\r\n]+")]
    private static partial Regex UserPath();

    [GeneratedRegex(@"(?<![\d.])(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})(?![\d.])")]
    private static partial Regex Ipv4();

    [GeneratedRegex(@"(?i)\b(password|passwd|pwd|contraseña|token|secret)(""?\s*[:=]\s*""?)[^\s"",;}]+")]
    private static partial Regex Secret();

    /// <summary>Lo que no debe acabar en un log que alguien pueda pegar en un issue.</summary>
    internal static string Redact(string msg)
    {
        msg = UserPath().Replace(msg, "$1<usuario>");
        msg = Ipv4().Replace(msg, m =>
        {
            int[] b = [.. Enumerable.Range(1, 4).Select(i => int.Parse(m.Groups[i].Value))];
            if (b.Any(x => x > 255)) return m.Value;
            if (b[0] == 127 || b.All(x => x == 0)) return m.Value; // local: dice dónde escucha simdash, no quién eres
            return $"x.x.x.{b[3]}";
        });
        msg = Secret().Replace(msg, "$1$2***");
        return msg.ReplaceLineEndings(" ⏎ ");
    }

    public void Dispose()
    {
        _flushTimer.Dispose();
        lock (_gate)
        {
            try { _writer?.Dispose(); }
            catch (IOException) { }
            _writer = null;
        }
    }
}

/// <summary>
/// Para eventos que pueden repetirse sin parar (paquetes raros de otro programa, IsRaceOn que va y viene): como mucho
/// <paramref name="perWindow"/> líneas por ventana; las que se callan se cuentan y se dicen en la siguiente línea.
/// </summary>
internal sealed class LogThrottle(int perWindow, long windowMs, Func<long>? clock = null)
{
    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly Lock _gate = new();
    private long _windowStart = long.MinValue / 2;
    private int _inWindow;
    private int _suppressed;

    /// <summary>¿Se puede escribir esta? <paramref name="suppressed"/>: cuántas se han callado desde la última escrita.</summary>
    public bool Allow(out int suppressed)
    {
        lock (_gate)
        {
            long now = _clock();
            if (now - _windowStart >= windowMs)
            {
                _windowStart = now;
                _inWindow = 0;
            }
            if (_inWindow >= perWindow)
            {
                _suppressed++;
                suppressed = 0;
                return false;
            }
            _inWindow++;
            suppressed = _suppressed;
            _suppressed = 0;
            return true;
        }
    }
}
