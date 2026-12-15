namespace SimDash.Themes;

/// <summary>Lo que dice el <c>ui/ui_car.json</c> del coche (si se puede leer).</summary>
public sealed record CarUiInfo(string? Brand, string? Name);

/// <summary>Marca reconocida. <paramref name="BrandId"/> es null si no hay tema para ella (o no se sabe cuál es).</summary>
public sealed record BrandMatch(string? BrandId, string? Label, string Source)
{
    public const string FromUi = "ui_car.json", FromId = "id";
    public static readonly BrandMatch None = new(null, null, "");
}

/// <summary>
/// Saca la marca de un coche de AC. Primero el "brand" de ui_car.json; si no lo hay o no se reconoce, del id
/// (y del nombre de ui_car.json): cada alias de marca que aparece suma 3 y cada modelo que la delata suma 2,
/// gana la que más suma. Así «ks_mercedes_190_evo2» es Mercedes aunque «evo» apunte a Mitsubishi.
/// </summary>
public sealed class BrandDetector(ThemeCatalog catalog)
{
    public BrandMatch Detect(string carId, CarUiInfo? ui)
    {
        if (!string.IsNullOrWhiteSpace(ui?.Brand))
        {
            var brandTokens = Tokens(ui.Brand);
            var fromUi = catalog.Brands.FirstOrDefault(b => b.Aliases.Any(a => Matches(a, brandTokens)));
            if (fromUi is not null) return new BrandMatch(fromUi.Brand, fromUi.Name, BrandMatch.FromUi);
        }

        var tokens = Tokens(carId + " " + ui?.Name);
        ThemeDef? best = null;
        int bestScore = 0;
        foreach (var b in catalog.Brands)
        {
            int score = (b.Aliases.Any(a => Matches(a, tokens)) ? 3 : 0) + 2 * b.Models.Count(m => Matches(m, tokens));
            if (score > bestScore) { best = b; bestScore = score; }
        }
        if (best is not null) return new BrandMatch(best.Brand, best.Name, BrandMatch.FromId);

        // Marca que dice ui_car.json pero sin tema propio («Lexus»): se cuenta para explicar por qué va el de defecto.
        return string.IsNullOrWhiteSpace(ui?.Brand) ? BrandMatch.None : new BrandMatch(null, ui.Brand.Trim(), BrandMatch.FromUi);
    }

    /// <summary>"ks_Toyota_Supra-MKIV (A80)" → ["ks", "toyota", "supra", "mkiv", "a80"].</summary>
    public static string[] Tokens(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var parts = new List<string>();
        int start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool word = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (word && start < 0) start = i;
            else if (!word && start >= 0)
            {
                parts.Add(text[start..i].ToLowerInvariant());
                start = -1;
            }
        }
        return [.. parts];
    }

    /// <summary>"Type_R" → "type r"; "Evo*" → "evo*" (el * final es «empieza por»).</summary>
    public static string NormalizePattern(string pattern)
    {
        var t = Tokens(pattern);
        if (t.Length == 0) return "";
        return string.Join(' ', t) + (pattern.TrimEnd().EndsWith('*') ? "*" : "");
    }

    /// <summary>
    /// Un patrón ya normalizado contra las palabras: "supra" = una palabra igual; "type r" = esas palabras seguidas;
    /// "evo*" = una palabra que empieza por «evo» (evo, evo9, evolution…).
    /// </summary>
    public static bool Matches(string pattern, string[] tokens)
    {
        if (pattern.EndsWith('*'))
        {
            var prefix = pattern[..^1];
            return tokens.Any(t => t.StartsWith(prefix, StringComparison.Ordinal));
        }
        int space = pattern.IndexOf(' ');
        if (space < 0) return Array.IndexOf(tokens, pattern) >= 0;
        var words = pattern.Split(' ');
        for (int i = 0; i + words.Length <= tokens.Length; i++)
        {
            int k = 0;
            while (k < words.Length && tokens[i + k] == words[k]) k++;
            if (k == words.Length) return true;
        }
        return false;
    }
}

/// <summary>
/// Por qué se eligió un tema, sin idioma: el móvil lo traduce con <c>why.&lt;Code&gt;</c> y <c>from.&lt;From&gt;</c>
/// (lang/*.json). <see cref="Spanish"/> es el texto de siempre, para la consola del PC y los móviles con una web antigua.
/// </summary>
public sealed record ThemeWhy(string Code, string? Car = null, string? Brand = null, string? From = null, string? CarId = null)
{
    public const string ManualCode = "manual", PinnedCode = "pinned", NoCarCode = "noCar", CarCode = "car", BrandCode = "brand",
        UnknownBrandCode = "unknownBrand", NoBrandCode = "noBrand", ForzaCode = "forza";
    /// <summary>De dónde salió la marca: "ui" (ui_car.json) o "id" (deducida del id del coche).</summary>
    public const string FromUi = "ui", FromId = "id";

