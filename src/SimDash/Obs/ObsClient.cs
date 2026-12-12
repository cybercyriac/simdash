using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static SimDash.Obs.ObsProtocol;

namespace SimDash.Obs;

/// <summary>Por dónde se habla con OBS: un WebSocket de verdad o, en los tests, un OBS de mentira.</summary>
public interface IObsTransport : IAsyncDisposable
{
    Task ConnectAsync(Uri uri, CancellationToken ct);
    Task SendAsync(string json, CancellationToken ct);
    /// <summary>El siguiente mensaje, o null si OBS ha cerrado la conexión.</summary>
    Task<string?> ReceiveAsync(CancellationToken ct);
    /// <summary>Código de cierre que ha mandado OBS (4009 = contraseña incorrecta).</summary>
    int? CloseStatus { get; }
}

/// <summary>
/// Cliente de obs-websocket 5 (el que viene dentro de OBS 28 o más nuevo). Se conecta solo, y se vuelve a
/// conectar cuando OBS se abre más tarde o se reinicia. Si OBS no está, no molesta: el resto de simdash sigue igual.
/// </summary>
public sealed class ObsClient : IObsSource
{
    private readonly ObsConfig _cfg;
    private readonly Func<IObsTransport> _factory;
    private readonly TimeSpan _retry;
    private readonly TimeSpan _timeout;
    private readonly Lock _gate = new();
    private ObsState _state = new();
    private Session? _session;
    private CancellationTokenSource? _cts;
    private bool _micWarned;

    public ObsClient(ObsConfig cfg, Func<IObsTransport>? transport = null, TimeSpan? retry = null, TimeSpan? timeout = null)
    {
        _cfg = cfg;
        _factory = transport ?? (() => new WebSocketTransport());
        _retry = retry ?? TimeSpan.FromSeconds(3);
        _timeout = timeout ?? TimeSpan.FromSeconds(5);
    }

    public event Action? Changed;
    public event Action<ObsNotice>? Notice;

    public ObsState State { get { lock (_gate) return _state; } }

    /// <summary>La tarea que se conecta y reconecta (para los tests).</summary>
    public Task? Loop { get; private set; }

    public Task StartAsync(CancellationToken ct)
    {
        if (!_cfg.Enabled)
        {
            Update(_ => ObsState.Offline(ObsLink.Disabled, "disabled", "OBS está desactivado en simdash.json (\"obs\" → \"activo\")."));
            return Task.CompletedTask;
        }
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = _cts.Token;
        Loop = Task.Run(() => RunAsync(token), CancellationToken.None);
        return Task.CompletedTask;
    }

    private void Update(Func<ObsState, ObsState> change)
    {
        bool changed;
        lock (_gate)
        {
            var next = change(_state);
            changed = next != _state;
            _state = next;
        }
        if (changed) Changed?.Invoke();
    }

    private void Offline(ObsLink link, string code, string detail, string arg = "") => Update(_ => ObsState.Offline(link, code, detail, arg));

    private string HostPort => $"{_cfg.Host}:{_cfg.Port}";

    private string NotRunningText => $"no lo encuentro en {_cfg.Host}:{_cfg.Port}. ¿Está abierto y con el servidor WebSocket activado (Herramientas → Ajustes del servidor WebSocket)? Me conecto solo en cuanto esté.";

