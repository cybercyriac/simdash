using Microsoft.AspNetCore.Http;

namespace SimDash.Web;

/// <summary>
/// Los WebSocket no tienen CORS: cualquier web abierta en un navegador del PC o de la LAN podría abrir
/// ws://localhost:8080/ws y pulsar teclas. El navegador siempre manda Origin, así que solo se acepta el
/// de la propia web de simdash (mismo host y puerto). Sin Origin (clientes que no son navegador) se deja pasar:
/// sin token de emparejamiento solo ven la telemetría. Que el Host sea de verdad este PC lo mira <see cref="HostCheck"/>.
/// Vale igual para la API (/api/emparejar…): un formulario de otra web también manda su Origin.
/// </summary>
public static class OriginCheck
{
    public static bool IsAllowed(HttpRequest request)
    {
        string? origin = request.Headers.Origin;
        if (string.IsNullOrEmpty(origin)) return true;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https")) return false;
        if (!request.Host.HasValue) return false;
        bool https = uri.Scheme == "https";
        int originPort = uri.IsDefaultPort ? (https ? 443 : 80) : uri.Port;
        int hostPort = request.Host.Port ?? (request.IsHttps ? 443 : 80);
        return string.Equals(uri.Host.Trim('[', ']'), request.Host.Host.Trim('[', ']'), StringComparison.OrdinalIgnoreCase) && originPort == hostPort;
    }
}
