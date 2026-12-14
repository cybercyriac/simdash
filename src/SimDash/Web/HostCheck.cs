using System.Net;
using System.Net.NetworkInformation;
using Microsoft.AspNetCore.Http;

namespace SimDash.Web;

/// <summary>
/// Contra el «DNS rebinding»: una web maliciosa (evil.example) hace que su nombre apunte a la IP de este PC y, como
/// para el navegador sigue siendo evil.example, la comprobación de Origin no la para (Origin y Host coinciden). Lo que
/// sí la delata es el Host: simdash solo responde si se le llama por una IP, por «localhost», por el nombre de este PC
/// (también con .local o el sufijo DNS de la red) o por un nombre de "hostsPermitidos" en simdash.json.
/// </summary>
public sealed class HostCheck
{
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _warned = new(StringComparer.OrdinalIgnoreCase);

    public HostCheck(IEnumerable<string>? extraHosts, string? machineName = null, string? dnsSuffix = null)
    {
        _names.Add("localhost");
        machineName ??= SafeMachineName();
        dnsSuffix ??= SafeDnsSuffix();
        if (!string.IsNullOrWhiteSpace(machineName))
        {
            _names.Add(machineName);
            _names.Add(machineName + ".local");
            if (!string.IsNullOrWhiteSpace(dnsSuffix)) _names.Add($"{machineName}.{dnsSuffix.Trim('.')}");
        }
        foreach (var h in extraHosts ?? [])
            if (!string.IsNullOrWhiteSpace(h)) _names.Add(h.Trim().TrimEnd('.'));
    }

    public bool IsAllowed(HostString host)
    {
        if (!host.HasValue) return false;
        string name = host.Host.Trim('[', ']').TrimEnd('.');
        if (name.Length == 0) return false;
        if (IPAddress.TryParse(name, out _)) return true;
        return _names.Contains(name);
    }

    /// <summary>Middleware: corta con 403 cualquier petición con un Host que no es de este PC.</summary>
    public async Task InvokeAsync(HttpContext ctx, Func<Task> next)
    {
        if (IsAllowed(ctx.Request.Host))
        {
            await next();
            return;
        }
        string host = ctx.Request.Host.Value ?? "";
        lock (_warned)
        {
            if (_warned.Count < 20 && _warned.Add(host))
                Log.Warn($"Petición rechazada: el nombre «{host}» no es de este PC. Si es tuyo, añádelo a \"hostsPermitidos\" en simdash.json.");
        }
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        await ctx.Response.WriteAsync("simdash: host not allowed");
    }

    private static string? SafeMachineName()
    {
        try { return Environment.MachineName; } catch { return null; }
    }

    private static string? SafeDnsSuffix()
    {
        try { return IPGlobalProperties.GetIPGlobalProperties().DomainName; } catch { return null; }
    }
}
