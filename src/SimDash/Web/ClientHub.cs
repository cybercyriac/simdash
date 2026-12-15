using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using SimDash.Input;
using SimDash.Music;
using SimDash.Obs;

namespace SimDash.Web;

/// <summary>Móviles conectados por WebSocket: reparte la telemetría y recoge los botones.</summary>
public sealed class ClientHub
{
    private readonly ConcurrentDictionary<int, Channel<byte[]>> _clients = new();
    // Últimos mensajes de cada tipo que un móvil recién conectado necesita sin esperar a que cambien.
    private readonly ConcurrentDictionary<string, byte[]> _sticky = new();
    private int _nextId;

    public int Count => _clients.Count;

    /// <summary>Quién atiende play/pausa/siguiente/volumen (fase de música).</summary>
    public Func<MusicCommand, Task<bool>>? Music { get; set; }

    /// <summary>Quién atiende los temas: (cmd, id) → aviso para el móvil o null.</summary>
    public Func<string?, string?, byte[]?>? Theme { get; set; }

    /// <summary>Quién atiende los botones de OBS: (cmd, arg) → respuesta.</summary>
    public Func<string?, string?, Task<ObsReply>>? Obs { get; set; }

    /// <summary>Solo en modo demo: cambiar de coche (id, o null = el siguiente).</summary>
    public Action<string?>? DemoCar { get; set; }

    public void SetInfo(byte[] info) => SetSticky("info", info);

    /// <summary>El último mensaje de ese tipo que recibiría un móvil al conectarse (para los tests).</summary>
    internal byte[]? Sticky(string kind) => _sticky.TryGetValue(kind, out var m) ? m : null;

    public void SetSticky(string kind, byte[] message)
    {
        _sticky[kind] = message;
        Broadcast(message);
    }

    public void Broadcast(byte[] message)
    {
        foreach (var ch in _clients.Values) ch.Writer.TryWrite(message);
    }

