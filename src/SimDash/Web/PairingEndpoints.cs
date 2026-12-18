using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SimDash.Web;

/// <summary>Los mensajes del emparejamiento por WebSocket.</summary>
public static class PairingProtocol
{
    /// <summary>{"t":"hola","token":"…"} → el token (vacío si el móvil no tiene); cualquier otro mensaje → null.</summary>
    public static string? ReadHello(ReadOnlySpan<byte> json)
    {
        string? type = null, token = null;
        try
        {
            var r = new Utf8JsonReader(json);
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) return null;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                string name = r.GetString()!;
                r.Read();
                if (name == "t" && r.TokenType == JsonTokenType.String) type = r.GetString();
                else if (name == "token" && r.TokenType == JsonTokenType.String) token = r.GetString();
                else r.Skip();
            }
        }
        catch (JsonException) { return null; }
        return type == "hola" ? token ?? "" : null;
    }

    /// <summary>{"t":"modulos","off":["retrovisor",…]} → la lista; cualquier otro mensaje → null.</summary>
    public static List<string>? ReadModules(ReadOnlySpan<byte> json)
    {
        string? type = null;
        List<string>? off = null;
        try
        {
            var r = new Utf8JsonReader(json);
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) return null;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                string name = r.GetString()!;
                r.Read();
                if (name == "t" && r.TokenType == JsonTokenType.String) type = r.GetString();
                else if (name == "off" && r.TokenType == JsonTokenType.StartArray)
                {
                    off = [];
                    while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                    {
                        if (r.TokenType == JsonTokenType.String && off.Count < 20) off.Add(r.GetString()!);
                        else r.Skip();
                    }
                }
                else r.Skip();
            }
        }
        catch (JsonException) { return null; }
        return type == "modulos" ? off ?? [] : null;
    }

    /// <summary>{"t":"botonera","layout":"volante"} → el layout; cualquier otro mensaje → null.</summary>
    public static string? ReadLayout(ReadOnlySpan<byte> json)
    {
        string? type = null, layout = null;
        try
        {
            var r = new Utf8JsonReader(json);
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) return null;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                string name = r.GetString()!;
                r.Read();
                if (name == "t" && r.TokenType == JsonTokenType.String) type = r.GetString();
                else if (name == "layout" && r.TokenType == JsonTokenType.String) layout = r.GetString();
                else r.Skip();
            }
        }
        catch (JsonException) { return null; }
        return type == "botonera" ? layout ?? "" : null;
    }

    /// <param name="layout">El layout de botonera guardado para ese móvil; null = no hay (el móvil usa el suyo local o el clásico).</param>
    public static byte[] Access(bool paired, bool required, bool forgotten = false, IEnumerable<string>? disabledModules = null, string? layout = null)
    {
        var msg = new Dictionary<string, object>
        {
            ["t"] = "acceso",
            ["emparejado"] = paired,
            ["necesario"] = required,
            ["olvidado"] = forgotten,
            ["modulosOff"] = (disabledModules ?? []).Order(StringComparer.Ordinal).ToArray(),
        };
        if (layout is not null) msg["botonera"] = layout;
        return JsonSerializer.SerializeToUtf8Bytes(msg);
    }

    /// <summary>
    /// Retrovisor: el primer mensaje del móvil tiene que ser {"t":"hola","token":…} de uno emparejado y que no haya
    /// apagado el retrovisor; si no, se le dice por qué y se cierra sin capturar la pantalla. Devuelve su token ("" con
    /// el emparejamiento desactivado), o null si no puede seguir.
    /// </summary>
    /// <param name="local">Desde el propio PC: no hace falta emparejar (pero sí se respetan sus módulos si lo está).</param>
    public static async Task<string?> GateAsync(WebSocket socket, DevicePairing pairing, CancellationToken ct, bool local = false)
    {
        if (!pairing.Enabled) return "";
        string? token = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var buffer = new byte[1024];
            var result = await socket.ReceiveAsync(buffer, timeout.Token);
            if (result.MessageType == WebSocketMessageType.Text && result.EndOfMessage)
                token = ReadHello(buffer.AsSpan(0, result.Count));
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { return null; }

        bool paired = pairing.IsPaired(token) || local;
        var off = pairing.DisabledModules(token);
        bool ok = paired && !off.Contains("retrovisor");
        try
        {
            await socket.SendAsync(Access(paired, true, forgotten: !paired && token is { Length: > 0 }, off), WebSocketMessageType.Text, true, ct);
            if (!ok) await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, paired ? "module off" : "not paired", ct);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { return null; }
        return ok ? token ?? "" : null;
    }
}

