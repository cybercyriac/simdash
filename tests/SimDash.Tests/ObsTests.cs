using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using SimDash.Input;
using SimDash.Obs;
using SimDash.Web;

namespace SimDash.Tests;

public class ObsProtocolTests
{
    [Fact]
    public void Auth_string_is_sha256_of_password_salt_then_challenge()
    {
        // base64(sha256(base64(sha256(contraseña + salt)) + challenge)), como en la documentación de obs-websocket 5.
        // Valores esperados calculados aparte con Python (hashlib).
        Assert.Equal("XJV6TJy9riwRiTZZ5gvIJ6WkpwlklPmu8wjWSLbhxaE=", ObsProtocol.AuthString("simdash", "c2FsdA==", "Y2hhbGxlbmdl"));
        // Con acentos: la contraseña va en UTF-8.
        Assert.Equal("4EbU/EfFlLGL09/73sn0hmGGhawbbv00r54N/8k/uAQ=", ObsProtocol.AuthString("contraseña", "c2FsdA==", "Y2hhbGxlbmdl"));
        Assert.NotEqual(ObsProtocol.AuthString("simdash", "c2FsdA==", "Y2hhbGxlbmdl"), ObsProtocol.AuthString("simdash", "c2FsdA==", "b3Rybw=="));
    }

    [Fact]
    public void Identify_and_request_messages_follow_the_protocol()
    {
        var id = JsonNode.Parse(ObsProtocol.Identify("abc"))!;
        Assert.Equal(1, (int)id["op"]!);
        Assert.Equal(1, (int)id["d"]!["rpcVersion"]!);
        Assert.Equal("abc", (string)id["d"]!["authentication"]!);
        Assert.Equal(1 | 2 | 4 | 8 | 64, (int)id["d"]!["eventSubscriptions"]!);
        Assert.Null(JsonNode.Parse(ObsProtocol.Identify(null))!["d"]!["authentication"]);

        var req = JsonNode.Parse(ObsProtocol.Request("SetCurrentProgramScene", "7", new JsonObject { ["sceneName"] = "Escena 2" }))!;
        Assert.Equal(6, (int)req["op"]!);
        Assert.Equal("SetCurrentProgramScene", (string)req["d"]!["requestType"]!);
        Assert.Equal("7", (string)req["d"]!["requestId"]!);
        Assert.Equal("Escena 2", (string)req["d"]!["requestData"]!["sceneName"]!);

        Assert.Null(ObsProtocol.Parse("no es json"));
        Assert.Null(ObsProtocol.Parse("""{"d":{}}"""));
        Assert.Equal(5, ObsProtocol.Parse("""{"op":5,"d":{"eventType":"ExitStarted"}}""")!.Value.Op);
    }

    [Fact]
    public void Scenes_come_in_the_order_obs_shows_them()
    {
        // OBS manda la lista al revés (sceneIndex 0 = la de abajo).
        var scenes = JsonDocument.Parse("""[{"sceneName":"Abajo","sceneIndex":0},{"sceneName":"Medio","sceneIndex":1},{"sceneName":"Arriba","sceneIndex":2}]""").RootElement;
        Assert.Equal(["Arriba", "Medio", "Abajo"], ObsProtocol.SceneNames(scenes));
    }

    [Fact]
    public void Mic_is_the_configured_one_then_mic_aux_then_the_first_audio_capture()
    {
        List<(string, string)> inputs = [("Escritorio", "wasapi_output_capture"), ("Micro USB", "wasapi_input_capture"), ("Mic/Aux", "wasapi_input_capture"), ("Juego", "game_capture")];
        Assert.Equal("Micro USB", ObsProtocol.PickMic("micro usb", ["Mic/Aux"], inputs));
        Assert.Equal("Mic/Aux", ObsProtocol.PickMic("", ["Mic/Aux", null], inputs));
        Assert.Equal("Mic/Aux", ObsProtocol.PickMic("No existe", ["Mic/Aux"], inputs));
        Assert.Equal("Micro USB", ObsProtocol.PickMic(null, [null, null], inputs));
        Assert.Null(ObsProtocol.PickMic(null, [], [("Escritorio", "wasapi_output_capture")]));
    }

