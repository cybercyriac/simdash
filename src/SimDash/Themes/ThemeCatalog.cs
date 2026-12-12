using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SimDash.Themes;

/// <summary>
/// Un tema del móvil, tal cual está en <c>src/SimDash/temas/*.json</c> (o en la carpeta <c>simdash-temas</c> junto al exe).
/// Lo visual (variables CSS y luces de cambio) se manda entero al móvil; lo de reconocer coches/marcas lo usa el PC.
/// </summary>
public sealed class ThemeDef
{
    public const string KindDefault = "defecto", KindBrand = "marca", KindCar = "coche";

    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("nombre")] public string Name { get; set; } = "";
    /// <summary>"defecto", "marca" o "coche".</summary>
    [JsonPropertyName("tipo")] public string Kind { get; set; } = "";
    /// <summary>Id de marca (p. ej. "honda"). En los temas de coche, la marca a la que pertenece.</summary>
    [JsonPropertyName("marca")] public string? Brand { get; set; }
    [JsonPropertyName("descripcion")] public string? Description { get; set; }
    /// <summary>Texto que se enseña como distintivo (nunca un logo): "TYPE R", "M", "RS"…</summary>
    [JsonPropertyName("insignia")] public string? Badge { get; set; }

    /// <summary>Solo marca: cómo se escribe la marca en ids, en el "brand" de ui_car.json o en el nombre ("mercedes", "benz", "amg"…).</summary>
    [JsonPropertyName("alias")] public List<string> Aliases { get; set; } = [];
    /// <summary>Solo marca: modelos que delatan la marca aunque el id no la diga ("supra", "e46", "evo*"…). <c>*</c> al final = prefijo.</summary>
    [JsonPropertyName("modelos")] public List<string> Models { get; set; } = [];
    /// <summary>Solo coche: grupos de palabras; tienen que cumplirse todos los grupos, y en cada grupo vale cualquiera.</summary>
    [JsonPropertyName("coincide")] public List<List<string>> Match { get; set; } = [];

    /// <summary>
    /// Opcional. Cómo es el cuentavueltas: "esfera" (reloj redondo, como siempre) o "barra" (barra horizontal con la
    /// marcha en grande en medio, como un dash de carreras). Sin poner = "esfera", así los temas de antes no cambian.
    /// </summary>
    [JsonPropertyName("reloj")] public string? Gauge { get; set; }

    [JsonPropertyName("luces")] public LedStyle Leds { get; set; } = new();
    /// <summary>Variables CSS del móvil ("--bg", "--accent"…): lo que no se pone se queda como en el tema por defecto.</summary>
    [JsonPropertyName("variables")] public Dictionary<string, string> Vars { get; set; } = [];

    [JsonIgnore] public bool IsDefault => Kind == KindDefault;
    [JsonIgnore] public bool IsBrand => Kind == KindBrand;
    [JsonIgnore] public bool IsCar => Kind == KindCar;
}

/// <summary>Luces de cambio del tema: colores por tramos, color de «¡cambia!», forma y cómo se encienden.</summary>
public sealed class LedStyle
{
    [JsonPropertyName("zonas")] public List<LedZone> Zones { get; set; } = [];
    [JsonPropertyName("cambio")] public string? Shift { get; set; }
    /// <summary>"pastilla", "punto", "hexagono", "segmento" o "barra".</summary>
    [JsonPropertyName("forma")] public string? Shape { get; set; }
    /// <summary>"izquierda" (de izquierda a derecha) o "centro" (de los lados hacia el centro, como un volante de carreras).</summary>
    [JsonPropertyName("orden")] public string? Order { get; set; }
    /// <summary>Opcional. Cada cuántos ms parpadean al llegar a «¡cambia!» (por defecto 70; 0 = fijas, sin parpadear).</summary>
    [JsonPropertyName("parpadeoMs")] public int? BlinkMs { get; set; }
    /// <summary>Opcional. true = cada zona se enciende entera de golpe (como algunos volantes de F1) en vez de luz a luz.</summary>
    [JsonPropertyName("porZonas")] public bool? ByZone { get; set; }
}

public sealed class LedZone
{
    [JsonPropertyName("color")] public string Color { get; set; } = "";
    [JsonPropertyName("n")] public int Count { get; set; }
}

/// <summary>Todos los temas: los que lleva el exe y los del usuario (mismo id = sustituye al incluido).</summary>
public sealed partial class ThemeCatalog
{
    public const string DefaultId = "defecto";
    public static readonly string[] Shapes = ["pastilla", "punto", "hexagono", "segmento", "barra"];
    public static readonly string[] Gauges = ["esfera", "barra"];

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions WireOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Dictionary<string, ThemeDef> _byId;

    /// <summary>Orden para enseñar en el móvil: defecto, y cada marca seguida de sus temas de coche.</summary>
    public IReadOnlyList<ThemeDef> All { get; }
    public ThemeDef Default { get; }
    public IReadOnlyList<ThemeDef> Brands { get; }
    /// <summary>Temas de coche, los más exigentes (más grupos) primero.</summary>
    public IReadOnlyList<ThemeDef> Cars { get; }

    public ThemeCatalog(IEnumerable<ThemeDef> themes)
    {
        _byId = new Dictionary<string, ThemeDef>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in themes) _byId[t.Id] = t;
        Default = _byId.GetValueOrDefault(DefaultId) ?? throw new InvalidOperationException("Falta el tema «defecto».");
        Brands = _byId.Values.Where(t => t.IsBrand).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
        Cars = _byId.Values.Where(t => t.IsCar).OrderByDescending(t => t.Match.Count).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
        var all = new List<ThemeDef> { Default };
        foreach (var b in Brands)
        {
            all.Add(b);
            all.AddRange(Cars.Where(c => c.Brand == b.Brand).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
        }
        all.AddRange(Cars.Where(c => !all.Contains(c)));
        All = all;
    }