/// <summary>
/// API del emparejamiento. Del móvil: POST /api/emparejar/codigo (que el PC enseñe un código) y POST /api/emparejar
/// {"codigo":"123456"} → {"token":…}. Del propio PC (solo desde localhost, para la página /qr):
/// GET /api/emparejar/pc → código vigente y móviles emparejados; POST /api/emparejar/olvidar {"id":…}.
/// Todo pide el Origin de la propia web (o ninguno) y, los POST, JSON: un formulario de otra web no puede.
/// </summary>
public static class PairingEndpoints
{
    public static void MapPairing(this IEndpointRouteBuilder app, DevicePairing pairing)
    {
        app.MapPost("/api/emparejar/codigo", (HttpContext ctx) =>
        {
            if (Reject(ctx) is { } bad) return bad;
            if (!pairing.Enabled) return Results.Json(new { necesario = false });
            string who = $"{Remote(ctx)} · {DevicePairing.DeviceName(ctx.Request.Headers.UserAgent)}";
            var expires = pairing.RequestCode(who);
            return expires is { } e
                ? Results.Json(new { necesario = true, caduca = (int)Math.Ceiling((e - DateTimeOffset.UtcNow).TotalSeconds) })
                : Results.Json(new { error = "locked" }, statusCode: StatusCodes.Status429TooManyRequests);
        });

        app.MapPost("/api/emparejar", async (HttpContext ctx) =>
        {
            if (Reject(ctx) is { } bad) return bad;
            if (!pairing.Enabled) return Results.Json(new { necesario = false });
            string? code = null;
            try
            {
                using var doc = await JsonDocument.ParseAsync(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("codigo", out var c) && c.ValueKind == JsonValueKind.String)
                    code = c.GetString();
            }
            catch (JsonException) { }
            if (code is null || code.Length > 20) return Results.Json(new { error = "bad" }, statusCode: StatusCodes.Status400BadRequest);

            string remote = Remote(ctx);
            var r = pairing.TryPair(code, DevicePairing.DeviceName(ctx.Request.Headers.UserAgent));
            switch (r.Result)
            {
                case PairResult.Ok:
                    Log.Ok($"Móvil emparejado: {r.Device!.Name} ({remote}), id {r.Device.Id}. Para olvidarlo: simdash --olvidar {r.Device.Id}");
                    return Results.Json(new { token = r.Token, id = r.Device.Id, nombre = r.Device.Name });
                case PairResult.Wrong:
                    Log.Warn($"Código de emparejamiento equivocado desde {remote} (le quedan {r.Left} intentos con este código).");
                    return Results.Json(new { error = "wrong", quedan = r.Left }, statusCode: StatusCodes.Status403Forbidden);
                case PairResult.Locked:
                    return Results.Json(new { error = "locked", segundos = r.RetryAfterSeconds }, statusCode: StatusCodes.Status429TooManyRequests);
                default:
                    return Results.Json(new { error = "expired" }, statusCode: StatusCodes.Status410Gone);
            }
        });

        // Solo el propio PC: el código vigente (para enseñarlo en /qr) y la lista de móviles para olvidarlos.
        app.MapGet("/api/emparejar/pc", (HttpContext ctx) =>
        {
            if (Reject(ctx, localOnly: true) is { } bad) return bad;
            ctx.Response.Headers.CacheControl = "no-store";
            var code = pairing.CurrentCode;
            return Results.Json(new
            {
                activo = pairing.Enabled,
                codigo = code?.Code,
                caduca = code is { } c ? (int?)Math.Ceiling((c.Expires - DateTimeOffset.UtcNow).TotalSeconds) : null,
                dispositivos = pairing.Devices.Select(d => new { id = d.Id, nombre = d.Name, emparejado = d.PairedAt, visto = d.LastSeen }),
            });
        });

        app.MapPost("/api/emparejar/olvidar", async (HttpContext ctx) =>
        {
            if (Reject(ctx, localOnly: true) is { } bad) return bad;
            string? id = null;
            try
            {
                using var doc = await JsonDocument.ParseAsync(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("id", out var v) && v.ValueKind == JsonValueKind.String)
                    id = v.GetString();
            }
            catch (JsonException) { }
            if (string.IsNullOrEmpty(id)) return Results.BadRequest();
            int n = pairing.Revoke(id);
            if (n > 0) Log.Ok(id == "todos" ? "Olvidados todos los móviles emparejados." : $"Móvil {id} olvidado: tendrá que emparejarse otra vez.");
            return Results.Json(new { olvidados = n });
        });
    }

    /// <summary>Respuesta de rechazo, o null si la petición puede seguir.</summary>
    internal static IResult? Reject(HttpContext ctx, bool localOnly = false)
    {
        if (localOnly && !IsLocal(ctx)) return Results.NotFound();
        if (!OriginCheck.IsAllowed(ctx.Request)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        if (HttpMethods.IsPost(ctx.Request.Method) && !(ctx.Request.ContentType ?? "").StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        return null;
    }

    /// <summary>La IP del móvil para la consola, sin el «::ffff:» de IPv4 dentro de IPv6.</summary>
    private static string Remote(HttpContext ctx) =>
        ctx.Connection.RemoteIpAddress is { } ip ? (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString() : "?";

    /// <summary>¿La petición viene del propio PC? (Por IPv4, IPv6 o IPv4 dentro de IPv6, como la da Kestrel.)</summary>
    public static bool IsLocal(HttpContext ctx) =>
        ctx.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip);
}