    [Theory]
    [InlineData("Simple", "30", "120", 30)]
    [InlineData("Advanced", "30", "120", 120)]
    [InlineData(null, "20", null, 20)]
    [InlineData("Simple", null, "60", 0)]
    [InlineData("Simple", "x", null, 0)]
    public void Replay_length_depends_on_the_output_mode(string? mode, string? simple, string? adv, int expected) =>
        Assert.Equal(expected, ObsProtocol.ReplaySeconds(mode, simple, adv));

    [Fact]
    public void File_names_without_folders()
    {
        Assert.Equal("Replay 2026-12-12 21-03-11.mkv", ObsProtocol.FileName(@"C:\Users\x\Videos\Replay 2026-12-12 21-03-11.mkv"));
        Assert.Equal("a.mp4", ObsProtocol.FileName("/home/x/a.mp4"));
        Assert.Equal("", ObsProtocol.FileName(null));
    }

    [Fact]
    public void Recording_time_keeps_counting_unless_paused()
    {
        var at = DateTimeOffset.UtcNow;
        var s = new ObsState { Link = ObsLink.Connected, Recording = true, RecordMs = 10_000, RecordAt = at };
        Assert.Equal(15_000, s.RecordElapsedMs(at.AddSeconds(5)));
        Assert.Equal(10_000, (s with { RecordPaused = true }).RecordElapsedMs(at.AddSeconds(5)));
        Assert.Equal(0, (s with { Recording = false }).RecordElapsedMs(at.AddSeconds(5)));
    }

    [Fact]
    public void Phone_message_has_everything_the_obs_screen_needs()
    {
        var at = DateTimeOffset.UtcNow;
        var s = new ObsState
        {
            Link = ObsLink.Connected, ObsVersion = "31.0.2", Recording = true, RecordMs = 1000, RecordAt = at,
            ReplayAvailable = true, ReplayActive = true, ReplaySeconds = 30, Scenes = ["Escena", "Escena 2"], Scene = "Escena 2", Mic = "Mic/Aux", MicMuted = true,
        };
        var j = JsonDocument.Parse(ObsService.Serialize(s, at.AddSeconds(2))).RootElement;
        Assert.Equal("obs", j.GetProperty("t").GetString());
        Assert.Equal("ok", j.GetProperty("estado").GetString());
        Assert.Equal(1, j.GetProperty("rec").GetInt32());
        Assert.Equal(3000, j.GetProperty("recMs").GetInt64());
        Assert.Equal(1, j.GetProperty("rb").GetInt32());
        Assert.Equal(30, j.GetProperty("rbSeg").GetInt32());
        Assert.Equal("Escena 2", j.GetProperty("escena").GetString());
        Assert.Equal(2, j.GetProperty("escenas").GetArrayLength());
        Assert.Equal("Mic/Aux", j.GetProperty("mic").GetString());
        Assert.Equal(1, j.GetProperty("micMute").GetInt32());

        var off = JsonDocument.Parse(ObsService.Serialize(ObsState.Offline(ObsLink.AuthFailed, "wrongPassword", "contraseña incorrecta"), at)).RootElement;
        Assert.Equal("contraseña", off.GetProperty("estado").GetString());
        Assert.Equal("contraseña incorrecta", off.GetProperty("msg").GetString());
        Assert.Equal("wrongPassword", off.GetProperty("code").GetString());
        Assert.False(off.TryGetProperty("rec", out _));
    }

    [Fact]
    public void Console_tells_what_changed_once()
    {
        var off = ObsState.Offline(ObsLink.NotRunning, "notFound", "no lo encuentro");
        var on = new ObsState { Link = ObsLink.Connected, ObsVersion = "31.0.2", Scene = "Escena", ReplayAvailable = true, Mic = "Mic/Aux" };

        Assert.Single(ObsService.Changes(new ObsState(), off));
        Assert.Empty(ObsService.Changes(off, off));
        var connected = ObsService.Changes(off, on).Select(l => l.Text).ToList();
        Assert.Contains("OBS conectado (OBS 31.0.2).", connected);
        Assert.Contains(connected, l => l.Contains("replay buffer apagado") && l.Contains("«Escena»") && l.Contains("«Mic/Aux»"));

        var rec = on with { Recording = true, Scene = "Escena 2", MicMuted = true };
        var lines = ObsService.Changes(on, rec).Select(l => l.Text).ToList();
        Assert.Equal(["● OBS grabando.", "OBS: escena «Escena 2».", "OBS: micro silenciado (Mic/Aux)."], lines);

        var auth = ObsService.Changes(on, ObsState.Offline(ObsLink.AuthFailed, "wrongPassword", "contraseña incorrecta"));
        Assert.True(Assert.Single(auth).Warn);
    }
}

