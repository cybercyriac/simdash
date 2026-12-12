using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Hosting;
using SimDash.Web;

namespace SimDash.Obs;

/// <summary>Cómo está la conexión con OBS.</summary>
public enum ObsLink
{
    /// <summary>"obs" → "activo": false en simdash.json.</summary>
    Disabled,
    /// <summary>Recién arrancado: todavía no se ha intentado.</summary>
    Connecting,
    /// <summary>OBS cerrado o con el servidor WebSocket apagado (no responde en el puerto).</summary>
    NotRunning,
    /// <summary>OBS pide contraseña y la de simdash.json falta o no vale.</summary>
    AuthFailed,
    Connected,
}

/// <summary>Lo que el móvil sabe de OBS. Inmutable: cada cambio es un estado nuevo.</summary>
public sealed record ObsState
{
    public ObsLink Link { get; init; } = ObsLink.Connecting;
    /// <summary>Explicación (en español, para la consola) cuando no está conectado.</summary>
    public string Detail { get; init; } = "";
    /// <summary>La misma explicación para el móvil, que la traduce: lang/*.json → obs.&lt;Code&gt; con {arg}.</summary>
    public string Code { get; init; } = "";
    public string Arg { get; init; } = "";
    public string ObsVersion { get; init; } = "";

    public bool Recording { get; init; }
    public bool RecordPaused { get; init; }
    /// <summary>Tiempo grabado en el momento <see cref="RecordAt"/>.</summary>
    public long RecordMs { get; init; }
    public DateTimeOffset RecordAt { get; init; }

    /// <summary>El replay buffer está activado en los ajustes de OBS (si no, no se puede encender).</summary>
    public bool ReplayAvailable { get; init; }
    public bool ReplayActive { get; init; }
    /// <summary>Duración del replay buffer en segundos (0 = no se sabe).</summary>
    public int ReplaySeconds { get; init; }

    public string Scene { get; init; } = "";
    public IReadOnlyList<string> Scenes { get; init; } = [];

    /// <summary>Entrada de audio que hace de micro (null = no hay).</summary>
    public string? Mic { get; init; }
    public bool MicMuted { get; init; }

    public long RecordElapsedMs(DateTimeOffset now) =>
        !Recording ? 0 : RecordPaused ? RecordMs : RecordMs + Math.Max(0, (long)(now - RecordAt).TotalMilliseconds);

    /// <summary>Al perder la conexión se olvida todo menos el motivo.</summary>
    public static ObsState Offline(ObsLink link, string code, string detail, string arg = "") => new() { Link = link, Code = code, Detail = detail, Arg = arg };
}

/// <summary>
/// Respuesta a un botón de OBS del móvil. <see cref="Message"/> en español (webs antiguas); el móvil traduce
/// <see cref="Code"/> (lang/*.json → obs.&lt;Code&gt;, con {arg}). <see cref="Offer"/>: comando que puede ofrecer ("replay_on").
/// </summary>
public sealed record ObsReply(bool Ok, string? Message = null, string? Offer = null, string? Code = null, string? Arg = null)
{
    public static readonly ObsReply Done = new(true);
}

/// <summary>Aviso de OBS para todos los móviles: "clipSaved" o "recSaved", con el nombre del fichero.</summary>
public sealed record ObsNotice(string Code, string File)
{
    public string Text => Code switch
    {
        "clipSaved" => File.Length > 0 ? $"Clip de OBS guardado: {File}" : "Clip de OBS guardado",
        _ => File.Length > 0 ? $"Grabación de OBS guardada: {File}" : "Grabación de OBS guardada",
    };
}

public interface IObsSource : IDisposable
{
    /// <summary>Ha cambiado algo del estado.</summary>
    event Action? Changed;
    /// <summary>Aviso para todos los móviles (clip guardado, grabación guardada…).</summary>
    event Action<ObsNotice>? Notice;
    ObsState State { get; }
    Task StartAsync(CancellationToken ct);
    /// <summary>"clip", "grabar", "replay", "replay_on", "escena" (arg = nombre), "micro".</summary>
    Task<ObsReply> CommandAsync(string? command, string? arg);
}

