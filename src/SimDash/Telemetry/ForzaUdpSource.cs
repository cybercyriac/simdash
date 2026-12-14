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
/// Elige el juego en cada lectura. En automático manda Forza en cuanto llegan paquetes suyos (los últimos 5 s);
/// si no, Assetto Corsa. AC sigue siendo lo de siempre: sin Forza, todo se comporta como antes.
/// </summary>
public sealed class GameSelector(ITelemetrySource? ac, ForzaUdpSource? forza, GameMode mode) : ITelemetrySource
{
    /// <summary>Tiempo sin paquetes de Forza tras el que, en automático, se vuelve a mirar AC.</summary>
    public const int ForzaHoldMs = 5000;

    private Game? _active;

    public GameMode Mode => mode;

    public bool TryRead(ref RawFrame frame)
    {
        if (forza is not null && (mode == GameMode.Forza || ac is null || forza.HeardWithin(ForzaHoldMs)))
        {
            Switch(Game.Forza);
            return forza.TryRead(ref frame);
        }
        // En automático hay que seguir abriendo el puerto aunque se esté leyendo AC.
        forza?.Start();
        if (ac is null) return false;
        Switch(Game.Ac);
        bool ok = ac.TryRead(ref frame);
        if (ok) frame.Game = Game.Ac;
        return ok;
    }

    private void Switch(Game game)
    {
        if (_active == game) return;
        bool first = _active is null;
        _active = game;
        if (!first && mode == GameMode.Auto)
            Log.Info(game == Game.Forza ? "Llegan datos de Forza: leo Forza." : "Forza ya no manda datos: vuelvo a mirar Assetto Corsa.");
    }

    public void OnAction(string id, Input.ActionPhase phase) => ac?.OnAction(id, phase);

    public void Dispose()
    {
        ac?.Dispose();
        forza?.Dispose();
    }
}