    public async Task RunAsync(WebSocket socket, string remote, ActionService actions, CancellationToken ct)
    {
        int id = Interlocked.Increment(ref _nextId);
        // Un móvil lento no debe frenar a nadie: si se le acumulan mensajes, se tiran los más viejos.
        var outbox = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        if (_sticky.TryGetValue("info", out var info)) outbox.Writer.TryWrite(info);
        foreach (var (kind, msg) in _sticky) if (kind != "info") outbox.Writer.TryWrite(msg);
        _clients[id] = outbox;
        Log.Ok($"Móvil conectado ({remote}). Conectados: {_clients.Count}.");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sender = SendLoopAsync(socket, outbox.Reader, cts.Token);
        try
        {
            await ReceiveLoopAsync(socket, id, actions, cts.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
        finally
        {
            _clients.TryRemove(id, out _);
            actions.ReleaseClient(id);
            cts.Cancel();
            try { await sender; } catch { /* ya cerrado */ }
            Log.Info($"Móvil desconectado ({remote}). Conectados: {_clients.Count}.");
        }
    }

    private static async Task SendLoopAsync(WebSocket socket, ChannelReader<byte[]> reader, CancellationToken ct)
    {
        try
        {
            await foreach (var msg in reader.ReadAllAsync(ct))
            {
                if (socket.State != WebSocketState.Open) break;
                await socket.SendAsync(msg, WebSocketMessageType.Text, true, ct);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
    }

    private void SendTo(int client, byte[] message)
    {
        if (_clients.TryGetValue(client, out var ch)) ch.Writer.TryWrite(message);
    }

    private async Task ReceiveLoopAsync(WebSocket socket, int id, ActionService actions, CancellationToken ct)
    {
        var buffer = new byte[4096];
        bool oversized = false;
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct);
                break;
            }
            // Mensajes nuestros: siempre pequeños. Uno más grande se tira entero (no solo su primer trozo).
            bool skip = oversized || !result.EndOfMessage;
            oversized = !result.EndOfMessage;
            if (skip || result.MessageType != WebSocketMessageType.Text) continue;
            var reply = HandleMessage(buffer.AsSpan(0, result.Count), id, actions, Music, Theme, DemoCar, Obs, SendTo);
            if (reply is not null && _clients.TryGetValue(id, out var ch)) ch.Writer.TryWrite(reply);
        }
    }

    /// <summary>
    /// {"t":"a","id":"luces","p":"tap"|"down"|"up"} → acción; {"t":"m","cmd":"toggle"|"next"|…} → música;
    /// {"t":"tema","cmd":"elegir"|"auto"|"fijar"|"soltar","id":…} → temas; {"t":"demo","cmd":"coche","id":…} → coche de la demo;
    /// {"t":"obs","cmd":"clip"|"grabar"|"replay"|"replay_on"|"escena"|"micro","id":…} → OBS (la respuesta llega luego por <paramref name="later"/>).
    /// Devuelve un aviso para el móvil, si hace falta.
    /// </summary>
    internal static byte[]? HandleMessage(ReadOnlySpan<byte> json, int client, ActionService actions, Func<MusicCommand, Task<bool>>? music = null,
        Func<string?, string?, byte[]?>? theme = null, Action<string?>? demoCar = null,
        Func<string?, string?, Task<ObsReply>>? obs = null, Action<int, byte[]>? later = null)
    {
        string? type = null, actionId = null, phase = null, command = null;
        try
        {
            var reader = new Utf8JsonReader(json);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                string name = reader.GetString()!;
                reader.Read();
                string? value = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                switch (name)
                {
                    case "t": type = value; break;
                    case "id": actionId = value; break;
                    case "p": phase = value; break;
                    case "cmd": command = value; break;
                    default: reader.Skip(); break;
                }
            }
        }
        catch (JsonException) { return null; }

        if (type == "m")
        {
            if (MusicCommands.Parse(command) is not { } cmd) return null;
            if (music is null) return Notice("La música no está disponible en este PC", "musicUnavailable");
            _ = music(cmd).ContinueWith(t => { if (t.IsFaulted) Log.Warn($"Música: {t.Exception!.GetBaseException().Message}"); }, TaskScheduler.Default);
            return null;
        }
        if (type == "obs")
        {
            if (obs is null) return ObsService.SerializeReply(command, new ObsReply(false, "OBS no está disponible", Code: "unavailable"));
            string? cmdName = command;
            _ = obs(cmdName, actionId).ContinueWith(t =>
            {
                var r = t.IsCompletedSuccessfully ? t.Result : new ObsReply(false, $"OBS: {t.Exception?.GetBaseException().Message}", Code: "error", Arg: t.Exception?.GetBaseException().Message);
                if (t.IsFaulted) Log.Warn($"OBS: {t.Exception!.GetBaseException().Message}");
                else Log.File($"Botón OBS «{Log.Safe(cmdName)}» → {(r.Ok ? "hecho" : "falla")}{(r.Ok ? "" : $": {r.Message}")}.", r.Ok ? FileLogLevel.Info : FileLogLevel.Warn);
                later?.Invoke(client, ObsService.SerializeReply(cmdName, r));
            }, TaskScheduler.Default);
            return null;
        }
        if (type == "tema") return theme is null ? Notice("Los temas no están disponibles", "themesUnavailable") : theme(command, actionId);
        if (type == "demo")
        {
            if (command == "coche" && demoCar is not null) demoCar(actionId);
            return null;
        }
        if (type != "a" || actionId is null) return null;
        var ph = phase switch { "down" => ActionPhase.Down, "up" => ActionPhase.Up, _ => ActionPhase.Tap };
        return actions.Handle(client, actionId, ph) switch
        {
            ActionService.Result.NoBinding => Notice($"«{actionId}» no tiene tecla en simdash.json", "noKey", actionId),
            ActionService.Result.Unknown => Notice($"Acción desconocida: {actionId}", "unknownAction", actionId),
            _ => null,
        };
    }

    /// <summary>
    /// Aviso para el móvil: {"t":"aviso","msg":"…","code":"noKey","args":{"id":"…"}}. "msg" (español) sigue ahí para
    /// las webs antiguas; la nueva traduce "code" (notice.&lt;code&gt; en lang/*.json) con "args".
    /// </summary>
    internal static byte[] Notice(string text, string? code = null, string? id = null, string? file = null)
    {
        var msg = new Dictionary<string, object> { ["t"] = "aviso", ["msg"] = text };
        if (code is not null) msg["code"] = code;
        if (id is not null) msg["args"] = new Dictionary<string, string> { ["id"] = id };
        if (file is not null) msg["args"] = new Dictionary<string, string> { ["file"] = file };
        return JsonSerializer.SerializeToUtf8Bytes(msg);
    }
}