/// <summary>Un OBS de mentira que habla obs-websocket 5 por memoria, para probar conexión, contraseña, reconexión y botones.</summary>
internal sealed class FakeObs
{
    public volatile bool Running = true;
    public string? Password;
    public List<string> Scenes = ["Escena", "Escena 2"];
    public string Current = "Escena";
    public bool Recording;
    public bool ReplayEnabledInSettings = true;
    public bool ReplayActive;
    /// <summary>Segundos del replay buffer en los ajustes de OBS (modo Simple).</summary>
    public string ReplaySeconds = "45";
    public bool MicMuted;
    public int Connections;
    public readonly List<string> Requests = [];
    private readonly List<Transport> _open = [];
    private readonly Lock _gate = new();

    public IObsTransport NewTransport() => new Transport(this);

    /// <summary>Cerrar OBS de golpe.</summary>
    public void Kill()
    {
        Running = false;
        List<Transport> open;
        lock (_gate) { open = [.. _open]; _open.Clear(); }
        foreach (var t in open) t.Close(null);
    }

    public void Emit(string type, JsonObject data)
    {
        List<Transport> open;
        lock (_gate) open = [.. _open];
        foreach (var t in open) t.Push(new JsonObject { ["op"] = 5, ["d"] = new JsonObject { ["eventType"] = type, ["eventIntent"] = 0, ["eventData"] = data } });
    }

    private JsonObject Handle(string type, JsonObject? data, out int code)
    {
        code = 100;
        lock (_gate) Requests.Add(type);
        switch (type)
        {
            case "GetVersion": return new JsonObject { ["obsVersion"] = "31.0.2", ["obsWebSocketVersion"] = "5.5.4" };
            case "GetSceneList":
                var arr = new JsonArray();
                for (int i = Scenes.Count - 1; i >= 0; i--) arr.Add(new JsonObject { ["sceneName"] = Scenes[i], ["sceneIndex"] = Scenes.Count - 1 - i });
                return new JsonObject { ["currentProgramSceneName"] = Current, ["scenes"] = arr };
            case "GetRecordStatus": return new JsonObject { ["outputActive"] = Recording, ["outputPaused"] = false, ["outputDuration"] = Recording ? 65_000 : 0 };
            case "GetReplayBufferStatus":
                if (!ReplayEnabledInSettings) { code = 604; return []; }
                return new JsonObject { ["outputActive"] = ReplayActive };
            case "GetProfileParameter":
                string? name = (string?)data!["parameterName"], cat = (string?)data["parameterCategory"];
                return new JsonObject { ["parameterValue"] = (cat, name) switch { ("Output", "Mode") => "Simple", ("SimpleOutput", "RecRBTime") => ReplaySeconds, _ => null } };
            case "GetSpecialInputs": return new JsonObject { ["desktop1"] = "Audio del escritorio", ["mic1"] = "Mic/Aux", ["mic2"] = null };
            case "GetInputList":
                return new JsonObject { ["inputs"] = new JsonArray(
                    new JsonObject { ["inputName"] = "Audio del escritorio", ["inputKind"] = "wasapi_output_capture" },
                    new JsonObject { ["inputName"] = "Mic/Aux", ["inputKind"] = "wasapi_input_capture" }) };
            case "GetInputMute": return new JsonObject { ["inputMuted"] = MicMuted };
            case "ToggleInputMute":
                MicMuted = !MicMuted;
                Emit("InputMuteStateChanged", new JsonObject { ["inputName"] = "Mic/Aux", ["inputMuted"] = MicMuted });
                return new JsonObject { ["inputMuted"] = MicMuted };
            case "SetCurrentProgramScene":
                string scene = (string)data!["sceneName"]!;
                if (!Scenes.Contains(scene)) { code = 600; return []; }
                Current = scene;
                Emit("CurrentProgramSceneChanged", new JsonObject { ["sceneName"] = scene });
                return [];
            case "ToggleRecord":
                Recording = !Recording;
                Emit("RecordStateChanged", new JsonObject { ["outputActive"] = Recording, ["outputState"] = Recording ? "OBS_WEBSOCKET_OUTPUT_STARTED" : "OBS_WEBSOCKET_OUTPUT_STOPPED", ["outputPath"] = Recording ? null : @"C:\Vídeos\2026-12-12 21-00-00.mkv" });
                return new JsonObject { ["outputActive"] = Recording };
            case "StartReplayBuffer" or "ToggleReplayBuffer":
                if (!ReplayEnabledInSettings) { code = 604; return []; }
                if (type == "StartReplayBuffer" && ReplayActive) { code = 500; return []; }
                ReplayActive = !ReplayActive;
                Emit("ReplayBufferStateChanged", new JsonObject { ["outputActive"] = ReplayActive, ["outputState"] = ReplayActive ? "OBS_WEBSOCKET_OUTPUT_STARTED" : "OBS_WEBSOCKET_OUTPUT_STOPPED" });
                return [];
            case "SaveReplayBuffer":
                if (!ReplayActive) { code = 501; return []; }
                Emit("ReplayBufferSaved", new JsonObject { ["savedReplayPath"] = @"C:\Vídeos\Replay 2026-12-12 21-03-11.mkv" });
                return [];
            default: code = 204; return [];
        }
    }

