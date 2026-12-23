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
    // Quién es cada móvil (el token que mandó en {"t":"hola"}, si es de uno emparejado) y qué tipos de mensaje no hay
    // que mandarle porque ha apagado su módulo. Local = el navegador del propio PC: ese no necesita emparejarse (lo que
    // corre en el PC ya puede pulsar teclas por su cuenta).
    private readonly ConcurrentDictionary<int, ClientAccess> _access = new();
    private sealed record ClientAccess(string? Token, IReadOnlySet<string> Muted, bool Local = false);
    private static readonly IReadOnlySet<string> NoMuted = new HashSet<string>();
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

    /// <summary>
    /// Emparejamiento: sin él (o desactivado) cualquier móvil puede con todo. Con él, un móvil sin emparejar solo
    /// recibe la telemetría: el servidor rechaza sus botones, música, OBS y temas. Uno emparejado puede además apagar
    /// módulos para sí mismo: no se le manda nada de ellos ni se le aceptan sus órdenes.
    /// </summary>
    public DevicePairing? Pairing
    {
        get => _pairing;
        set
        {
            if (_pairing is not null) _pairing.Changed -= RefreshAccess;
            _pairing = value;
            if (_pairing is not null) _pairing.Changed += RefreshAccess;
        }
    }
    private DevicePairing? _pairing;

    /// <summary>¿Hay un juego abierto (llega telemetría)? El retrovisor solo captura entonces.</summary>
    public bool GameRunning { get; private set; }

    public event Action<bool>? GameRunningChanged;

    public void SetGameRunning(bool running)
    {
        if (GameRunning == running) return;
        GameRunning = running;
        GameRunningChanged?.Invoke(running);
    }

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
        string? kind = null;
        bool kindRead = false;
        foreach (var (id, ch) in _clients)
        {
            if (_access.TryGetValue(id, out var a) && a.Muted.Count > 0)
            {
                if (!kindRead) { kind = KindOf(message); kindRead = true; }
                if (kind is not null && a.Muted.Contains(kind)) continue;
            }
            ch.Writer.TryWrite(message);
        }
    }

    /// <summary>El "t" de un mensaje JSON nuestro ("tel", "music"…), o null.</summary>
    internal static string? KindOf(ReadOnlySpan<byte> json)
    {
        try
        {
            var r = new Utf8JsonReader(json);
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) return null;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                bool isType = r.ValueTextEquals("t"u8);
                r.Read();
                if (isType) return r.TokenType == JsonTokenType.String ? r.GetString() : null;
                r.Skip();
            }
        }
        catch (JsonException) { }
        return null;
    }

    /// <summary>Qué tipos de mensaje deja de recibir un móvil por cada módulo que apaga.</summary>
    internal static IReadOnlySet<string> MutedKinds(IReadOnlySet<string> disabledModules)
    {
        var muted = new HashSet<string>(StringComparer.Ordinal);
        if (disabledModules.Contains("conduccion")) muted.Add("tel");
        if (disabledModules.Contains("drift")) muted.Add("drift");
        if (disabledModules.Contains("musica")) muted.Add("music");
        if (disabledModules.Contains("obs")) { muted.Add("obs"); muted.Add("obsres"); }
        return muted;
    }

    /// <param name="local">Conexión desde el propio PC (localhost): puede actuar sin emparejarse.</param>
    public async Task RunAsync(WebSocket socket, string remote, ActionService actions, CancellationToken ct, bool local = false)
    {
        int id = Interlocked.Increment(ref _nextId);
        // Un móvil lento no debe frenar a nadie: si se le acumulan mensajes, se tiran los más viejos.
        var outbox = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        if (_sticky.TryGetValue("info", out var info)) outbox.Writer.TryWrite(info);
        foreach (var (kind, msg) in _sticky) if (kind != "info") outbox.Writer.TryWrite(msg);
        _access[id] = new ClientAccess(null, NoMuted, local);
        outbox.Writer.TryWrite(AccessMessage(null, local));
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
            _access.TryRemove(id, out _);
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
            var span = buffer.AsSpan(0, result.Count);
            if (PairingProtocol.ReadHello(span) is { } hello)
            {
                // {"t":"hola","token":"…"}: el móvil dice quién es (o se lo quita: token vacío).
                bool isLocal = IsLocal(id);
                _access[id] = AccessFor(hello, isLocal);
                SendTo(id, AccessMessage(hello, isLocal));
                continue;
            }
            if (PairingProtocol.ReadModules(span) is { } off)
            {
                // {"t":"modulos","off":[…]}: el móvil apaga o enciende módulos para sí mismo (solo si está emparejado).
                string? token = _access.GetValueOrDefault(id)?.Token;
                if (Pairing?.SetDisabledModules(token, off) != true) SendTo(id, AccessMessage(token, IsLocal(id)));
                continue;
            }
            if (PairingProtocol.ReadLayout(span) is { } layout)
            {
                // {"t":"botonera","layout":"volante"}: el móvil guarda en el PC su layout de botonera (solo si está emparejado;
                // si no, se lo queda él). Es cosa de cómo se ve: no hace falta tener la botonera encendida.
                string? token = _access.GetValueOrDefault(id)?.Token;
                if (Pairing?.SetLayout(token, layout) != true) SendTo(id, AccessMessage(token, IsLocal(id)));
                continue;
            }
            var reply = HandleMessage(span, id, actions, Music, Theme, DemoCar, Obs, SendTo, type => Gate(id, type));
            if (reply is not null && _clients.TryGetValue(id, out var ch)) ch.Writer.TryWrite(reply);
        }
    }

    /// <summary>
    /// ¿Puede este móvil mandar un mensaje de ese tipo? Null = sí; si no, el aviso para él. Se mira en cada mensaje:
    /// olvidarlo o apagar un módulo surte efecto al momento.
    /// </summary>
    internal byte[]? Gate(int client, string type)
    {
        if (Pairing is not { } p) return null;
        var access = _access.GetValueOrDefault(client);
        string? token = access?.Token;
        if (access?.Local == true && token is null) return null;
        if (!p.IsPaired(token)) return Notice("Este móvil no está emparejado: solo puede ver la telemetría", "notPaired");
        string? module = type switch { "a" => "botonera", "m" => "musica", "obs" => "obs", _ => null };
        if (module is not null && p.DisabledModules(token).Contains(module)) return Notice("Ese módulo está apagado en este móvil", "moduleOff");
        return null;
    }

    private bool IsLocal(int client) => _access.GetValueOrDefault(client)?.Local == true;

    private ClientAccess AccessFor(string? token, bool local) =>
        Pairing?.Find(token) is null ? new ClientAccess(null, NoMuted, local) : new ClientAccess(token, MutedKinds(Pairing.DisabledModules(token)), local);

    /// <summary>
    /// {"t":"acceso","emparejado":…,"necesario":…,"olvidado":…,"modulosOff":[…],"botonera":…}: si el móvil puede
    /// actuar, si su token ya no vale, qué módulos ha apagado y qué layout de botonera ha elegido.
    /// </summary>
    private byte[] AccessMessage(string? sentToken, bool local)
    {
        bool required = Pairing is { Enabled: true };
        bool valid = sentToken is { Length: > 0 } && Pairing!.IsPaired(sentToken);
        bool paired = !required || local || valid;
        var off = Pairing?.DisabledModules(sentToken) ?? NoMuted;
        // En el PC no hace falta emparejar: no se le ofrece (necesario = false), salvo para sus módulos si ya lo está.
        return PairingProtocol.Access(paired, required && !(local && !valid), forgotten: required && !valid && sentToken is { Length: > 0 }, off,
            // Layout de botonera: solo el de un móvil emparejado de verdad; sin emparejamiento, el móvil se guarda el suyo.
            required && valid ? Pairing!.Layout(sentToken) : null);
    }

    /// <summary>
    /// Tras emparejar, olvidar o cambiar módulos: cada conexión recibe su estado actualizado (una olvidada deja de poder
    /// actuar; un módulo apagado deja de llegar).
    /// </summary>
    private void RefreshAccess()
    {
        foreach (var id in _clients.Keys)
        {
            string? token = _access.GetValueOrDefault(id)?.Token;
            bool isLocal = IsLocal(id);
            _access[id] = AccessFor(token, isLocal);
            SendTo(id, AccessMessage(token, isLocal));
        }
    }

    /// <summary>
    /// {"t":"a","id":"luces","p":"tap"|"down"|"up"} → acción; {"t":"m","cmd":"toggle"|"next"|…} → música;
    /// {"t":"tema","cmd":"elegir"|"auto"|"fijar"|"soltar","id":…} → temas; {"t":"demo","cmd":"coche","id":…} → coche de la demo;
    /// {"t":"obs","cmd":"clip"|"grabar"|"replay"|"replay_on"|"escena"|"micro","id":…} → OBS (la respuesta llega luego por <paramref name="later"/>).
    /// Devuelve un aviso para el móvil, si hace falta. Si <paramref name="gate"/> pone pegas (móvil sin emparejar, o
    /// con ese módulo apagado), no se hace nada: solo se devuelve su aviso.
    /// </summary>
    internal static byte[]? HandleMessage(ReadOnlySpan<byte> json, int client, ActionService actions, Func<MusicCommand, Task<bool>>? music = null,
        Func<string?, string?, byte[]?>? theme = null, Action<string?>? demoCar = null,
        Func<string?, string?, Task<ObsReply>>? obs = null, Action<int, byte[]>? later = null, Func<string, byte[]?>? gate = null)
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

        // Soltar una tecla mantenida siempre se deja: si olvidan el móvil con el claxon pulsado, que no se quede pegado.
        bool release = type == "a" && phase == "up";
        if (gate is not null && !release && (type is "a" or "m" or "obs" or "tema" or "demo") && gate(type!) is { } refused) return refused;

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
