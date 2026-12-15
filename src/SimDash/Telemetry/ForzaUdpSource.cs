using System.Net;
using System.Net.Sockets;
using System.Text.Json.Serialization;

namespace SimDash.Telemetry;

/// <summary>
/// Escucha el «Data Out» de Forza (UDP, por defecto en 127.0.0.1). El juego manda un paquete por fotograma
/// (60–140 por segundo); aquí se guarda solo el último y el bucle de telemetría lo lee a su ritmo.
/// Funciona igual en Windows que fuera (es un socket normal): los tests lo usan en un puerto libre.
/// </summary>
public sealed class ForzaUdpSource : ITelemetrySource
{
    /// <summary>Sin paquetes nuevos en este tiempo, Forza está en pausa, en un menú o cerrado (no manda nada entonces).</summary>
    public const int StaleMs = 2000;

    private readonly IPAddress _address;
    private readonly int _port;
    private readonly Func<long> _clock;
    private readonly Lock _gate = new();
    private readonly byte[] _latest = new byte[2048];
    private readonly byte[] _copy = new byte[2048];
    private readonly HashSet<int> _reportedLengths = [];
    private readonly CancellationTokenSource _stop = new();
    private Socket? _socket;
    private int _latestLength;
    private long _latestAt = long.MinValue / 2;
    private long _nextBindTry;
    private bool _bindWarned;
    private bool _firstPacketLogged;
    private bool _raceOffLogged;
    private int _lastRaceOn = -1;
    private long _badPackets;
    private readonly LogThrottle _badLog;
    private readonly LogThrottle _raceOnLog;

    public ForzaUdpSource(string? host, int port, Func<long>? clock = null)
    {
        if (!IPAddress.TryParse(host, out var address))
        {
            if (!string.IsNullOrWhiteSpace(host)) Log.Warn($"simdash.json: «forza» → «ip» no es una IP válida («{host}»): uso 127.0.0.1.");
            address = IPAddress.Loopback;
        }
        _address = address;
        _port = port;
        _clock = clock ?? (() => Environment.TickCount64);
        _badLog = new LogThrottle(5, 10 * 60_000, _clock);
        _raceOnLog = new LogThrottle(20, 60_000, _clock);
    }

    /// <summary>Paquetes que no son un Data Out que simdash conozca (demasiado cortos o de longitud rara), desde el arranque.</summary>
    public long BadPackets => Interlocked.Read(ref _badPackets);

    /// <summary>Puerto en el que escucha (el real si se pidió el 0, como en los tests).</summary>
    public int Port => (_socket?.LocalEndPoint as IPEndPoint)?.Port ?? _port;

    public string Address => _address.ToString();

    public bool IsListening => _socket is not null;

    /// <summary>Reenvío opcional de cada paquete a otra app ("forza" → "reenviar").</summary>
    public ForzaForwarder? Forward { get; set; }

    /// <summary>Volcado opcional de paquetes crudos ("forza" → "volcarPaquetes" o --volcar-forza).</summary>
    public ForzaDump? Dump { get; set; }

    /// <summary>Abre el puerto si aún no lo está (reintenta cada 5 s si está ocupado). Devuelve si escucha.</summary>
    public bool Start()
    {
        lock (_gate)
        {
            if (_socket is not null) return true;
            long now = _clock();
            if (now < _nextBindTry) return false;
            _nextBindTry = now + 5000;
            var socket = new Socket(_address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                socket.ExclusiveAddressUse = OperatingSystem.IsWindows();
                socket.Bind(new IPEndPoint(_address, _port));
            }
            catch (SocketException e)
            {
                socket.Dispose();
                if (!_bindWarned)
                {
                    _bindWarned = true;
                    Log.Warn($"Forza: no puedo escuchar en {_address}:{_port} ({e.SocketErrorCode}). ¿Otro programa (SimHub, otro simdash…) usa ese puerto? Cambia «forza» → «puerto» en simdash.json y en el juego. Lo reintento solo.");
                }
                return false;
            }
            _socket = socket;
            if (_bindWarned) Log.Ok($"Forza: ya escucho en {_address}:{Port}.");
            _ = ReceiveLoopAsync(socket, _stop.Token);
            return true;
        }
    }

