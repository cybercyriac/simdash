using System.Threading.Channels;

namespace SimDash.Input;

public enum ActionPhase { Tap, Down, Up }

/// <summary>Una acción de simdash.json ya validada.</summary>
public sealed record ActionDef(string Id, string Name, ActionMode Mode, KeyCombo? Combo, string? PadButton, bool Visible, string? Note)
{
    public static (List<ActionDef> Actions, List<string> Errors) FromConfig(IEnumerable<ActionConfig> configs)
    {
        var list = new List<ActionDef>();
        var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in configs)
        {
            if (string.IsNullOrWhiteSpace(c.Id)) { errors.Add($"Hay una acción sin \"id\" ({c.Name})."); continue; }
            if (!seen.Add(c.Id)) { errors.Add($"La acción «{c.Id}» está repetida."); continue; }
            KeyCombo? combo = null;
            if (!string.IsNullOrWhiteSpace(c.Keys))
            {
                try { combo = KeyCombo.Parse(c.Keys); }
                catch (FormatException e) { errors.Add($"Acción «{c.Id}»: {e.Message}"); }
            }
            string? pad = string.IsNullOrWhiteSpace(c.PadButton) ? null : c.PadButton.Trim();
            if (pad is not null && !PadButtons.Aliases.ContainsKey(pad))
            {
                errors.Add($"Acción «{c.Id}»: botón de mando desconocido «{pad}».");
                pad = null;
            }
            list.Add(new ActionDef(c.Id, string.IsNullOrWhiteSpace(c.Name) ? c.Id : c.Name, c.Mode, combo, pad, c.Visible, c.Note));
        }
        return (list, errors);
    }
}

/// <summary>
/// Ejecuta las acciones que llegan del móvil. Todas las pulsaciones pasan por una sola cola, en orden,
/// para que dos botones seguidos no mezclen sus modificadores (Alt de uno con Ctrl de otro).
/// Las acciones de «mantener» se sueltan al levantar el dedo, al desconectarse el móvil o, como
/// seguro, pasados <see cref="SimDashConfig.HoldMaxMs"/>.
/// </summary>
public sealed class ActionService : IAsyncDisposable
{
    private readonly Dictionary<string, ActionDef> _byId;
    private readonly IKeySender _keys;
    private readonly IVirtualPad? _pad;
    private readonly int _tapMs;
    private readonly TimeSpan _holdMax;
    private readonly Action<string, ActionPhase>? _observer;
    private readonly Channel<(ActionDef Action, ActionPhase Phase)> _queue = Channel.CreateUnbounded<(ActionDef, ActionPhase)>(new() { SingleReader = true });
    private readonly Dictionary<(int Client, string Id), DateTime> _held = new();
    private readonly Lock _heldGate = new();
    private readonly Task _worker;
    private readonly Timer _watchdog;

    public IReadOnlyList<ActionDef> Actions { get; }

    public ActionService(IReadOnlyList<ActionDef> actions, IKeySender keys, IVirtualPad? pad, int tapMs, int holdMaxMs, Action<string, ActionPhase>? observer = null)
    {
        Actions = actions;
        _byId = actions.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        _keys = keys;
        _pad = pad;
        _tapMs = Math.Clamp(tapMs, 20, 1000);
        _holdMax = TimeSpan.FromMilliseconds(Math.Max(500, holdMaxMs));
        _observer = observer;
        _worker = Task.Run(RunAsync);
        _watchdog = new Timer(_ => ReleaseExpired(), null, 1000, 1000);
    }

    public enum Result { Ok, Unknown, NoBinding }

    public Result Handle(int client, string id, ActionPhase phase)
    {
        if (!_byId.TryGetValue(id, out var action)) return Result.Unknown;

        // Una acción de «pulsar» siempre es un toque; una de «mantener» usa down/up (y un tap suelto es un toque).
        if (action.Mode == ActionMode.Tap && phase == ActionPhase.Up) return Result.Ok;
        if (action.Mode == ActionMode.Tap) phase = ActionPhase.Tap;

        lock (_heldGate)
        {
            var key = (client, action.Id);
            if (phase == ActionPhase.Down && !_held.TryAdd(key, DateTime.UtcNow)) return Result.Ok;
            if (phase == ActionPhase.Up && !_held.Remove(key)) return Result.Ok;
        }

        _observer?.Invoke(action.Id, phase);
        if (action.Combo is null && UsablePad(action) is null) return Result.NoBinding;
        _queue.Writer.TryWrite((action, phase));
        return Result.Ok;
    }

    /// <summary>Suelta todo lo que tenga apretado un móvil que se ha desconectado.</summary>
    public void ReleaseClient(int client)
    {
        List<string> ids;
        lock (_heldGate) ids = _held.Keys.Where(k => k.Client == client).Select(k => k.Id).ToList();
        foreach (var id in ids) Handle(client, id, ActionPhase.Up);
    }

    private void ReleaseExpired()
    {
        List<(int Client, string Id)> expired;
        var now = DateTime.UtcNow;
        lock (_heldGate) expired = _held.Where(kv => now - kv.Value > _holdMax).Select(kv => kv.Key).ToList();
        foreach (var (client, id) in expired)
        {
            Log.Warn($"«{id}» llevaba demasiado tiempo pulsado: se suelta.");
            Handle(client, id, ActionPhase.Up);
        }
    }

    private string? UsablePad(ActionDef a) => _pad is not null ? a.PadButton : null;

    private async Task RunAsync()
    {
        await foreach (var (action, phase) in _queue.Reader.ReadAllAsync())
        {
            try
            {
                if (UsablePad(action) is { } button)
                {
                    if (phase != ActionPhase.Up) _pad!.Set(button, true);
                    if (phase == ActionPhase.Tap) await Task.Delay(_tapMs);
                    if (phase != ActionPhase.Down) _pad!.Set(button, false);
                }
                else if (action.Combo is { } combo)
                {
                    if (phase != ActionPhase.Up) _keys.Send(combo.Press());
                    if (phase == ActionPhase.Tap) await Task.Delay(_tapMs);
                    if (phase != ActionPhase.Down) _keys.Send(combo.Release());
                }
            }
            catch (Exception e)
            {
                Log.Error($"Error ejecutando «{action.Id}»: {e.Message}");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _watchdog.DisposeAsync();
        List<(int Client, string Id)> held;
        lock (_heldGate) held = _held.Keys.ToList();
        foreach (var (client, id) in held) Handle(client, id, ActionPhase.Up);
        _queue.Writer.TryComplete();
        await _worker;
        _pad?.Dispose();
    }
}