/// <summary>Piezas puras del protocolo de obs-websocket 5 (sin red: se prueban solas).</summary>
public static class ObsProtocol
{
    public const int RpcVersion = 1;

    // Op codes de obs-websocket 5.
    public const int OpHello = 0, OpIdentify = 1, OpIdentified = 2, OpEvent = 5, OpRequest = 6, OpRequestResponse = 7;

    /// <summary>Eventos que interesan: General (ExitStarted), Config (perfil), Scenes, Inputs (micro) y Outputs (grabación, replay).</summary>
    public const int EventSubscriptions = (1 << 0) | (1 << 1) | (1 << 2) | (1 << 3) | (1 << 6);

    /// <summary>Código con el que OBS cierra el WebSocket si la contraseña no vale.</summary>
    public const int CloseAuthenticationFailed = 4009;

    // Códigos de requestStatus que se tratan aparte.
    public const int StatusOutputRunning = 500, StatusOutputNotRunning = 501, StatusInvalidResourceState = 604, StatusResourceNotFound = 600;

    /// <summary>
    /// Autenticación de obs-websocket 5: secret = base64(sha256(contraseña + salt)); auth = base64(sha256(secret + challenge)).
    /// </summary>
    public static string AuthString(string password, string salt, string challenge)
    {
        string secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    public static string Identify(string? auth, int eventSubscriptions = EventSubscriptions)
    {
        var d = new JsonObject { ["rpcVersion"] = RpcVersion, ["eventSubscriptions"] = eventSubscriptions };
        if (auth is not null) d["authentication"] = auth;
        return new JsonObject { ["op"] = OpIdentify, ["d"] = d }.ToJsonString();
    }

    public static string Request(string type, string id, JsonObject? data = null)
    {
        var d = new JsonObject { ["requestType"] = type, ["requestId"] = id };
        if (data is not null) d["requestData"] = data;
        return new JsonObject { ["op"] = OpRequest, ["d"] = d }.ToJsonString();
    }

    /// <summary>Un mensaje de OBS: op y su "d". Null si no se entiende.</summary>
    public static (int Op, JsonElement D)? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("op", out var op) || op.ValueKind != JsonValueKind.Number) return null;
            var d = root.TryGetProperty("d", out var dd) ? dd.Clone() : default;
            return (op.GetInt32(), d);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Las escenas en el orden en que salen en OBS (de arriba abajo): mayor sceneIndex primero.</summary>
    public static List<string> SceneNames(JsonElement scenes)
    {
        var list = new List<(int Index, string Name)>();
        if (scenes.ValueKind != JsonValueKind.Array) return [];
        foreach (var s in scenes.EnumerateArray())
        {
            string? name = Str(s, "sceneName");
            if (name is null) continue;
            int index = s.TryGetProperty("sceneIndex", out var i) && i.ValueKind == JsonValueKind.Number ? i.GetInt32() : -list.Count;
            list.Add((index, name));
        }
        return list.OrderByDescending(x => x.Index).Select(x => x.Name).ToList();
    }