    // ------------------------------------------------------------------ conexión
    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var uri = new UriBuilder("ws", _cfg.Host.Trim(), _cfg.Port).Uri;
                await SessionAsync(uri, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (UriFormatException) { Offline(ObsLink.NotRunning, "badHost", $"\"host\" de OBS no vale en simdash.json: «{_cfg.Host}».", _cfg.Host); }
            catch (Exception e) { Offline(ObsLink.NotRunning, "error", $"error hablando con OBS: {e.Message}. Reintentando…", e.Message); }

            // Con la contraseña mal no sirve insistir cada 3 s (se corrige en simdash.json o en OBS).
            var wait = State.Link == ObsLink.AuthFailed ? _retry * 5 : _retry;
            try { await Task.Delay(wait, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task SessionAsync(Uri uri, CancellationToken ct)
    {
        await using var transport = _factory();
        try
        {
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectCts.CancelAfter(_timeout);
            await transport.ConnectAsync(uri, connectCts.Token);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is WebSocketException or OperationCanceledException or HttpRequestException or SocketException or IOException)
        {
            Offline(ObsLink.NotRunning, "notFound", NotRunningText, HostPort);
            return;
        }

        // 1. Hello: dice si hace falta contraseña.
        var hello = await ReceiveAsync(transport, ct);
        if (hello is not { Op: OpHello } h)
        {
            Offline(ObsLink.NotRunning, "notObs", $"en {_cfg.Host}:{_cfg.Port} contesta algo que no es obs-websocket 5 (hace falta OBS 28 o más nuevo).", HostPort);
            return;
        }
        string? auth = null;
        if (h.D.ValueKind == JsonValueKind.Object && h.D.TryGetProperty("authentication", out var a) && a.ValueKind == JsonValueKind.Object)
        {
            if (string.IsNullOrEmpty(_cfg.Password))
            {
                Offline(ObsLink.AuthFailed, "needPassword", "OBS pide contraseña: ponla en simdash.json → \"obs\" → \"password\" (la de Herramientas → Ajustes del servidor WebSocket → Mostrar información de conexión).");
                return;
            }
            auth = AuthString(_cfg.Password, Str(a, "salt") ?? "", Str(a, "challenge") ?? "");
        }

        // 2. Identify → Identified (o OBS cierra con 4009 si la contraseña no vale).
        await transport.SendAsync(Identify(auth), ct);
        var identified = await ReceiveAsync(transport, ct);
        if (identified is not { Op: OpIdentified })
        {
            if (transport.CloseStatus == CloseAuthenticationFailed)
                Offline(ObsLink.AuthFailed, "wrongPassword", "contraseña incorrecta. Pon en simdash.json → \"obs\" → \"password\" la de OBS (Herramientas → Ajustes del servidor WebSocket).");
            else
                Offline(ObsLink.NotRunning, "dropped", $"OBS ha cerrado la conexión{(transport.CloseStatus is { } c ? $" (código {c})" : "")}. Reintentando…");
            return;
        }

        // 3. Conectado: leer mensajes en segundo plano y pedir el estado inicial.
        var session = new Session(transport);
        lock (_gate) _session = session;
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var reader = ReadLoopAsync(session, sessionCts.Token);
        try
        {
            await SyncAsync(session);
            await reader;
        }
        finally
        {
            lock (_gate) _session = null;
            session.FailAll();
            sessionCts.Cancel();
            try { await reader; } catch { /* ya cerrado */ }
        }
        if (!ct.IsCancellationRequested)
            if (session.Exiting) Offline(ObsLink.NotRunning, "exited", "OBS se ha cerrado. Me conecto solo cuando lo vuelvas a abrir.");
            else Offline(ObsLink.NotRunning, "dropped", "se ha perdido la conexión con OBS. Reintentando…");
    }

    private async Task<(int Op, JsonElement D)?> ReceiveAsync(IObsTransport t, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_timeout);
        try
        {
            string? msg = await t.ReceiveAsync(cts.Token);
            return msg is null ? null : Parse(msg);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (WebSocketException) { return null; }
    }

    private async Task ReadLoopAsync(Session session, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                string? msg = await session.Transport.ReceiveAsync(ct);
                if (msg is null) break;
                if (Parse(msg) is not { } m || m.D.ValueKind != JsonValueKind.Object) continue;
                if (m.Op == OpRequestResponse)
                {
                    if (Str(m.D, "requestId") is { } id && session.Pending.TryRemove(id, out var tcs)) tcs.TrySetResult(ObsResponse.From(m.D));
                }
                else if (m.Op == OpEvent)
                {
                    var data = m.D.TryGetProperty("eventData", out var ed) ? ed : default;
                    try { OnEvent(session, Str(m.D, "eventType") ?? "", data); }
                    catch (Exception e) { Log.Warn($"OBS: evento raro ({e.Message})."); }
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException) { }
    }

    // ------------------------------------------------------------------ peticiones
    private sealed class Session(IObsTransport transport)
    {
        public readonly IObsTransport Transport = transport;
        public readonly ConcurrentDictionary<string, TaskCompletionSource<ObsResponse>> Pending = new();
        public readonly SemaphoreSlim SendLock = new(1, 1);
        public int NextId;
        public volatile bool Exiting;

        public void FailAll()
        {
            foreach (var (id, tcs) in Pending) if (Pending.TryRemove(id, out _)) tcs.TrySetResult(ObsResponse.Lost);
        }
    }

    private async Task<ObsResponse> RequestAsync(Session s, string type, JsonObject? data = null)
    {
        string id = Interlocked.Increment(ref s.NextId).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var tcs = new TaskCompletionSource<ObsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Pending[id] = tcs;
        using var cts = new CancellationTokenSource(_timeout);
        try
        {
            await s.SendLock.WaitAsync(cts.Token);
            try { await s.Transport.SendAsync(Request(type, id, data), cts.Token); }
            finally { s.SendLock.Release(); }
            return await tcs.Task.WaitAsync(cts.Token);
        }
        catch (OperationCanceledException) { return new ObsResponse(false, 0, "OBS no contesta", default); }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException or InvalidOperationException or IOException) { return ObsResponse.Lost; }
        finally { s.Pending.TryRemove(id, out _); }
    }

    /// <summary>Estado inicial al conectar: versión, escenas, grabación, replay buffer y micro.</summary>
    private async Task SyncAsync(Session s)
    {
        var version = await RequestAsync(s, "GetVersion");
        if (ReferenceEquals(version, ObsResponse.Lost)) return; // se ha caído ya
        var scenes = await RequestAsync(s, "GetSceneList");
        var record = await RequestAsync(s, "GetRecordStatus");
        var replay = await RequestAsync(s, "GetReplayBufferStatus");
        int seconds = await ReplaySecondsAsync(s);
        var (mic, muted) = await FindMicAsync(s);
        var now = DateTimeOffset.UtcNow;
        Update(_ => new ObsState
        {
            Link = ObsLink.Connected,
            ObsVersion = Str(version.Data, "obsVersion") ?? "",
            Scenes = scenes.Data.ValueKind == JsonValueKind.Object && scenes.Data.TryGetProperty("scenes", out var list) ? SceneNames(list) : [],
            Scene = Str(scenes.Data, "currentProgramSceneName") ?? "",
            Recording = Bool(record.Data, "outputActive") ?? false,
            RecordPaused = Bool(record.Data, "outputPaused") ?? false,
            RecordMs = Long(record.Data, "outputDuration") ?? 0,
            RecordAt = now,
            ReplayAvailable = replay.Ok,
            ReplayActive = replay.Ok && (Bool(replay.Data, "outputActive") ?? false),
            ReplaySeconds = seconds,
            Mic = mic,
            MicMuted = muted,
        });
    }

    private async Task<int> ReplaySecondsAsync(Session s)
    {
        async Task<string?> Param(string category, string name)
        {
            var r = await RequestAsync(s, "GetProfileParameter", new JsonObject { ["parameterCategory"] = category, ["parameterName"] = name });
            return r.Ok ? Str(r.Data, "parameterValue") ?? Str(r.Data, "defaultParameterValue") : null;
        }
        string? mode = await Param("Output", "Mode");
        return ReplaySeconds(mode, await Param("SimpleOutput", "RecRBTime"), await Param("AdvOut", "RecRBTime"));
    }

    private async Task<(string? Mic, bool Muted)> FindMicAsync(Session s)
    {
        var special = await RequestAsync(s, "GetSpecialInputs");
        var list = await RequestAsync(s, "GetInputList");
        var inputs = new List<(string, string)>();
        if (list.Data.ValueKind == JsonValueKind.Object && list.Data.TryGetProperty("inputs", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var i in arr.EnumerateArray())
                if (Str(i, "inputName") is { } name) inputs.Add((name, Str(i, "inputKind") ?? Str(i, "unversionedInputKind") ?? ""));
        string? mic = PickMic(_cfg.Mic, new[] { "mic1", "mic2", "mic3", "mic4" }.Select(k => Str(special.Data, k)), inputs);
        if (!string.IsNullOrWhiteSpace(_cfg.Mic) && mic != _cfg.Mic.Trim() && !_micWarned && list.Ok)
        {
            _micWarned = true;
            Log.Warn($"OBS: no hay ninguna entrada «{_cfg.Mic}» (simdash.json → \"obs\" → \"micro\"). Uso {(mic is null ? "ninguna" : $"«{mic}»")}.");
        }
        if (mic is null) return (null, false);
        var mute = await RequestAsync(s, "GetInputMute", new JsonObject { ["inputName"] = mic });
        return (mic, Bool(mute.Data, "inputMuted") ?? false);
    }

    private async Task RedetectMicAsync(Session s)
    {
        var (mic, muted) = await FindMicAsync(s);
        Update(st => st.Link == ObsLink.Connected ? st with { Mic = mic, MicMuted = muted } : st);
    }

    private async Task RefreshReplayAsync(Session s)
    {
        var replay = await RequestAsync(s, "GetReplayBufferStatus");
        int seconds = await ReplaySecondsAsync(s);
        if (replay.Code == 0 && !replay.Ok) return; // sin respuesta: no tocar nada
        Update(st => st.Link == ObsLink.Connected
            ? st with { ReplayAvailable = replay.Ok, ReplayActive = replay.Ok && (Bool(replay.Data, "outputActive") ?? false), ReplaySeconds = seconds }
            : st);
    }

    // ------------------------------------------------------------------ eventos
    private void OnEvent(Session s, string type, JsonElement data)
    {
        var now = DateTimeOffset.UtcNow;
        switch (type)
        {
            case "ExitStarted":
                s.Exiting = true;
                break;
            case "CurrentProgramSceneChanged":
                if (Str(data, "sceneName") is { } scene) Update(st => st with { Scene = scene });
                break;
            case "SceneListChanged":
                if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("scenes", out var scenes))
                {
                    var names = SceneNames(scenes);
                    Update(st => st.Scenes.SequenceEqual(names) ? st : st with { Scenes = names });
                }
                break;
            case "SceneNameChanged":
                if (Str(data, "oldSceneName") is { } oldName && Str(data, "sceneName") is { } newName)
                    Update(st => st with { Scenes = st.Scenes.Select(n => n == oldName ? newName : n).ToList(), Scene = st.Scene == oldName ? newName : st.Scene });
                break;
            case "RecordStateChanged":
                switch (Str(data, "outputState"))
                {
                    case "OBS_WEBSOCKET_OUTPUT_STARTED":
                        Update(st => st with { Recording = true, RecordPaused = false, RecordMs = 0, RecordAt = now });
                        break;
                    case "OBS_WEBSOCKET_OUTPUT_STOPPED":
                        Update(st => st with { Recording = false, RecordPaused = false, RecordMs = 0, RecordAt = now });
                        string file = FileName(Str(data, "outputPath"));
                        Notice?.Invoke(new ObsNotice("recSaved", file));
                        break;
                    case "OBS_WEBSOCKET_OUTPUT_PAUSED":
                        Update(st => st with { RecordPaused = true, RecordMs = st.RecordElapsedMs(now), RecordAt = now });
                        break;
                    case "OBS_WEBSOCKET_OUTPUT_RESUMED":
                        Update(st => st with { RecordPaused = false, RecordAt = now });
                        break;
                }
                break;
            case "ReplayBufferStateChanged":
                switch (Str(data, "outputState"))
                {
                    case "OBS_WEBSOCKET_OUTPUT_STARTED":
                        Update(st => st with { ReplayActive = true, ReplayAvailable = true });
                        _ = RefreshReplayAsync(s); // por si han cambiado los segundos en los ajustes
                        break;
                    case "OBS_WEBSOCKET_OUTPUT_STOPPED":
                        Update(st => st with { ReplayActive = false });
                        break;
                }
                break;
            case "ReplayBufferSaved":
                string clip = FileName(Str(data, "savedReplayPath"));
                Notice?.Invoke(new ObsNotice("clipSaved", clip));
                break;
            case "InputMuteStateChanged":
                if (Str(data, "inputName") is { } input && Bool(data, "inputMuted") is { } muted)
                    Update(st => st.Mic == input ? st with { MicMuted = muted } : st);
                break;
            case "InputCreated" or "InputRemoved" or "InputNameChanged":
                _ = RedetectMicAsync(s); // no esperar aquí: la respuesta llega por este mismo bucle
                break;
            case "CurrentProfileChanged":
                _ = RefreshReplayAsync(s);
                break;
        }
    }

    // ------------------------------------------------------------------ botones del móvil
    public const string ReplayNotEnabled = "El replay buffer no está activado en OBS: Ajustes → Salida → Búfer de repetición (mira el README).";

    public async Task<ObsReply> CommandAsync(string? command, string? arg)
    {
        Session? s;
        ObsState st;
        lock (_gate) { s = _session; st = _state; }
        if (s is null || st.Link != ObsLink.Connected) return new ObsReply(false, NotConnected(st), Code: "notConnected");

        switch (command)
        {
            case "clip":
            {
                if (!st.ReplayActive)
                {
                    // Puede que lo hayan activado en los ajustes de OBS hace un momento (eso no avisa).
                    await RefreshReplayAsync(s);
                    st = State;
                    if (!st.ReplayActive) return ReplayOff(st);
                }
                var r = await RequestAsync(s, "SaveReplayBuffer");
                if (r.Ok) return ObsReply.Done;
                return r.Code == StatusOutputNotRunning ? ReplayOff(st with { ReplayAvailable = true }) : Fail(r, "No se pudo guardar el clip de OBS", "clipFailed");
            }
            case "grabar":
            {
                var r = await RequestAsync(s, "ToggleRecord");
                return r.Ok ? ObsReply.Done : Fail(r, st.Recording ? "No se pudo parar la grabación" : "No se pudo empezar a grabar", st.Recording ? "stopFailed" : "recFailed");
            }
            case "replay" or "replay_on":
            {
                var r = await RequestAsync(s, command == "replay" ? "ToggleReplayBuffer" : "StartReplayBuffer");
                if (r.Ok || r.Code == StatusOutputRunning)
                    return command == "replay_on" ? ReplayOn : ObsReply.Done;
                return r.Code == StatusInvalidResourceState ? NotEnabled : Fail(r, "No se pudo cambiar el replay buffer", "replayFailed");
            }
            case "escena":
            {
                if (string.IsNullOrEmpty(arg)) return new ObsReply(false, "Falta el nombre de la escena", Code: "noScene", Arg: "");
                var r = await RequestAsync(s, "SetCurrentProgramScene", new JsonObject { ["sceneName"] = arg });
                if (r.Ok) { Update(x => x with { Scene = arg }); return ObsReply.Done; }
                return r.Code == StatusResourceNotFound ? NoScene(arg) : Fail(r, "No se pudo cambiar de escena", "sceneFailed");
            }
            case "micro":
            {
                if (st.Mic is null) return new ObsReply(false, "No encuentro el micro en OBS (Ajustes → Audio → Mic/Aux, o pon su nombre en simdash.json → \"obs\" → \"micro\")", Code: "noMic");
                var r = await RequestAsync(s, "ToggleInputMute", new JsonObject { ["inputName"] = st.Mic });
                if (!r.Ok) return Fail(r, "No se pudo silenciar el micro", "micFailed");
                if (Bool(r.Data, "inputMuted") is { } muted) Update(x => x.Mic == st.Mic ? x with { MicMuted = muted } : x);
                return ObsReply.Done;
            }
            default:
                return Unknown(command);
        }
    }

    private static ObsReply ReplayOff(ObsState st) => st.ReplayAvailable ? ReplayIsOff : NotEnabled;

    public static readonly ObsReply ReplayIsOff = new(false, "El replay buffer de OBS está apagado: no hay clip que guardar", "replay_on", "replayOff");
    public static readonly ObsReply NotEnabled = new(false, ReplayNotEnabled, Code: "replayNotEnabled");
    public static readonly ObsReply ReplayOn = new(true, "Replay buffer encendido: ya puedes guardar clips", Code: "replayOn");
    public static ObsReply NoScene(string? name) => new(false, $"En OBS no hay ninguna escena «{name}»", Code: "noScene", Arg: name ?? "");
    public static ObsReply Unknown(string? command) => new(false, $"Botón de OBS desconocido: {command}", Code: "unknown", Arg: command ?? "");

    /// <summary>Fallo de OBS: el motivo que da OBS (en inglés) va en Arg.</summary>
    private static ObsReply Fail(ObsResponse r, string what, string code) =>
        new(false, string.IsNullOrEmpty(r.Comment) ? what : $"{what}: {r.Comment}", Code: code, Arg: r.Comment ?? "");

    public static string NotConnected(ObsState st) => st.Link switch
    {
        ObsLink.Disabled => st.Detail,
        ObsLink.AuthFailed => $"OBS: {st.Detail}",
        ObsLink.Connecting => "Conectando con OBS…",
        _ => $"OBS no está conectado: {st.Detail}",
    };

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
    }
}

/// <summary>Respuesta de OBS a una petición.</summary>
public sealed record ObsResponse(bool Ok, int Code, string? Comment, JsonElement Data)
{
    public static readonly ObsResponse Lost = new(false, 0, "se ha perdido la conexión con OBS", default);