    private sealed class Transport(FakeObs obs) : IObsTransport
    {
        private readonly Channel<string?> _inbox = Channel.CreateUnbounded<string?>();
        private string? _salt, _challenge;
        public int? CloseStatus { get; private set; }

        public Task ConnectAsync(Uri uri, CancellationToken ct)
        {
            Assert.Equal("ws://127.0.0.1:4455/", uri.ToString());
            if (!obs.Running) throw new WebSocketException("No se puede establecer una conexión (rechazada)");
            Interlocked.Increment(ref obs.Connections);
            lock (obs._gate) obs._open.Add(this);
            var d = new JsonObject { ["obsWebSocketVersion"] = "5.5.4", ["rpcVersion"] = 1 };
            if (obs.Password is not null)
            {
                _salt = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
                _challenge = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
                d["authentication"] = new JsonObject { ["challenge"] = _challenge, ["salt"] = _salt };
            }
            Push(new JsonObject { ["op"] = 0, ["d"] = d });
            return Task.CompletedTask;
        }

        public void Push(JsonObject msg) => _inbox.Writer.TryWrite(msg.ToJsonString());

        public void Close(int? code)
        {
            CloseStatus = code;
            _inbox.Writer.TryWrite(null);
        }

        public Task SendAsync(string json, CancellationToken ct)
        {
            var m = JsonNode.Parse(json)!;
            var d = m["d"]!.AsObject();
            switch ((int)m["op"]!)
            {
                case 1:
                    if (obs.Password is not null && (string?)d["authentication"] != ObsProtocol.AuthString(obs.Password, _salt!, _challenge!)) { Close(ObsProtocol.CloseAuthenticationFailed); break; }
                    Push(new JsonObject { ["op"] = 2, ["d"] = new JsonObject { ["negotiatedRpcVersion"] = 1 } });
                    break;
                case 6:
                    string type = (string)d["requestType"]!;
                    var data = obs.Handle(type, d["requestData"]?.AsObject(), out int code);
                    Push(new JsonObject
                    {
                        ["op"] = 7,
                        ["d"] = new JsonObject
                        {
                            ["requestType"] = type, ["requestId"] = (string)d["requestId"]!,
                            ["requestStatus"] = new JsonObject { ["result"] = code == 100, ["code"] = code },
                            ["responseData"] = data,
                        },
                    });
                    break;
            }
            return Task.CompletedTask;
        }

        public async Task<string?> ReceiveAsync(CancellationToken ct) => await _inbox.Reader.ReadAsync(ct);

