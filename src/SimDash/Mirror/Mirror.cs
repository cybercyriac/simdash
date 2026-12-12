using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;

namespace SimDash.Mirror;

/// <summary>Zona normalizada (0–1) de la pantalla.</summary>
public readonly record struct Region(double X, double Y, double W, double H)
{
    public const double MinSize = 0.02;

    public static Region From(MirrorRegion r) => new Region(r.X, r.Y, r.Width, r.Height).Clamped();

    /// <summary>Dentro de la pantalla y con un tamaño mínimo.</summary>
    public Region Clamped()
    {
        double w = Math.Clamp(double.IsFinite(W) ? W : 1, MinSize, 1);
        double h = Math.Clamp(double.IsFinite(H) ? H : 1, MinSize, 1);
        double x = Math.Clamp(double.IsFinite(X) ? X : 0, 0, 1 - w);
        double y = Math.Clamp(double.IsFinite(Y) ? Y : 0, 0, 1 - h);
        return new Region(x, y, w, h);
    }

    /// <summary>A píxeles de una pantalla de <paramref name="width"/>×<paramref name="height"/>, con lados pares (los codificadores lo agradecen).</summary>
    public (int X, int Y, int W, int H) ToPixels(int width, int height)
    {
        int x = (int)Math.Round(X * width), y = (int)Math.Round(Y * height);
        int w = Math.Max(16, (int)Math.Round(W * width)) & ~1, h = Math.Max(16, (int)Math.Round(H * height)) & ~1;
        w = Math.Min(w, width & ~1);
        h = Math.Min(h, height & ~1);
        x = Math.Clamp(x, 0, width - w);
        y = Math.Clamp(y, 0, height - h);
        return (x, y, w, h);
    }
}

/// <summary>Qué capturar. <see cref="FullScreen"/> es el modo «ajustar zona»: toda la pantalla, pocas imágenes por segundo.</summary>
public readonly record struct MirrorSettings(int Monitor, Region Region, bool FullScreen, int Fps, int Quality, int MaxWidth);

/// <summary>Una imagen lista para enviar: primer byte = tipo (1 JPEG, 2 SVG), luego la imagen.</summary>
public sealed class MirrorFrame(byte kind, byte[] image)
{
    public const byte Jpeg = 1, Svg = 2;
    public byte[] Wire { get; } = Prefix(kind, image);

    private static byte[] Prefix(byte kind, byte[] image)
    {
        var wire = new byte[image.Length + 1];
        wire[0] = kind;
        image.CopyTo(wire, 1);
        return wire;
    }
}

public interface IMirrorSource : IDisposable
{
    event Action<MirrorFrame>? FrameReady;
    /// <summary>Resolución o error, para enseñarlo en el móvil.</summary>
    string? Status { get; }
    void Start(MirrorSettings settings);
    void Update(MirrorSettings settings);
    void Stop();
}

/// <summary>
/// El retrovisor solo captura mientras algún móvil tiene abierta esa pantalla. A cada móvil se le manda
/// siempre la imagen más reciente: si su Wi-Fi va lenta se saltan imágenes en vez de acumular retraso.
/// </summary>
public sealed class MirrorService
{
    private readonly IMirrorSource _source;
    private readonly SimDashConfig _config;
    private readonly string _configPath;
    private readonly ConcurrentDictionary<int, Viewer> _viewers = new();
    private readonly Lock _gate = new();
    private int _nextId;
    private bool _calibrating;

    public MirrorService(IMirrorSource source, SimDashConfig config, string configPath)
    {
        _source = source;
        _config = config;
        _configPath = configPath;
        _source.FrameReady += OnFrame;
    }

    private sealed class Viewer(WebSocket socket)
    {
        public WebSocket Socket { get; } = socket;
        public MirrorFrame? Latest;
        public readonly SemaphoreSlim Signal = new(0, 1);
        public readonly SemaphoreSlim SendLock = new(1, 1);
    }

    public MirrorSettings Settings()
    {
        var m = _config.Mirror;
        return new MirrorSettings(m.Monitor, Region.From(m.Region), _calibrating, Math.Clamp(m.Fps, 1, 60), Math.Clamp(m.Quality, 10, 100), Math.Clamp(m.MaxWidth, 160, 3840));
    }

    private void OnFrame(MirrorFrame frame)
    {
        foreach (var v in _viewers.Values)
        {
            v.Latest = frame;
            if (v.Signal.CurrentCount == 0) v.Signal.Release();
        }
    }