    private async Task ReceiveLoopAsync(Socket socket, CancellationToken ct)
    {
        var buffer = new byte[_latest.Length];
        while (!ct.IsCancellationRequested)
        {
            int n;
            try
            {
                n = await socket.ReceiveAsync(buffer, SocketFlags.None, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.ConnectionReset or SocketError.MessageSize)
            {
                continue; // ICMP «puerto inalcanzable» de un envío anterior o un datagrama enorme: no es de Forza
            }
            catch (SocketException e)
            {
                Log.Warn($"Forza: error leyendo el UDP ({e.SocketErrorCode}). Reabro el puerto.");
                lock (_gate)
                {
                    if (_socket == socket) _socket = null;
                    _nextBindTry = 0;
                }
                socket.Dispose();
                return;
            }
            OnPacket(buffer.AsSpan(0, n));
        }
    }

    /// <summary>Guarda un paquete recién llegado (público para los tests: así no hace falta red).</summary>
    public void OnPacket(ReadOnlySpan<byte> data)
    {
        Forward?.Send(data);
        if (data.Length < ForzaPacketReader.SledLength)
        {
            CountBad(data.Length, "demasiado corto, se ignora");
            ReportLength(data.Length, $"Forza: llegan paquetes UDP de {data.Length} bytes al puerto {Port}; son demasiado cortos para Data Out (mínimo {ForzaPacketReader.SledLength}) y se ignoran. ¿Es otro programa?");
            return;
        }
        lock (_gate)
        {
            data.CopyTo(_latest);
            _latestLength = data.Length;
            _latestAt = _clock();
        }
        if (Dump is { Done: false } dump)
        {
            try
            {
                if (dump.Add(data))
                    Log.Ok($"Forza: volcado completo, {dump.Saved} paquetes en {dump.BinPath} y el resumen de campos en {dump.SummaryPath}.");
            }
            catch (IOException e)
            {
                Log.Warn($"Forza: no puedo seguir guardando el volcado ({e.Message}); lo dejo.");
                Dump = null;
                dump.Dispose();
            }
        }
        if (!_firstPacketLogged)
        {
            _firstPacketLogged = true;
            ForzaPacketReader.TryRead(data, out var p);
            Log.Ok($"Forza: llega Data Out a {Address}:{Port} ({data.Length} bytes, formato {ForzaPacketReader.Describe(p.Layout)}).");
        }
        if (!ForzaPacketReader.IsKnownLength(data.Length))
        {
            ForzaPacketReader.TryRead(data, out var p);
            CountBad(data.Length, $"longitud desconocida, leído como «{ForzaPacketReader.Describe(p.Layout)}»");
            ReportLength(data.Length, $"Forza: paquete de {data.Length} bytes, una longitud que simdash no conoce (232, 311, 324 o 331). Lo leo como «{ForzaPacketReader.Describe(p.Layout)}»; si algo sale raro en el móvil, abre un issue con este número.");
        }
    }

    /// <summary>Al log, con límite: un programa que mande basura a este puerto a 60 Hz no debe llenar el disco.</summary>
    private void CountBad(int length, string why)
    {
        long total = Interlocked.Increment(ref _badPackets);
        if (!_badLog.Allow(out int quiet)) return;
        Log.File($"Forza: paquete raro de {length} bytes ({why}). Van {total} desde el arranque"
            + (quiet > 0 ? $"; {quiet} sin apuntar desde la línea anterior." : "."), FileLogLevel.Warn);
    }

    private void ReportLength(int length, string message)
    {
        lock (_gate)
        {
            if (_reportedLengths.Count >= 8 || !_reportedLengths.Add(length)) return;
        }
        Log.Warn(message);
    }

    /// <summary>¿Ha llegado algo de Forza (aunque sea en un menú) en los últimos <paramref name="ms"/> ms?</summary>
    public bool HeardWithin(long ms)
    {
        lock (_gate) return _latestLength > 0 && _clock() - _latestAt < ms;
    }

    public bool TryRead(ref RawFrame frame)
    {
        Start();
        int n;
        lock (_gate)
        {
            if (_latestLength == 0 || _clock() - _latestAt >= StaleMs) return false;
            n = _latestLength;
            Buffer.BlockCopy(_latest, 0, _copy, 0, n);
        }
        if (!ForzaPacketReader.TryRead(_copy.AsSpan(0, n), out var p)) return false;
        if (p.IsRaceOn != _lastRaceOn)
        {
            if (_raceOnLog.Allow(out int quiet))
                Log.File(_lastRaceOn < 0 ? $"Forza: IsRaceOn = {p.IsRaceOn} en el primer paquete leído."
                    : $"Forza: IsRaceOn {_lastRaceOn} → {p.IsRaceOn}{(quiet > 0 ? $" ({quiet} cambios más sin apuntar)" : "")}.");
            _lastRaceOn = p.IsRaceOn;
        }
        // FH6 solo manda mientras conduces, pero con IsRaceOn = 0 fuera de las carreras (en libre): eso no es «parado».
        // Solo un paquete sin motor ni movimiento (FH4/FH5 los mandaban a cero en los menús) cuenta como fuera de pista.
        if (!p.HasLiveData) return false;
        if (p.IsRaceOn == 0 && !_raceOffLogged)
        {
            _raceOffLogged = true;
            Log.Info("Forza: llegan datos con IsRaceOn = 0 (conduciendo fuera de una carrera); se enseñan igual.");
        }
        frame.Game = Game.Forza;
        frame.Forza = p;
        frame.CspAlive = false;
        return true;
    }

    public void Dispose()
    {
        _stop.Cancel();
        Forward?.Dispose();
        if (Dump is { Done: false } dump)
        {
            dump.Dispose();
            if (dump.Saved > 0) Log.File($"Forza: volcado cortado al cerrar, {dump.Saved} paquetes en {dump.BinPath}.");
        }
        lock (_gate)
        {
            _socket?.Dispose();
            _socket = null;
        }
    }
}

/// <summary>Qué juego se lee: el de simdash.json → "juego".</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GameMode>))]
public enum GameMode
{
    /// <summary>Forza si llegan sus paquetes; si no, Assetto Corsa.</summary>
    [JsonStringEnumMemberName("auto")] Auto,
    [JsonStringEnumMemberName("ac")] Ac,
    [JsonStringEnumMemberName("forza")] Forza,
}

/// <summary>
/// Elige el juego en cada lectura. En automático:
/// 1. Llegan paquetes de Forza (los últimos 5 s): Forza.
/// 2. Si no, AC manda datos: AC.
/// 3. Si no, el proceso de Forza (FH4/FH5/FH6/FM) está abierto: Forza sigue siendo el juego activo, sin datos.
///    En menús y en pausa Forza no manda Data Out, y es justo cuando hacen falta sus teclas de menú en la botonera.
/// 4. Si no: AC (esperando).
/// Sin Forza abierto, todo se comporta como antes.
/// </summary>
public sealed class GameSelector : ITelemetrySource
{
    /// <summary>Tiempo sin paquetes de Forza tras el que, en automático, se vuelve a mirar AC.</summary>
    public const int ForzaHoldMs = 5000;