        public ValueTask DisposeAsync()
        {
            lock (obs._gate) obs._open.Remove(this);
            return ValueTask.CompletedTask;
        }
    }
}

public class ObsClientTests
{
    private static ObsClient Client(FakeObs obs, string password = "", bool enabled = true) =>
        new(new ObsConfig { Enabled = enabled, Password = password }, obs.NewTransport, retry: TimeSpan.FromMilliseconds(20), timeout: TimeSpan.FromSeconds(2));

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail($"No ha pasado: {what}");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Connects_with_password_and_reads_the_whole_state()
    {
        var obs = new FakeObs { Password = "secreto", Scenes = ["Juego", "Juego + cámara", "Pausa"], Current = "Pausa", Recording = true, ReplayActive = true, MicMuted = true };
        using var client = Client(obs, "secreto");
        await client.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => client.State.Link == ObsLink.Connected, "conectar");

        var s = client.State;
        Assert.Equal("31.0.2", s.ObsVersion);
        Assert.Equal(["Juego", "Juego + cámara", "Pausa"], s.Scenes);
        Assert.Equal("Pausa", s.Scene);
        Assert.True(s.Recording);
        Assert.InRange(s.RecordElapsedMs(DateTimeOffset.UtcNow), 65_000, 70_000);
        Assert.True(s.ReplayAvailable);
        Assert.True(s.ReplayActive);
        Assert.Equal(45, s.ReplaySeconds);
        Assert.Equal("Mic/Aux", s.Mic);
        Assert.True(s.MicMuted);
    }

    [Fact]
    public async Task Wrong_or_missing_password_is_reported_not_retried_in_a_loop()
    {
        var obs = new FakeObs { Password = "secreto" };
        using var wrong = Client(obs, "otra");
        await wrong.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => wrong.State.Link == ObsLink.AuthFailed, "contraseña incorrecta");
        Assert.Contains("contraseña incorrecta", wrong.State.Detail);
        Assert.Equal("wrongPassword", wrong.State.Code);

        var missing = new FakeObs { Password = "secreto" };
        using var none = Client(missing);
        await none.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => none.State.Link == ObsLink.AuthFailed, "falta contraseña");
        Assert.Contains("pide contraseña", none.State.Detail);
        await Task.Delay(150, TestContext.Current.CancellationToken);
        // Con la contraseña mal se espera 5 veces más entre intentos (100 ms aquí): pocos intentos.
        Assert.InRange(missing.Connections, 1, 3);
    }

    [Fact]
    public async Task Waits_for_obs_and_reconnects_when_it_restarts()
    {
        var obs = new FakeObs { Running = false };
        using var client = Client(obs);
        int changes = 0;
        client.Changed += () => Interlocked.Increment(ref changes);
        await client.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => client.State.Link == ObsLink.NotRunning, "OBS cerrado");
        Assert.Contains("127.0.0.1:4455", client.State.Detail);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        int whileClosed = changes;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(whileClosed, changes); // reintentar no avisa de nada nuevo

        var reply = await client.CommandAsync("clip", null);
        Assert.False(reply.Ok);
        Assert.Contains("no está conectado", reply.Message);
        Assert.Equal("notConnected", reply.Code);
        Assert.Equal("notFound", client.State.Code);
        Assert.Equal("127.0.0.1:4455", client.State.Arg);

        obs.Running = true;
        await WaitFor(() => client.State.Link == ObsLink.Connected, "OBS abierto más tarde");

        obs.Emit("ExitStarted", []);
        obs.Kill();
        await WaitFor(() => client.State.Link == ObsLink.NotRunning, "OBS cerrado otra vez");
        Assert.Contains("se ha cerrado", client.State.Detail);
        Assert.Empty(client.State.Scenes);

        obs.Running = true;
        await WaitFor(() => client.State.Link == ObsLink.Connected, "OBS reiniciado");
        Assert.Equal(2, obs.Connections);
    }

    [Fact]
    public async Task Disabled_never_connects()
    {
        var obs = new FakeObs();
        using var client = Client(obs, enabled: false);
        await client.StartAsync(TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(ObsLink.Disabled, client.State.Link);
        Assert.Equal(0, obs.Connections);
        Assert.Contains("desactivado", (await client.CommandAsync("grabar", null)).Message);
    }

    [Fact]
    public async Task Events_from_obs_update_the_state()
    {
        var obs = new FakeObs();
        using var client = Client(obs);
        var notices = new List<string>();
        client.Notice += n => { lock (notices) notices.Add(n.Text); };
        await client.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => client.State.Link == ObsLink.Connected, "conectar");

        obs.Emit("CurrentProgramSceneChanged", new JsonObject { ["sceneName"] = "Escena 2" });
        await WaitFor(() => client.State.Scene == "Escena 2", "cambio de escena");

        obs.Emit("SceneNameChanged", new JsonObject { ["oldSceneName"] = "Escena 2", ["sceneName"] = "Carrera" });
        await WaitFor(() => client.State.Scene == "Carrera" && client.State.Scenes.Contains("Carrera"), "escena renombrada");

        obs.Emit("RecordStateChanged", new JsonObject { ["outputActive"] = true, ["outputState"] = "OBS_WEBSOCKET_OUTPUT_STARTED" });
        await WaitFor(() => client.State.Recording, "grabando");
        obs.Emit("RecordStateChanged", new JsonObject { ["outputActive"] = true, ["outputState"] = "OBS_WEBSOCKET_OUTPUT_PAUSED" });
        await WaitFor(() => client.State.RecordPaused, "pausa");
        obs.Emit("RecordStateChanged", new JsonObject { ["outputActive"] = false, ["outputState"] = "OBS_WEBSOCKET_OUTPUT_STOPPED", ["outputPath"] = @"C:\Vídeos\carrera.mkv" });
        await WaitFor(() => !client.State.Recording, "parada");
        await WaitFor(() => { lock (notices) return notices.Contains("Grabación de OBS guardada: carrera.mkv"); }, "aviso de grabación");

        obs.Emit("InputMuteStateChanged", new JsonObject { ["inputName"] = "Audio del escritorio", ["inputMuted"] = true });
        obs.Emit("InputMuteStateChanged", new JsonObject { ["inputName"] = "Mic/Aux", ["inputMuted"] = true });
        await WaitFor(() => client.State.MicMuted, "micro silenciado");

        // Como en OBS de verdad: el estado ya ha cambiado cuando llega el evento. Al recibirlo, simdash vuelve a pedir
        // el estado (y los segundos); antes el test no cambiaba el de FakeObs y esa respuesta apagaba el replay otra vez.
        // Los segundos nuevos dicen que esa segunda consulta ya ha terminado, así que no depende de cuándo se mire.
        obs.ReplayActive = true;
        obs.ReplaySeconds = "60";
        obs.Emit("ReplayBufferStateChanged", new JsonObject { ["outputActive"] = true, ["outputState"] = "OBS_WEBSOCKET_OUTPUT_STARTED" });
        await WaitFor(() => client.State.ReplaySeconds == 60, "segundos del replay releídos");
        Assert.True(client.State.ReplayActive, "replay encendido");
    }

    [Fact]
    public async Task Clip_with_the_replay_buffer_off_offers_to_turn_it_on()
    {
        var obs = new FakeObs();
        using var client = Client(obs);
        var notices = new List<string>();
        client.Notice += n => { lock (notices) notices.Add(n.Text); };
        await client.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => client.State.Link == ObsLink.Connected, "conectar");

        var off = await client.CommandAsync("clip", null);
        Assert.False(off.Ok);
        Assert.Equal("replay_on", off.Offer);
        Assert.DoesNotContain("SaveReplayBuffer", obs.Requests);

        var on = await client.CommandAsync("replay_on", null);
        Assert.True(on.Ok);
        await WaitFor(() => client.State.ReplayActive, "replay encendido");
        Assert.True((await client.CommandAsync("replay_on", null)).Ok); // ya estaba: no es un error

        Assert.Equal(ObsReply.Done, await client.CommandAsync("clip", null));
        await WaitFor(() => { lock (notices) return notices.Contains("Clip de OBS guardado: Replay 2026-12-12 21-03-11.mkv"); }, "aviso de clip");
    }

    [Fact]
    public async Task Replay_buffer_disabled_in_obs_settings_says_where_to_enable_it()
    {
        var obs = new FakeObs { ReplayEnabledInSettings = false };
        using var client = Client(obs);
        await client.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => client.State.Link == ObsLink.Connected, "conectar");
        Assert.False(client.State.ReplayAvailable);

        var clip = await client.CommandAsync("clip", null);
        Assert.Null(clip.Offer);
        Assert.Contains("Búfer de repetición", clip.Message);
        Assert.Equal("replayNotEnabled", clip.Code);
        Assert.Contains("Búfer de repetición", (await client.CommandAsync("replay", null)).Message);

        // Lo activan en los ajustes de OBS sin cerrar OBS: el siguiente intento lo nota.
        obs.ReplayEnabledInSettings = true;
        Assert.Equal("replay_on", (await client.CommandAsync("clip", null)).Offer);
        Assert.True(client.State.ReplayAvailable);
    }

    [Fact]
    public async Task Record_scene_and_mic_buttons()
    {
        var obs = new FakeObs();
        using var client = Client(obs);
        await client.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => client.State.Link == ObsLink.Connected, "conectar");

        Assert.True((await client.CommandAsync("grabar", null)).Ok);
        await WaitFor(() => client.State.Recording, "grabar");
        Assert.True((await client.CommandAsync("grabar", null)).Ok);
        await WaitFor(() => !client.State.Recording, "parar");

        Assert.True((await client.CommandAsync("escena", "Escena 2")).Ok);
        Assert.Equal("Escena 2", client.State.Scene);
        var missing = await client.CommandAsync("escena", "No existe");
        Assert.False(missing.Ok);
        Assert.Contains("No existe", missing.Message);
        Assert.Equal(("noScene", "No existe"), (missing.Code, missing.Arg));

        Assert.True((await client.CommandAsync("micro", null)).Ok);
        Assert.True(client.State.MicMuted);
        Assert.True(obs.MicMuted);
        Assert.True((await client.CommandAsync("micro", null)).Ok);
        Assert.False(client.State.MicMuted);

        Assert.False((await client.CommandAsync("bailar", null)).Ok);
    }
}

