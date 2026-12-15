using System.Threading.Channels;
using SimDash.Telemetry;

namespace SimDash.Input;

public enum ActionPhase { Tap, Down, Up }

/// <summary>Una acción de simdash.json ya validada.</summary>
/// <param name="Group">Zona de la botonera (<see cref="SimDashConfig.GroupOf"/>).</param>
/// <param name="Big">Botón grande en los layouts de volante (<see cref="SimDashConfig.IsBig"/>).</param>
public sealed record ActionDef(string Id, string Name, ActionMode Mode, KeyCombo? Combo, string? PadButton, bool Visible, string? Note,
    string Group = SimDashConfig.CustomGroup, bool Big = false)
{
    /// <param name="byPosition">Teclas por posición en un teclado US (<see cref="KeyCombo.AtUsPositions"/>): la botonera de Forza.</param>
    public static (List<ActionDef> Actions, List<string> Errors) FromConfig(IEnumerable<ActionConfig> configs, bool byPosition = false)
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
                try
                {
                    combo = KeyCombo.Parse(c.Keys);
                    if (byPosition) combo = combo.AtUsPositions();
                }
                catch (FormatException e) { errors.Add($"Acción «{c.Id}»: {e.Message}"); }
            }
            string? pad = string.IsNullOrWhiteSpace(c.PadButton) ? null : c.PadButton.Trim();
            if (pad is not null && !PadButtons.Aliases.ContainsKey(pad))
            {
                errors.Add($"Acción «{c.Id}»: botón de mando desconocido «{pad}».");
                pad = null;
            }
            list.Add(new ActionDef(c.Id, string.IsNullOrWhiteSpace(c.Name) ? c.Id : c.Name, c.Mode, combo, pad, c.Visible, c.Note,
                SimDashConfig.GroupOf(c.Id, c.Group), SimDashConfig.IsBig(c.Id, c.Size)));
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
    private readonly ActionList _ac;
    private readonly ActionList _forza;
    private volatile ActionList _active;
    private readonly IKeySender _keys;
    private readonly IVirtualPad? _pad;
    private readonly int _tapMs;
    private readonly TimeSpan _holdMax;
    private readonly Action<string, ActionPhase>? _observer;
    private readonly Channel<(ActionDef Action, ActionPhase Phase)> _queue = Channel.CreateUnbounded<(ActionDef, ActionPhase)>(new() { SingleReader = true });
    // Lo que está apretado guarda su acción: si el juego cambia con el dedo puesto, se suelta la tecla que se pulsó.
    private readonly Dictionary<(int Client, string Id), (DateTime Since, ActionDef Action)> _held = new();
    private readonly Lock _heldGate = new();
    private readonly Task _worker;
    private readonly Timer _watchdog;

    private sealed class ActionList(IReadOnlyList<ActionDef> actions, Game game)
    {
        public readonly IReadOnlyList<ActionDef> Actions = actions;
        public readonly Game Game = game;
        public readonly Dictionary<string, ActionDef> ById = actions.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>La botonera del juego activo (la que se manda al móvil y la que atiende sus botones).</summary>
    public IReadOnlyList<ActionDef> Actions => _active.Actions;

    /// <summary>El juego cuya botonera está activa.</summary>
    public Game Game => _active.Game;

    /// <summary>Una sola botonera (la de AC): para los tests y para quien no lee Forza.</summary>
    public ActionService(IReadOnlyList<ActionDef> actions, IKeySender keys, IVirtualPad? pad, int tapMs, int holdMaxMs, Action<string, ActionPhase>? observer = null)
        : this(actions, [], Game.Ac, keys, pad, tapMs, holdMaxMs, observer) { }

    /// <param name="startGame">La botonera con la que se empieza, antes de saber qué juego hay (Forza si se espera solo a Forza).</param>
    public ActionService(IReadOnlyList<ActionDef> acActions, IReadOnlyList<ActionDef> forzaActions, Game startGame, IKeySender keys, IVirtualPad? pad,
        int tapMs, int holdMaxMs, Action<string, ActionPhase>? observer = null)
    {
        _ac = new ActionList(acActions, Game.Ac);
        _forza = new ActionList(forzaActions, Game.Forza);
        _active = startGame == Game.Forza ? _forza : _ac;
        _keys = keys;
        _pad = pad;
        _tapMs = Math.Clamp(tapMs, 20, 1000);
        _holdMax = TimeSpan.FromMilliseconds(Math.Max(500, holdMaxMs));
        _observer = observer;
        _worker = Task.Run(RunAsync);
        _watchdog = new Timer(_ => ReleaseExpired(), null, 1000, 1000);
    }

    /// <summary>
    /// Cambia a la botonera de ese juego. Devuelve true si ha cambiado (hay que mandar la nueva al móvil). Lo que
    /// siguiera apretado de la otra se suelta al levantar el dedo, como siempre.
    /// </summary>
    public bool SetGame(Game game)
    {
        var next = game == Game.Forza ? _forza : _ac;
        if (ReferenceEquals(next, _active)) return false;
        _active = next;
        return true;
    }

    public enum Result { Ok, Unknown, NoBinding }

    public Result Handle(int client, string id, ActionPhase phase)
    {
        ActionDef? action;
        if (phase == ActionPhase.Up)
        {
            // Soltar: la acción que se apretó, aunque desde entonces haya cambiado la botonera.
            if (_active.ById.TryGetValue(id, out var known)) id = known.Id;
            lock (_heldGate)
            {
                if (_held.Remove((client, id), out var held)) action = held.Action;
                else if (_active.ById.ContainsKey(id)) return Result.Ok;
                else return Unknown(id, phase);
            }
        }
        else
        {
            if (!_active.ById.TryGetValue(id, out action)) return Unknown(id, phase);

            // Una acción de «pulsar» siempre es un toque; una de «mantener» usa down/up (y un tap suelto es un toque).
            if (action.Mode == ActionMode.Tap) phase = ActionPhase.Tap;
            if (phase == ActionPhase.Down)
            {
                lock (_heldGate)
                    if (!_held.TryAdd((client, action.Id), (DateTime.UtcNow, action))) return Result.Ok;
            }
        }

        _observer?.Invoke(action.Id, phase);
        if (action.Combo is null && UsablePad(action) is null)
        {
            if (phase != ActionPhase.Up) Log.File($"Botón «{action.Id}» [{GameLabel}] {PhaseLabel(phase)}: sin tecla en simdash.json.", FileLogLevel.Warn);
            return Result.NoBinding;
        }
        Log.File($"Botón «{action.Id}» [{GameLabel}] {PhaseLabel(phase)}: {Binding(action)}.");
        _queue.Writer.TryWrite((action, phase));
        return Result.Ok;
    }

    private Result Unknown(string id, ActionPhase phase)
    {
        Log.File($"Botón «{Log.Safe(id)}» [{GameLabel}] {PhaseLabel(phase)}: no existe en esta botonera.", FileLogLevel.Warn);
        return Result.Unknown;
    }

    private string GameLabel => _active.Game == Game.Forza ? "Forza" : "AC";

    private static string PhaseLabel(ActionPhase phase) => phase switch
    {
        ActionPhase.Down => "apretado",
        ActionPhase.Up => "soltado",
        _ => "toque",
    };

    private string Binding(ActionDef a) => UsablePad(a) is { } button ? $"mando {button}" : a.Combo is { } c ? c.Key.Physical ? $"{c} (posición US)" : c.ToString() : "";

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
        lock (_heldGate) expired = _held.Where(kv => now - kv.Value.Since > _holdMax).Select(kv => kv.Key).ToList();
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
                    try
                    {
                        if (phase != ActionPhase.Up) _keys.Send(combo.Press());
                        if (phase == ActionPhase.Tap) await Task.Delay(_tapMs);
                    }
                    finally
                    {
                        // Aunque la pulsación falle a medias, se suelta: que no se quede un Alt apretado.
                        if (phase != ActionPhase.Down) _keys.Send(combo.Release());
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error($"Error ejecutando «{action.Id}» ({Binding(action)}): {e.Message}");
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
