namespace SimDash.Input;

/// <summary>Mando virtual opcional: las acciones con "boton" pulsan un botón en vez de una tecla.</summary>
public interface IVirtualPad : IDisposable
{
    bool IsKnownButton(string button);
    void Set(string button, bool pressed);
}

public static class PadButtons
{
    /// <summary>Nombres aceptados en simdash.json → nombre canónico.</summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = "A", ["B"] = "B", ["X"] = "X", ["Y"] = "Y",
        ["LB"] = "LB", ["RB"] = "RB", ["Back"] = "Back", ["Select"] = "Back", ["Start"] = "Start",
        ["LS"] = "LS", ["RS"] = "RS", ["Guide"] = "Guide",
        ["Arriba"] = "Up", ["Up"] = "Up", ["Abajo"] = "Down", ["Down"] = "Down",
        ["Izquierda"] = "Left", ["Left"] = "Left", ["Derecha"] = "Right", ["Right"] = "Right",
    };
}

#if WINDOWS
/// <summary>Mando de Xbox 360 virtual con ViGEmBus (tiene que estar instalado).</summary>
public sealed class VigemPad : IVirtualPad
{
    private readonly Nefarius.ViGEm.Client.ViGEmClient _client;
    private readonly Nefarius.ViGEm.Client.Targets.IXbox360Controller _pad;

    private VigemPad(Nefarius.ViGEm.Client.ViGEmClient client, Nefarius.ViGEm.Client.Targets.IXbox360Controller pad)
    {
        _client = client;
        _pad = pad;
    }

    public static VigemPad? TryCreate()
    {
        try
        {
            var client = new Nefarius.ViGEm.Client.ViGEmClient();
            var pad = client.CreateXbox360Controller();
            pad.Connect();
            return new VigemPad(client, pad);
        }
        catch (Exception e)
        {
            Log.Warn($"Mando virtual desactivado: no se encontró ViGEmBus ({e.GetType().Name}). Instálalo o pon \"mandoVirtual\": {{ \"activo\": false }}.");
            return null;
        }
    }

    public bool IsKnownButton(string button) => PadButtons.Aliases.ContainsKey(button);

    public void Set(string button, bool pressed)
    {
        if (!PadButtons.Aliases.TryGetValue(button, out var name)) return;
        Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button b = name switch
        {
            "A" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.A,
            "B" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.B,
            "X" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.X,
            "Y" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Y,
            "LB" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.LeftShoulder,
            "RB" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.RightShoulder,
            "Back" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Back,
            "Start" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Start,
            "LS" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.LeftThumb,
            "RS" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.RightThumb,
            "Guide" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Guide,
            "Up" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Up,
            "Down" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Down,
            "Left" => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Left,
            _ => Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360Button.Right,
        };
        _pad.SetButtonState(b, pressed);
    }

    public void Dispose()
    {
        try { _pad.Disconnect(); } catch { /* el bus ya no está */ }
        _client.Dispose();
    }
}
#endif