public class ObsHubTests
{
    [Fact]
    public void Every_obs_code_sent_to_the_phone_has_a_text_in_every_language()
    {
        string[] codes =
        [
            "disabled", "badHost", "error", "notFound", "notObs", "needPassword", "wrongPassword", "dropped", "exited", // estado
            "notConnected", "unavailable", "replayOff", "replayNotEnabled", "replayOn", "noScene", "noMic", "unknown", // respuestas
            "clipFailed", "recFailed", "stopFailed", "replayFailed", "sceneFailed", "micFailed",
        ];
        foreach (var lang in new[] { "en", "es", "de", "fr" })
        {
            var d = I18nTests.Dict(lang);
            foreach (var c in codes) Assert.True(d.ContainsKey($"obs.{c}"), $"falta obs.{c} en {lang}.json");
            foreach (var n in new[] { "clipSaved", "recSaved" }) Assert.Contains($"notice.obs.{n}", d.Keys);
            foreach (var a in new[] { "obs_clip", "obs_rec" }) Assert.Contains($"action.{a}", d.Keys);
        }
        // Y los códigos que salen del cliente son esos.
        Assert.Equal("replayOff", ObsClient.ReplayIsOff.Code);
        Assert.Equal("replayNotEnabled", ObsClient.NotEnabled.Code);
        Assert.Equal("replayOn", ObsClient.ReplayOn.Code);
    }