    public string Spanish()
    {
        string from = From == FromUi ? "según ui_car.json" : $"deducida del id «{CarId}»";
        return Code switch
        {
            ManualCode => "Dura hasta que cambies de coche.",
            PinnedCode => "Guardado en simdash.json para este coche.",
            NoCarCode => "Todavía no hay coche en pista.",
            CarCode => $"Coche reconocido: {Car} (marca {Brand}, {from}).",
            BrandCode => $"Marca {Brand} ({from}).",
            UnknownBrandCode => $"La marca «{Brand}» no tiene tema propio.",
            ForzaCode => "Forza no dice la marca del coche (solo su número): tema por defecto, o elige uno y fíjalo para este coche.",
            _ => $"No reconozco la marca de «{CarId}».",
        };
    }
}

/// <summary>Tema elegido y por qué. <paramref name="Reason"/>: "manual", "fijado", "coche", "marca" o "defecto".</summary>
public sealed record ThemeChoice(ThemeDef Theme, string Reason, ThemeWhy Why, ThemeDef Auto, string AutoReason, ThemeWhy AutoWhy, BrandMatch Brand)
{
    /// <summary>El porqué en español (consola del PC).</summary>
    public string Detail => Why.Spanish();
    public string AutoDetail => AutoWhy.Spanish();
}

/// <summary>Prioridad: elegido a mano ahora &gt; fijado para el coche en simdash.json &gt; tema del coche &gt; de la marca &gt; defecto.</summary>
public sealed class ThemeResolver(ThemeCatalog catalog)
{
    public const string Manual = "manual", Pinned = "fijado", Car = "coche", Brand = "marca", Default = "defecto";

    private readonly BrandDetector _brands = new(catalog);

    public ThemeCatalog Catalog => catalog;

    /// <summary>Coches de Forza: "forza_" + su número (CarOrdinal). No hay marca que deducir.</summary>
    public const string ForzaIdPrefix = "forza_";

    public static bool IsForzaId(string? carId) =>
        carId is not null && carId.StartsWith(ForzaIdPrefix, StringComparison.Ordinal)
        && int.TryParse(carId.AsSpan(ForzaIdPrefix.Length), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out _);

    public ThemeChoice Resolve(string carId, CarUiInfo? ui, string? pinnedId = null, string? manualId = null)
    {
        var brand = string.IsNullOrWhiteSpace(carId) || IsForzaId(carId) ? BrandMatch.None : _brands.Detect(carId, ui);
        var (auto, reason, why) = Automatic(carId, ui, brand);

        if (catalog.Find(manualId) is { } manual)
            return new ThemeChoice(manual, Manual, new ThemeWhy(ThemeWhy.ManualCode), auto, reason, why, brand);
        if (catalog.Find(pinnedId) is { } pinned)
            return new ThemeChoice(pinned, Pinned, new ThemeWhy(ThemeWhy.PinnedCode), auto, reason, why, brand);
        return new ThemeChoice(auto, reason, why, auto, reason, why, brand);
    }

    private (ThemeDef, string, ThemeWhy) Automatic(string carId, CarUiInfo? ui, BrandMatch brand)
    {
        if (string.IsNullOrWhiteSpace(carId)) return (catalog.Default, Default, new ThemeWhy(ThemeWhy.NoCarCode));
        if (IsForzaId(carId)) return (catalog.Default, Default, new ThemeWhy(ThemeWhy.ForzaCode, null, null, null, carId));

        string from = brand.Source == BrandMatch.FromUi ? ThemeWhy.FromUi : ThemeWhy.FromId;
        if (brand.BrandId is not null)
        {
            var tokens = BrandDetector.Tokens(carId + " " + ui?.Name);
            var car = catalog.Cars.FirstOrDefault(c => c.Brand == brand.BrandId && c.Match.All(g => g.Any(p => BrandDetector.Matches(p, tokens))));
            if (car is not null) return (car, Car, new ThemeWhy(ThemeWhy.CarCode, car.Name, brand.Label, from, carId));
            if (catalog.BrandTheme(brand.BrandId) is { } b) return (b, Brand, new ThemeWhy(ThemeWhy.BrandCode, null, brand.Label, from, carId));
        }
        if (brand.Label is not null) return (catalog.Default, Default, new ThemeWhy(ThemeWhy.UnknownBrandCode, null, brand.Label, null, carId));
        return (catalog.Default, Default, new ThemeWhy(ThemeWhy.NoBrandCode, null, null, null, carId));
    }
}
