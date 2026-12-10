using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using SimDash.Input;

namespace SimDash.Web;

/// <summary>Móviles conectados por WebSocket: reparte la telemetría y recoge los botones.</summary>
public sealed class ClientHub
{
    private readonly ConcurrentDictionary<int, Channel<byte[]>> _clients = new();
    private int _nextId;
    private volatile byte[] _info = "{\"t\":\"info\"}"u8.ToArray();

    public int Count => _clients.Count;

    public void SetInfo(byte[] info)
    {
        _info = info;
        Broadcast(info);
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
        outbox.Writer.TryWrite(_info);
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

    private async Task ReceiveLoopAsync(WebSocket socket, int id, ActionService actions, CancellationToken ct)
    {
        var buffer = new byte[4096];
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct);
                break;
            }
            if (!result.EndOfMessage || result.MessageType != WebSocketMessageType.Text) continue; // mensajes nuestros: siempre pequeños
            var reply = HandleMessage(buffer.AsSpan(0, result.Count), id, actions);
            if (reply is not null && _clients.TryGetValue(id, out var ch)) ch.Writer.TryWrite(reply);
        }
    }

    /// <summary>{"t":"a","id":"luces","p":"tap"|"down"|"up"} → acción. Devuelve un aviso para el móvil, si hace falta.</summary>
    internal static byte[]? HandleMessage(ReadOnlySpan<byte> json, int client, ActionService actions)
    {
        string? type = null, actionId = null, phase = null;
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
                    default: reader.Skip(); break;
                }
            }
        }
        catch (JsonException) { return null; }

        if (type != "a" || actionId is null) return null;
        var ph = phase switch { "down" => ActionPhase.Down, "up" => ActionPhase.Up, _ => ActionPhase.Tap };
        return actions.Handle(client, actionId, ph) switch
        {
            ActionService.Result.NoBinding => Notice($"«{actionId}» no tiene tecla en simdash.json"),
            ActionService.Result.Unknown => Notice($"Acción desconocida: {actionId}"),
            _ => null,
        };
    }

    private static byte[] Notice(string text) =>
        JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["t"] = "aviso", ["msg"] = text });
}