    [Fact]
    public void Obs_notices_carry_their_code_and_file()
    {
        var j = JsonDocument.Parse(ClientHub.Notice(new ObsNotice("clipSaved", "a.mkv").Text, "obs.clipSaved", file: "a.mkv")).RootElement;
        Assert.Equal("obs.clipSaved", j.GetProperty("code").GetString());
        Assert.Equal("a.mkv", j.GetProperty("args").GetProperty("file").GetString());
        Assert.Equal("Clip de OBS guardado: a.mkv", j.GetProperty("msg").GetString());
    }

    [Fact]
    public async Task Phone_obs_buttons_get_their_answer_later()
    {
        var (actions, _) = ActionDef.FromConfig([]);
        await using var svc = new ActionService(actions, new ConsoleKeySender(), null, 20, 1000);
        var got = new List<(string?, string?)>();
        var replies = Channel.CreateUnbounded<(int, byte[])>();
        Task<ObsReply> Obs(string? cmd, string? arg)
        {
            got.Add((cmd, arg));
            return Task.FromResult(cmd == "clip" ? new ObsReply(false, "apagado", "replay_on") : ObsReply.Done);
        }

        Assert.Null(ClientHub.HandleMessage("""{"t":"obs","cmd":"escena","id":"Escena 2"}"""u8, 3, svc, obs: Obs, later: (c, m) => replies.Writer.TryWrite((c, m))));
        Assert.Null(ClientHub.HandleMessage("""{"t":"obs","cmd":"clip"}"""u8, 3, svc, obs: Obs, later: (c, m) => replies.Writer.TryWrite((c, m))));
        Assert.Equal([("escena", "Escena 2"), ("clip", null)], got);

        var all = new List<JsonElement>();
        for (int i = 0; i < 2; i++)
        {
            var (client, msg) = await replies.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(3, client);
            all.Add(JsonDocument.Parse(msg).RootElement);
        }
        var clip = all.Single(j => j.GetProperty("cmd").GetString() == "clip");
        Assert.Equal("obsres", clip.GetProperty("t").GetString());
        Assert.Equal(0, clip.GetProperty("ok").GetInt32());
        Assert.Equal("replay_on", clip.GetProperty("ofrecer").GetString());

        // Sin OBS: contesta al momento.
        var none = JsonDocument.Parse(ClientHub.HandleMessage("""{"t":"obs","cmd":"clip"}"""u8, 1, svc)!).RootElement;
        Assert.Equal(0, none.GetProperty("ok").GetInt32());
    }