    /// <summary>Cada cuánto se mira si el proceso de Forza sigue abierto (listar procesos no es gratis).</summary>
    public const int ProcessCheckMs = 2000;

    private readonly ITelemetrySource? _ac;
    private readonly ForzaUdpSource? _forza;
    private readonly GameMode _mode;
    private readonly Func<string?> _findForza;
    private readonly Func<long> _clock;
    private long _nextProcessCheck = long.MinValue;
    private string? _forzaProcess;
    private Game? _active;
    private string _why = "";

    /// <param name="findForza">Nombre del proceso de Forza abierto, o null (por defecto <see cref="ForzaProcess.Find"/>).</param>
    public GameSelector(ITelemetrySource? ac, ForzaUdpSource? forza, GameMode mode, Func<string?>? findForza = null, Func<long>? clock = null)
    {
        _ac = ac;
        _forza = forza;
        _mode = mode;
        _findForza = findForza ?? ForzaProcess.Find;
        _clock = clock ?? (() => Environment.TickCount64);
    }

    public GameMode Mode => _mode;

    /// <summary>El juego activo aunque no lleguen datos (su botonera es la que enseña el móvil).</summary>
    public Game? ActiveGame => _active;

    /// <summary>El proceso de Forza abierto la última vez que se miró (null si no hay o no se mira).</summary>
    public string? ForzaProcessName => _forzaProcess;