    public async Task RunViewerAsync(WebSocket socket, string remote, CancellationToken ct)
    {
        int id = Interlocked.Increment(ref _nextId);
        var viewer = new Viewer(socket);
        lock (_gate)
        {
            _viewers[id] = viewer;
            if (_viewers.Count == 1) _source.Start(Settings());
        }
        Log.Info($"Retrovisor abierto en {remote}.");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sender = SendLoopAsync(viewer, cts.Token);
        try
        {
            await SendStatusAsync(viewer, ct);
            await ReceiveLoopAsync(viewer, cts.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
        finally
        {
            cts.Cancel();
            try { await sender; } catch { /* cerrado */ }
            lock (_gate)
            {
                _viewers.TryRemove(id, out _);
                if (_viewers.IsEmpty)
                {
                    _calibrating = false;
                    _source.Stop();
                }
            }
            Log.Info($"Retrovisor cerrado en {remote}.");
        }
    }

    private static async Task SendLoopAsync(Viewer v, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await v.Signal.WaitAsync(ct);
                var frame = Interlocked.Exchange(ref v.Latest, null);
                if (frame is null) continue;
                await v.SendLock.WaitAsync(ct);
                try { await v.Socket.SendAsync(frame.Wire, WebSocketMessageType.Binary, true, ct); }
                finally { v.SendLock.Release(); }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    private async Task ReceiveLoopAsync(Viewer v, CancellationToken ct)
    {
        var buffer = new byte[2048];
        bool oversized = false;
        while (v.Socket.State == WebSocketState.Open)
        {
            var result = await v.Socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close) break;
            // Un mensaje más grande que el búfer se tira entero, no solo su primer trozo.
            bool skip = oversized || !result.EndOfMessage;
            oversized = !result.EndOfMessage;
            if (skip || result.MessageType != WebSocketMessageType.Text) continue;
            if (HandleCommand(buffer.AsSpan(0, result.Count))) await BroadcastStatusAsync(ct);
        }
    }

    /// <summary>
    /// {"cmd":"calibrar"} → pantalla entera para elegir zona; {"cmd":"normal"} → volver;
    /// {"cmd":"zona","x":…,"y":…,"w":…,"h":…} → guardar la zona en simdash.json.
    /// </summary>
    internal bool HandleCommand(ReadOnlySpan<byte> json)
    {
        string? cmd = null;
        double x = double.NaN, y = double.NaN, w = double.NaN, h = double.NaN;
        try
        {
            var r = new Utf8JsonReader(json);
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) return false;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                string name = r.GetString()!;
                r.Read();
                switch (name)
                {
                    case "cmd": cmd = r.TokenType == JsonTokenType.String ? r.GetString() : null; break;
                    case "x": x = r.TokenType == JsonTokenType.Number ? r.GetDouble() : double.NaN; break;
                    case "y": y = r.TokenType == JsonTokenType.Number ? r.GetDouble() : double.NaN; break;
                    case "w": w = r.TokenType == JsonTokenType.Number ? r.GetDouble() : double.NaN; break;
                    case "h": h = r.TokenType == JsonTokenType.Number ? r.GetDouble() : double.NaN; break;
                    default: r.Skip(); break;
                }
            }
        }
        catch (JsonException) { return false; }

        lock (_gate)
        {
            switch (cmd)
            {
                case "calibrar":
                    _calibrating = true;
                    break;
                case "normal":
                    _calibrating = false;
                    break;
                case "zona":
                    if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(w) || double.IsNaN(h)) return false;
                    var region = new Region(x, y, w, h).Clamped();
                    _config.Mirror.Region = new MirrorRegion { X = Math.Round(region.X, 4), Y = Math.Round(region.Y, 4), Width = Math.Round(region.W, 4), Height = Math.Round(region.H, 4) };
                    _calibrating = false;
                    try
                    {
                        _config.Save(_configPath);
                        Log.Ok($"Zona del retrovisor guardada en simdash.json: {region.X:P1}, {region.Y:P1}, {region.W:P1} × {region.H:P1}.");
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        Log.Warn($"No pude guardar simdash.json: {e.Message}");
                    }
                    break;
                default:
                    return false;
            }
            if (!_viewers.IsEmpty) _source.Update(Settings());
        }
        return true;
    }

    private async Task BroadcastStatusAsync(CancellationToken ct)
    {
        foreach (var v in _viewers.Values) await SendStatusAsync(v, ct);
    }

    private async Task SendStatusAsync(Viewer v, CancellationToken ct)
    {
        var s = Settings();
        var json = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?>
        {
            ["t"] = "mirror",
            ["mode"] = s.FullScreen ? "calibrar" : "normal",
            ["zona"] = new Dictionary<string, double> { ["x"] = s.Region.X, ["y"] = s.Region.Y, ["w"] = s.Region.W, ["h"] = s.Region.H },
            ["status"] = _source.Status,
        });
        await v.SendLock.WaitAsync(ct);
        try { await v.Socket.SendAsync(json, WebSocketMessageType.Text, true, ct); }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException) { }
        finally { v.SendLock.Release(); }
    }
}
