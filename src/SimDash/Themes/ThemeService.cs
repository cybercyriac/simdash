using System.Text.Json;
using SimDash.Web;

namespace SimDash.Themes;

/// <summary>
/// Elige el tema al cambiar de coche y atiende al móvil: elegir otro a mano, volver al automático, y fijar
/// un tema para el coche (se guarda en simdash.json → "temas" → "porCoche").
/// </summary>
public sealed class ThemeService
{
    private readonly ThemeResolver _resolver;
    private readonly ICarInfoSource _carInfo;
    private readonly SimDashConfig _config;
    private readonly string _configPath;
    private readonly ClientHub _hub;
    private readonly bool _demo;
    private readonly Lock _gate = new();

    private string _carId = "";
    private CarUiInfo? _ui;
    private string? _manual;
    private ThemeChoice _choice;

    public ThemeService(ThemeCatalog catalog, ICarInfoSource carInfo, SimDashConfig config, string configPath, ClientHub hub, bool demo)
    {
        _resolver = new ThemeResolver(catalog);
        _carInfo = carInfo;
        _config = config;
        _configPath = configPath;
        _hub = hub;
        _demo = demo;
        _choice = _resolver.Resolve("", null);
        hub.SetSticky("temas", catalog.ToWire());
        Publish();
    }

    public ThemeChoice Current { get { lock (_gate) return _choice; } }

    /// <summary>Nombre para enseñar: el de ui_car.json si lo hay.</summary>
    public string? CarName { get { lock (_gate) return _ui?.Name; } }

    /// <summary>
    /// Lo llama el bucle de telemetría cuando cambia el coche. Lee ui_car.json (una vez por coche) salvo con
    /// <paramref name="lookupUi"/> = false (Forza: no hay carpeta de coche que leer).
    /// </summary>
    public void OnCarChanged(string carId, bool lookupUi = true)
    {
        var ui = string.IsNullOrEmpty(carId) || !lookupUi ? null : _carInfo.Get(carId);
        lock (_gate)
        {
            if (carId == _carId && Equals(ui, _ui)) return;
            _carId = carId;
            _ui = ui;
            _manual = null;
            Update(log: true);
        }
    }

    /// <summary>
    /// Del móvil: {"t":"tema","cmd":"elegir","id":"bmw_m"} · "auto" · "fijar" (el tema actual, o "id") · "soltar".
    /// Devuelve un aviso para el móvil si algo no se puede hacer.
    /// </summary>
    public byte[]? HandleCommand(string? cmd, string? id)
    {
        lock (_gate)
        {
            switch (cmd)
            {
                case "elegir":
                    if (_resolver.Catalog.Find(id) is null) return ClientHub.Notice($"No hay ningún tema «{id}»", "noTheme", id);
                    _manual = id;
                    break;
                case "auto":
                    _manual = null;
                    break;
                case "fijar":
                    if (_carId.Length == 0) return ClientHub.Notice("No hay coche en pista para fijarle el tema", "noCarToPin");
                    var theme = id is null ? _choice.Theme : _resolver.Catalog.Find(id);
                    if (theme is null) return ClientHub.Notice($"No hay ningún tema «{id}»", "noTheme", id);
                    EditPins(pins => pins[_carId] = theme.Id);
                    _manual = null;
                    Save($"Tema «{theme.Name}» fijado para {_carId}.");
                    break;
                case "soltar":
                    if (_carId.Length == 0 || PinnedId() is null) return null;
                    EditPins(_ => { });
                    _manual = null;
                    Save($"Quitado el tema fijado para {_carId}.");
                    break;
                default:
                    return null;
            }
            Update(log: false);
            return null;
        }
    }

    private string? PinnedId() =>
        _config.Themes.PerCar.FirstOrDefault(kv => string.Equals(kv.Key, _carId, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>
    /// Copia, cambia y sustituye: el retrovisor puede estar guardando simdash.json a la vez y no debe ver el
    /// diccionario a medio cambiar. Antes de cambiar se quita el coche (sin distinguir mayúsculas).
    /// </summary>
    private void EditPins(Action<Dictionary<string, string>> change)
    {
        var pins = new Dictionary<string, string>(_config.Themes.PerCar.Where(kv => !string.Equals(kv.Key, _carId, StringComparison.OrdinalIgnoreCase)));
        change(pins);
        _config.Themes.PerCar = pins;
    }

    private void Save(string ok)
    {
        try
        {
            _config.Save(_configPath);
            Log.Ok(ok);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"No pude guardar simdash.json: {e.Message}");
        }
    }

    private void Update(bool log)
    {
        var pinned = _carId.Length > 0 ? PinnedId() : null;
        if (pinned is not null && _resolver.Catalog.Find(pinned) is null && log)
            Log.Warn($"simdash.json fija el tema «{pinned}» para {_carId}, pero no existe: uso el automático.");
        var before = _choice.Theme.Id;
        _choice = _resolver.Resolve(_carId, _ui, pinned, _manual);
        if (log && _carId.Length > 0)
            Log.Info($"Tema: {_choice.Theme.Name} ({_choice.Reason}). {_choice.Detail}");
        else if (!log && before != _choice.Theme.Id)
            Log.Info($"Tema cambiado desde el móvil: {_choice.Theme.Name} ({_choice.Reason}).");
        Publish();
    }

    private void Publish()
    {
        var c = _choice;
        _hub.SetSticky("tema", JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?>
        {
            ["t"] = "tema",
            ["id"] = c.Theme.Id,
            ["motivo"] = c.Reason,
            ["detalle"] = c.Detail,
            ["porque"] = WhyWire(c.Why),
            ["auto"] = c.Auto.Id,
            ["autoMotivo"] = c.AutoReason,
            ["autoDetalle"] = c.AutoDetail,
            ["autoPorque"] = WhyWire(c.AutoWhy),
            ["fijado"] = _carId.Length > 0 ? PinnedId() : null,
            ["coche"] = _carId,
            ["marca"] = c.Brand.Label,
            ["marcaFuente"] = c.Brand.Label is null ? null : c.Brand.Source,
            ["demo"] = _demo,
        }));
    }

    /// <summary>{"code":"car","car":"Supra MKIV","brand":"Toyota","from":"ui","carId":"…"}: el móvil lo traduce.</summary>
    internal static Dictionary<string, string> WhyWire(ThemeWhy why)
    {
        var d = new Dictionary<string, string> { ["code"] = why.Code };
        if (why.Car is not null) d["car"] = why.Car;
        if (why.Brand is not null) d["brand"] = why.Brand;
        if (why.From is not null) d["from"] = why.From;
        if (why.CarId is not null) d["carId"] = why.CarId;
        return d;
    }
}