    /// <summary>
    /// Qué entrada es «el micro»: la que diga simdash.json si existe; si no, el Mic/Aux de los ajustes de audio
    /// de OBS; si no, la primera captura de entrada de audio.
    /// </summary>
    public static string? PickMic(string? configured, IEnumerable<string?> specialMics, IReadOnlyList<(string Name, string Kind)> inputs)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var match = inputs.FirstOrDefault(i => string.Equals(i.Name, configured.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match.Name is not null) return match.Name;
        }
        foreach (var m in specialMics)
            if (!string.IsNullOrEmpty(m) && inputs.Any(i => i.Name == m)) return m;
        foreach (var (name, kind) in inputs)
            if (kind.StartsWith("wasapi_input_capture", StringComparison.Ordinal) || kind.StartsWith("coreaudio_input_capture", StringComparison.Ordinal)
                || kind.StartsWith("pulse_input_capture", StringComparison.Ordinal) || kind.StartsWith("alsa_input_capture", StringComparison.Ordinal))
                return name;
        return null;
    }

    /// <summary>Segundos del replay buffer según el modo de salida (Simple o Avanzado). 0 = no se sabe.</summary>
    public static int ReplaySeconds(string? outputMode, string? simpleValue, string? advancedValue)
    {
        string? v = string.Equals(outputMode, "Advanced", StringComparison.OrdinalIgnoreCase) ? advancedValue : simpleValue;
        return int.TryParse(v, out int s) && s > 0 ? s : 0;
    }

    public static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static bool? Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    public static long? Long(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long l) ? l : null;

    /// <summary>"C:\Vídeos\Replay 2026-12-12 21-03-11.mkv" → "Replay 2026-12-12 21-03-11.mkv".</summary>
    public static string FileName(string? path) =>
        string.IsNullOrEmpty(path) ? "" : path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
}

/// <summary>Publica el estado de OBS a los móviles y cuenta en la consola lo que cambia.</summary>
public sealed class ObsService(IObsSource source, ClientHub hub) : BackgroundService
{
    private readonly SemaphoreSlim _changed = new(0, 1);

    public IObsSource Source => source;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        source.Changed += Signal;
        source.Notice += OnNotice;
        var last = source.State;
        hub.SetSticky("obs", Serialize(last, DateTimeOffset.UtcNow));
        foreach (var line in Changes(new ObsState(), last)) Print(line); // la demo ya empieza conectada
        try
        {
            await source.StartAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Warn($"OBS no disponible: {e.Message}");
            return;
        }