    public bool TryRead(ref RawFrame frame)
    {
        if (_forza is not null && (_mode == GameMode.Forza || _ac is null || _forza.HeardWithin(ForzaHoldMs)))
        {
            bool ok = _forza.TryRead(ref frame);
            Switch(Game.Forza, _mode == GameMode.Forza ? "\"juego\": \"forza\" en simdash.json" : "llega su Data Out");
            return ok;
        }
        // En automático hay que seguir abriendo el puerto aunque se esté leyendo AC.
        _forza?.Start();
        if (_ac is null) return false;
        if (_ac.TryRead(ref frame))
        {
            frame.Game = Game.Ac;
            Switch(Game.Ac, "llegan sus datos");
            return true;
        }
        if (_forza is not null && FindForza() is { } process)
        {
            Switch(Game.Forza, $"{process} abierto; en menús o en pausa no manda datos");
            return false;
        }
        Switch(Game.Ac, _active == Game.Forza ? "Forza se ha cerrado" : "esperando");
        return false;
    }

    private string? FindForza()
    {
        long now = _clock();
        if (now >= _nextProcessCheck)
        {
            _nextProcessCheck = now + ProcessCheckMs;
            try { _forzaProcess = _findForza(); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { _forzaProcess = null; }
        }
        return _forzaProcess;
    }

    private void Switch(Game game, string why)
    {
        if (_active == game && _why == why) return;
        bool first = _active is null, changed = _active != game;
        _active = game;
        _why = why;
        string name = game == Game.Forza ? "Forza" : "Assetto Corsa";
        // Cambio de juego: consola y log. Mismo juego por otro motivo (Forza entra en un menú): solo al log.
        if (changed && !first && _mode == GameMode.Auto) Log.Info($"Juego activo: {name} ({why}).");
        else Log.File($"Juego activo: {name} ({why}).");
    }

    public void OnAction(string id, Input.ActionPhase phase) => _ac?.OnAction(id, phase);

    public void Dispose()
    {
        _ac?.Dispose();
        _forza?.Dispose();
    }
}

/// <summary>¿Hay un Forza abierto? Por nombre de proceso: FH4/FH5/FH6 (ForzaHorizon6…), FM7 (ForzaMotorsport7) y FM 2023 (forza_*).</summary>
public static class ForzaProcess
{
    public static bool IsForzaName(string processName) =>
        processName.StartsWith("forzahorizon", StringComparison.OrdinalIgnoreCase)
        || processName.StartsWith("forzamotorsport", StringComparison.OrdinalIgnoreCase)
        || processName.StartsWith("forza_", StringComparison.OrdinalIgnoreCase);

    /// <summary>El nombre del primer proceso de Forza que esté abierto, o null.</summary>
    public static string? Find()
    {
        string? found = null;
        foreach (var p in System.Diagnostics.Process.GetProcesses())
        {
            try { if (found is null && IsForzaName(p.ProcessName)) found = p.ProcessName; }
            catch (InvalidOperationException) { } // se ha cerrado mientras se miraba
            finally { p.Dispose(); }
        }
        return found;
    }
}