    public static ObsResponse From(JsonElement d)
    {
        bool ok = false;
        int code = 0;
        string? comment = null;
        if (d.TryGetProperty("requestStatus", out var st) && st.ValueKind == JsonValueKind.Object)
        {
            ok = Bool(st, "result") ?? false;
            code = (int)(Long(st, "code") ?? 0);
            comment = Str(st, "comment");
        }
        var data = d.TryGetProperty("responseData", out var rd) ? rd.Clone() : default;
        return new ObsResponse(ok, code, comment, data);
    }
}

/// <summary>El WebSocket de verdad contra OBS.</summary>
public sealed class WebSocketTransport : IObsTransport
{
    private readonly ClientWebSocket _ws = new();

    public int? CloseStatus { get; private set; }

    public async Task ConnectAsync(Uri uri, CancellationToken ct)
    {
        _ws.Options.AddSubProtocol("obswebsocket.json");
        await _ws.ConnectAsync(uri, ct);
    }

    public Task SendAsync(string json, CancellationToken ct) =>
        _ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct);

    public async Task<string?> ReceiveAsync(CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();
        try
        {
            while (true)
            {
                var r = await _ws.ReceiveAsync(buffer, ct);
                if (r.MessageType == WebSocketMessageType.Close)
                {
                    CloseStatus = (int?)_ws.CloseStatus;
                    try { await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); } catch { /* ya cerrado */ }
                    return null;
                }
                ms.Write(buffer, 0, r.Count);
                if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            }
        }
        catch (WebSocketException)
        {
            CloseStatus ??= (int?)_ws.CloseStatus;
            return null; // OBS cerrado de golpe
        }
    }

    public ValueTask DisposeAsync()
    {
        _ws.Dispose();
        return ValueTask.CompletedTask;
    }
}