        while (!ct.IsCancellationRequested)
        {
            // Espera a un cambio o, mientras graba (para corregir el reloj del móvil), como mucho 2 s.
            try { await _changed.WaitAsync(last.Recording ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(10), ct); }
            catch (OperationCanceledException) { break; }
            var now = source.State;
            hub.SetSticky("obs", Serialize(now, DateTimeOffset.UtcNow));
            foreach (var line in Changes(last, now)) Print(line);
            last = now;
        }
    }

    private static void Print((bool Warn, string Text) line)
    {
        if (line.Warn) Log.Warn(line.Text); else Log.Info(line.Text);
    }

    private void Signal()
    {
        if (_changed.CurrentCount == 0) _changed.Release();
    }

    private void OnNotice(ObsNotice n)
    {
        Log.Ok(n.Text);
        hub.Broadcast(ClientHub.Notice(n.Text, "obs." + n.Code, file: n.File));
    }

    /// <summary>Lo que se cuenta en la consola al pasar de un estado a otro.</summary>
    public static List<(bool Warn, string Text)> Changes(ObsState a, ObsState b)
    {
        var lines = new List<(bool, string)>();
        if (a.Link != b.Link || (b.Link != ObsLink.Connected && a.Detail != b.Detail))
        {
            switch (b.Link)
            {
                case ObsLink.Connected: lines.Add((false, $"OBS conectado{(b.ObsVersion.Length > 0 ? $" (OBS {b.ObsVersion})" : "")}.")); break;
                case ObsLink.NotRunning: lines.Add((false, $"OBS: {b.Detail}")); break;
                case ObsLink.AuthFailed: lines.Add((true, $"OBS: {b.Detail}")); break;
                case ObsLink.Disabled: lines.Add((false, "OBS desactivado en simdash.json.")); break;
            }
        }
        if (b.Link != ObsLink.Connected) return lines;
        bool wasOn = a.Link == ObsLink.Connected;
        if (wasOn && a.Recording != b.Recording) lines.Add((false, b.Recording ? "● OBS grabando." : "■ OBS: grabación parada."));
        else if (wasOn && b.Recording && a.RecordPaused != b.RecordPaused) lines.Add((false, b.RecordPaused ? "OBS: grabación en pausa." : "OBS: grabación reanudada."));
        if (wasOn && a.ReplayActive != b.ReplayActive) lines.Add((false, b.ReplayActive ? "OBS: replay buffer encendido." : "OBS: replay buffer apagado."));
        if (wasOn && a.Scene != b.Scene && b.Scene.Length > 0) lines.Add((false, $"OBS: escena «{b.Scene}»."));
        if (wasOn && a.Mic == b.Mic && b.Mic is not null && a.MicMuted != b.MicMuted) lines.Add((false, b.MicMuted ? $"OBS: micro silenciado ({b.Mic})." : $"OBS: micro activo ({b.Mic})."));
        if (!wasOn)
        {
            var parts = new List<string>();
            if (b.Recording) parts.Add("grabando");
            parts.Add(b.ReplayActive ? "replay buffer encendido" : b.ReplayAvailable ? "replay buffer apagado" : "replay buffer no activado en los ajustes de OBS");
            if (b.Scene.Length > 0) parts.Add($"escena «{b.Scene}»");
            parts.Add(b.Mic is null ? "sin micro" : $"micro «{b.Mic}»{(b.MicMuted ? " silenciado" : "")}");
            lines.Add((false, $"OBS: {string.Join(", ", parts)}."));
        }
        return lines;
    }

    private static readonly Dictionary<ObsLink, string> LinkNames = new()
    {
        [ObsLink.Disabled] = "desactivado",
        [ObsLink.Connecting] = "conectando",
        [ObsLink.NotRunning] = "cerrado",
        [ObsLink.AuthFailed] = "contraseña",
        [ObsLink.Connected] = "ok",
    };

    public static byte[] Serialize(ObsState s, DateTimeOffset now)
    {
        var buffer = new ArrayBufferWriter<byte>(512);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "obs");
            w.WriteString("estado", LinkNames[s.Link]);
            w.WriteString("msg", s.Detail);
            w.WriteString("code", s.Code);
            w.WriteString("arg", s.Arg);
            if (s.Link == ObsLink.Connected)
            {
                w.WriteString("ver", s.ObsVersion);
                w.WriteNumber("rec", s.Recording ? 1 : 0);
                w.WriteNumber("recPausa", s.RecordPaused ? 1 : 0);
                w.WriteNumber("recMs", s.RecordElapsedMs(now));
                w.WriteNumber("rb", s.ReplayActive ? 1 : 0);
                w.WriteNumber("rbOk", s.ReplayAvailable ? 1 : 0);
                w.WriteNumber("rbSeg", s.ReplaySeconds);
                w.WriteString("escena", s.Scene);
                w.WriteStartArray("escenas");
                foreach (var name in s.Scenes) w.WriteStringValue(name);
                w.WriteEndArray();
                if (s.Mic is not null) w.WriteString("mic", s.Mic);
                w.WriteNumber("micMute", s.MicMuted ? 1 : 0);
            }
            w.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Respuesta a un botón: {"t":"obsres","cmd":…,"ok":1|0,"msg":…,"ofrecer":…}.</summary>
    public static byte[] SerializeReply(string? command, ObsReply r)
    {
        var o = new JsonObject { ["t"] = "obsres", ["cmd"] = command ?? "", ["ok"] = r.Ok ? 1 : 0 };
        if (r.Message is not null) o["msg"] = r.Message;
        if (r.Offer is not null) o["ofrecer"] = r.Offer;
        if (r.Code is not null) o["code"] = r.Code;
        if (r.Arg is not null) o["arg"] = r.Arg;
        return JsonSerializer.SerializeToUtf8Bytes(o);
    }
}
