using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using SimDash.Setup;

namespace SimDash.Themes;

/// <summary>De dónde sacar la marca y el nombre de un coche por su id.</summary>
public interface ICarInfoSource
{
    CarUiInfo? Get(string carId);
}

/// <summary>
/// Lee <c>assettocorsa\content\cars\&lt;id&gt;\ui\ui_car.json</c> en el PC del juego. La carpeta de AC sale de
/// "carpetaAC" en simdash.json, de Steam o, si AC está abierto, de dónde está su acs.exe.
/// </summary>
public sealed class AcCarInfoSource(string? configuredFolder) : ICarInfoSource
{
    private readonly ConcurrentDictionary<string, CarUiInfo?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private string? _acFolder;
    private bool _warned;

    public CarUiInfo? Get(string carId)
    {
        if (!IsSafeId(carId)) return null;
        if (_cache.TryGetValue(carId, out var cached)) return cached;

        _acFolder ??= CspAppInstaller.FindAcFolder(configuredFolder) ?? RunningAcFolder();
        if (_acFolder is null)
        {
            if (!_warned) Log.Warn("No encuentro la carpeta de Assetto Corsa: la marca del coche se deduce solo de su id. Pon \"carpetaAC\" en simdash.json si quieres que lea ui_car.json.");
            _warned = true;
            return null; // sin cachear: puede que AC aún no esté abierto
        }

        var path = Path.Combine(_acFolder, "content", "cars", carId, "ui", "ui_car.json");
        CarUiInfo? info = null;
        try
        {
            if (File.Exists(path)) info = UiCarJson.Parse(File.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"No pude leer {path}: {e.Message}");
        }
        _cache[carId] = info;
        return info;
    }

    /// <summary>El id viene de la memoria de AC: que no se salga de content\cars.</summary>
    internal static bool IsSafeId(string carId) =>
        carId.Length is > 0 and <= 64 && !carId.Contains("..", StringComparison.Ordinal) && carId.IndexOfAny(['/', '\\', ':']) < 0;

    private static string? RunningAcFolder()
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var p in Process.GetProcessesByName("acs"))
        {
            using (p)
            {
                try
                {
                    if (p.MainModule?.FileName is { } exe && Path.GetDirectoryName(exe) is { } dir && Directory.Exists(Path.Combine(dir, "content", "cars")))
                        return dir;
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // AC como administrador: no deja ver su ruta.
                }
            }
        }
        return null;
    }
}

/// <summary>
/// ui_car.json de Kunos y de mods: muchos no son JSON válido (saltos de línea dentro de la descripción, comas
/// de más…). Se intenta como JSON y, si no, se buscan "brand" y "name" a mano.
/// </summary>
public static partial class UiCarJson
{
    private static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static CarUiInfo? Parse(string text)
    {
        string? brand = null, name = null;
        try
        {
            using var doc = JsonDocument.Parse(text, Lenient);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (doc.RootElement.TryGetProperty("brand", out var b) && b.ValueKind == JsonValueKind.String) brand = b.GetString();
                if (doc.RootElement.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String) name = n.GetString();
            }
        }
        catch (JsonException)
        {
            brand = Field(text, "brand");
            name = Field(text, "name");
        }
        brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();
        name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        return brand is null && name is null ? null : new CarUiInfo(brand, name);
    }

    private static string? Field(string text, string key)
    {
        foreach (Match m in FieldPattern().Matches(text))
        {
            if (m.Groups[1].Value != key) continue;
            var raw = m.Groups[2].Value;
            try { return JsonSerializer.Deserialize<string>("\"" + raw + "\""); }
            catch (JsonException) { return raw; }
        }
        return null;
    }

    [GeneratedRegex("\"(brand|name)\"\\s*:\\s*\"((?:[^\"\\\\\\r\\n]|\\\\.)*)\"")]
    private static partial Regex FieldPattern();
}