    [Fact]
    public async Task Demo_obs_obeys_the_buttons()
    {
        using var demo = new DemoObsSource();
        var notices = new List<string>();
        demo.Notice += n => notices.Add(n.Text);
        Assert.Equal(ObsLink.Connected, demo.State.Link);
        Assert.True(demo.State.Recording);

        await demo.CommandAsync("grabar", null);
        Assert.False(demo.State.Recording);
        Assert.Contains(notices, n => n.StartsWith("Grabación de OBS guardada"));

        Assert.True((await demo.CommandAsync("clip", null)).Ok);
        Assert.Contains(notices, n => n.StartsWith("Clip de OBS guardado"));
        await demo.CommandAsync("replay", null);
        Assert.Equal("replay_on", (await demo.CommandAsync("clip", null)).Offer);
        await demo.CommandAsync("replay_on", null);
        Assert.True(demo.State.ReplayActive);

        await demo.CommandAsync("escena", "Pausa");
        Assert.Equal("Pausa", demo.State.Scene);
        await demo.CommandAsync("micro", null);
        Assert.True(demo.State.MicMuted);
    }

    [Fact]
    public void Config_has_obs_defaults_and_reads_them()
    {
        var cfg = new SimDashConfig();
        Assert.True(cfg.Obs.Enabled);
        Assert.Equal("127.0.0.1", cfg.Obs.Host);
        Assert.Equal(4455, cfg.Obs.Port);
        Assert.Equal("", cfg.Obs.Password);

        var json = """{ "obs": { "activo": false, "host": "192.168.1.20", "puerto": 4460, "password": "abc", "micro": "Micro USB" } }""";
        var read = JsonSerializer.Deserialize<SimDashConfig>(json, SimDashConfig.JsonOptions)!;
        Assert.False(read.Obs.Enabled);
        Assert.Equal("192.168.1.20", read.Obs.Host);
        Assert.Equal(4460, read.Obs.Port);
        Assert.Equal("abc", read.Obs.Password);
        Assert.Equal("Micro USB", read.Obs.Mic);
        Assert.Contains(SimDashConfig.DefaultActions(), a => a.Id == "guardar_clip" && a.Name == "Clip CSP");
        Assert.True(SimDashConfig.IsDefaultName("guardar_clip", "Guardar clip"));
    }
}
