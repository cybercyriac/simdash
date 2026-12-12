using System.Collections.Frozen;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;

namespace SimDash.Web;

/// <summary>
/// La web del móvil va dentro del exe (recursos "web/…"). Con <c>--web carpeta</c> se sirve desde disco,
/// para retocarla sin recompilar.
/// </summary>
public sealed class StaticFiles
{
    private readonly string? _folder;
    private readonly FrozenDictionary<string, (byte[] Data, string ETag)> _embedded;

    private static readonly FrozenDictionary<string, string> Types = new Dictionary<string, string>
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json",
        [".webmanifest"] = "application/manifest+json",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".ico"] = "image/x-icon",
        [".woff2"] = "font/woff2",
        [".mp4"] = "video/mp4",
        [".webm"] = "video/webm",
    }.ToFrozenDictionary();

    public StaticFiles(string? folder)
    {
        _folder = folder is null ? null : Path.GetFullPath(folder);
        var asm = Assembly.GetExecutingAssembly();
        var map = new Dictionary<string, (byte[], string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in asm.GetManifestResourceNames())
        {
            var norm = name.Replace('\\', '/');
            if (!norm.StartsWith("web/", StringComparison.Ordinal)) continue;
            using var s = asm.GetManifestResourceStream(name)!;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            var data = ms.ToArray();
            map["/" + norm[4..]] = (data, "\"" + Convert.ToHexString(SHA1.HashData(data))[..16] + "\"");
        }
        _embedded = map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    public int Count => _embedded.Count;

    public async Task<bool> TryServeAsync(HttpContext ctx)
    {
        string path = ctx.Request.Path.Value ?? "/";
        if (path == "/" || path.Length == 0) path = "/index.html";
        if (path.Contains("..", StringComparison.Ordinal)) return false;

        byte[] data;
        string etag;
        if (_folder is not null)
        {
            // Path.Combine con una ruta absoluta («/C:/…», «/\\servidor») devuelve esa ruta: hay que comprobar que sigue dentro.
            var file = Path.GetFullPath(Path.Combine(_folder, path.TrimStart('/', '\\')));
            string root = Path.EndsInDirectorySeparator(_folder) ? _folder : _folder + Path.DirectorySeparatorChar;
            if (!file.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return false;
            if (!File.Exists(file)) return false;
            data = await File.ReadAllBytesAsync(file);
            etag = "\"" + Convert.ToHexString(SHA1.HashData(data))[..16] + "\"";
        }
        else if (_embedded.TryGetValue(path, out var entry))
        {
            (data, etag) = entry;
        }
        else
        {
            return false;
        }

        var res = ctx.Response;
        res.Headers.ETag = etag;
        // Siempre revalidar: tras actualizar simdash.exe el móvil coge la web nueva sin borrar caché.
        res.Headers.CacheControl = "no-cache";
        if (ctx.Request.Headers.IfNoneMatch == etag)
        {
            res.StatusCode = StatusCodes.Status304NotModified;
            return true;
        }
        res.ContentType = Types.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream");
        res.ContentLength = data.Length;
        await res.Body.WriteAsync(data);
        return true;
    }
}