    public ThemeDef? Find(string? id) => id is null ? null : _byId.GetValueOrDefault(id);

    public ThemeDef? BrandTheme(string? brandId) => brandId is null ? null : Brands.FirstOrDefault(b => b.Brand == brandId);

    /// <summary>{"t":"temas","lista":[…]}: se manda una vez a cada móvil.</summary>
    public byte[] ToWire() => JsonSerializer.SerializeToUtf8Bytes(new { t = "temas", lista = All }, WireOptions);

    /// <summary>Los temas incluidos en el exe más los de <paramref name="userFolder"/> (si existe).</summary>
    public static ThemeCatalog Load(string? userFolder, List<string> warnings)
    {
        var themes = new List<ThemeDef>();
        var asm = Assembly.GetExecutingAssembly();
        foreach (var name in asm.GetManifestResourceNames().Order(StringComparer.Ordinal))
        {
            var norm = name.Replace('\\', '/');
            if (!norm.StartsWith("temas/", StringComparison.Ordinal) || !norm.EndsWith(".json", StringComparison.Ordinal)) continue;
            using var s = asm.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(s);
            Add(themes, reader.ReadToEnd(), norm, warnings);
        }
        if (userFolder is not null && Directory.Exists(userFolder))
        {
            foreach (var file in Directory.EnumerateFiles(userFolder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                try { Add(themes, File.ReadAllText(file), file, warnings); }
                catch (IOException e) { warnings.Add($"{file}: {e.Message}"); }
            }
        }
        return new ThemeCatalog(themes);
    }

    /// <summary>Lee y valida un tema. Si está mal, se avisa y no se añade.</summary>
    public static void Add(List<ThemeDef> into, string json, string origin, List<string> warnings)
    {
        ThemeDef? t;
        try { t = JsonSerializer.Deserialize<ThemeDef>(json, ReadOptions); }
        catch (JsonException e)
        {
            warnings.Add($"Tema {origin}: no es JSON válido (línea {e.LineNumber + 1}): {e.Message}");
            return;
        }
        if (t is null) return;
        if (Validate(t) is { } error)
        {
            warnings.Add($"Tema {origin}: {error}");
            return;
        }
        t.Brand = t.Brand?.ToLowerInvariant();
        t.Aliases = t.Aliases.Select(BrandDetector.NormalizePattern).Where(p => p.Length > 0).ToList();
        t.Models = t.Models.Select(BrandDetector.NormalizePattern).Where(p => p.Length > 0).ToList();
        t.Match = t.Match.Select(g => g.Select(BrandDetector.NormalizePattern).Where(p => p.Length > 0).ToList()).Where(g => g.Count > 0).ToList();
        into.RemoveAll(x => string.Equals(x.Id, t.Id, StringComparison.OrdinalIgnoreCase));
        into.Add(t);
    }

    internal static string? Validate(ThemeDef t)
    {
        if (!IdPattern().IsMatch(t.Id)) return "\"id\" tiene que ser minúsculas, números y _ (p. ej. \"honda_civic_type_r\").";
        if (string.IsNullOrWhiteSpace(t.Name)) return "falta \"nombre\".";
        switch (t.Kind)
        {
            case ThemeDef.KindDefault:
                if (t.Id != DefaultId) return $"solo el tema «{DefaultId}» puede ser de tipo \"defecto\".";
                break;
            case ThemeDef.KindBrand:
                if (string.IsNullOrWhiteSpace(t.Brand)) return "un tema de marca necesita \"marca\".";
                if (t.Aliases.Count == 0) return "un tema de marca necesita \"alias\" (cómo se escribe la marca).";
                break;
            case ThemeDef.KindCar:
                if (string.IsNullOrWhiteSpace(t.Brand)) return "un tema de coche necesita \"marca\".";
                if (t.Match.Count == 0 || t.Match.Any(g => g.Count == 0)) return "un tema de coche necesita \"coincide\" con al menos un grupo de palabras.";
                break;
            default:
                return "\"tipo\" tiene que ser \"defecto\", \"marca\" o \"coche\".";
        }
        foreach (var (key, value) in t.Vars)
        {
            if (!VarName().IsMatch(key)) return $"variable «{key}»: los nombres empiezan por -- (p. ej. \"--accent\").";
            if (value.IndexOfAny([';', '{', '}', '<', '>']) >= 0) return $"variable «{key}»: valor no válido.";
        }
        if (t.Leds.Shape is { } shape && !Shapes.Contains(shape)) return $"\"luces\".\"forma\" tiene que ser una de: {string.Join(", ", Shapes)}.";
        if (t.Leds.Order is { } order && order is not ("izquierda" or "centro")) return "\"luces\".\"orden\" tiene que ser \"izquierda\" o \"centro\".";
        if (t.Leds.BlinkMs is < 0 or > 1000) return "\"luces\".\"parpadeoMs\" tiene que estar entre 0 (sin parpadeo) y 1000.";
        if (t.Gauge is { } gauge && !Gauges.Contains(gauge)) return $"\"reloj\" tiene que ser uno de: {string.Join(", ", Gauges)}.";
        int leds = t.Leds.Zones.Sum(z => z.Count);
        if (t.Leds.Zones.Any(z => z.Count < 1 || string.IsNullOrWhiteSpace(z.Color)) || leds > 30)
            return "\"luces\".\"zonas\": cada zona con \"color\" y \"n\" ≥ 1, como mucho 30 luces en total.";
        return null;
    }

    [GeneratedRegex("^[a-z0-9_]{1,40}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^--[a-z0-9-]{1,40}$")]
    private static partial Regex VarName();
}
