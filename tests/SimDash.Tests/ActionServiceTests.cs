using System.Text;
using SimDash.Input;
using SimDash.Web;

namespace SimDash.Tests;

public class ActionServiceTests
{
    private sealed class Recorder : IKeySender
    {
        public List<string> Log { get; } = [];
        public void Send(IReadOnlyList<KeyStroke> strokes)
        {
            lock (Log) Log.AddRange(strokes.Select(s => s.Key.Name + (s.Up ? "↑" : "↓")));
        }
    }

    private static (ActionService Service, Recorder Keys) Create(params ActionConfig[] configs)
    {
        var (actions, errors) = ActionDef.FromConfig(configs);
        Assert.Empty(errors);
        var keys = new Recorder();
        return (new ActionService(actions, keys, null, tapMs: 20, holdMaxMs: 60_000), keys);
    }

    [Fact]
    public async Task Tap_presses_and_releases_the_whole_combo()
    {
        var (svc, keys) = Create(new ActionConfig("intermitente_izq", "Izq", "Alt+Left"));
        Assert.Equal(ActionService.Result.Ok, svc.Handle(1, "intermitente_izq", ActionPhase.Tap));
        await svc.DisposeAsync();
        Assert.Equal(["Alt↓", "Left↓", "Left↑", "Alt↑"], keys.Log);
    }

    [Fact]
    public async Task Tap_actions_ignore_down_up_pairs_except_the_press()
    {
        var (svc, keys) = Create(new ActionConfig("luces", "Luces", "L"));
        svc.Handle(1, "luces", ActionPhase.Down);
        svc.Handle(1, "luces", ActionPhase.Up);
        await svc.DisposeAsync();
        Assert.Equal(["L↓", "L↑"], keys.Log);
    }

    [Fact]
    public async Task Hold_keeps_the_key_down_until_released()
    {
        var (svc, keys) = Create(new ActionConfig("claxon", "Claxon", "H", ActionMode.Hold));
        svc.Handle(1, "claxon", ActionPhase.Down);
        svc.Handle(1, "claxon", ActionPhase.Down); // repetido: no vuelve a pulsar
        await Task.Delay(50);
        lock (keys.Log) Assert.Equal(["H↓"], keys.Log);
        svc.Handle(1, "claxon", ActionPhase.Up);
        svc.Handle(1, "claxon", ActionPhase.Up); // repetido: no vuelve a soltar
        await svc.DisposeAsync();
        Assert.Equal(["H↓", "H↑"], keys.Log);
    }

    [Fact]
    public async Task A_disconnected_phone_releases_what_it_was_holding()
    {
        var (svc, keys) = Create(new ActionConfig("claxon", "Claxon", "H", ActionMode.Hold));
        svc.Handle(7, "claxon", ActionPhase.Down);
        svc.ReleaseClient(7);
        await svc.DisposeAsync();
        Assert.Equal(["H↓", "H↑"], keys.Log);
    }

    [Fact]
    public async Task Stuck_holds_are_released_by_the_watchdog()
    {
        var (actions, _) = ActionDef.FromConfig([new ActionConfig("claxon", "Claxon", "H", ActionMode.Hold)]);
        var keys = new Recorder();
        var svc = new ActionService(actions, keys, null, tapMs: 20, holdMaxMs: 500);
        svc.Handle(1, "claxon", ActionPhase.Down);
        await Task.Delay(2300);
        lock (keys.Log) Assert.Equal(["H↓", "H↑"], keys.Log);
        await svc.DisposeAsync();
    }

    [Fact]
    public async Task Unknown_and_unbound_actions_are_reported()
    {
        var (svc, keys) = Create(new ActionConfig("vacia", "Vacía", ""));
        Assert.Equal(ActionService.Result.Unknown, svc.Handle(1, "nada", ActionPhase.Tap));
        Assert.Equal(ActionService.Result.NoBinding, svc.Handle(1, "vacia", ActionPhase.Tap));
        await svc.DisposeAsync();
        Assert.Empty(keys.Log);
    }

    [Fact]
    public void Config_errors_are_collected_per_action()
    {
        var (actions, errors) = ActionDef.FromConfig(
        [
            new ActionConfig("a", "A", "Ctrl+Banana"),
            new ActionConfig("a", "A otra vez", "L"),
            new ActionConfig("b", "B", "L") { PadButton = "Z9" },
        ]);
        Assert.Equal(3, errors.Count);
        Assert.Equal(["a", "b"], actions.Select(a => a.Id));
        Assert.Null(actions[0].Combo);
        Assert.Null(actions[1].PadButton);
    }

    [Fact]
    public async Task Phone_messages_trigger_actions_and_warn_about_unbound_ones()
    {
        var (svc, keys) = Create(new ActionConfig("luces", "Luces", "L"), new ActionConfig("vacia", "Vacía", ""));
        Assert.Null(ClientHub.HandleMessage("""{"t":"a","id":"luces","p":"tap"}"""u8, 1, svc));
        var warn = ClientHub.HandleMessage("""{"t":"a","id":"vacia","p":"tap"}"""u8, 1, svc);
        Assert.Contains("no tiene tecla", Encoding.UTF8.GetString(warn!));
        Assert.Null(ClientHub.HandleMessage("no es json"u8, 1, svc));
        Assert.Null(ClientHub.HandleMessage("""{"t":"otra","id":"luces"}"""u8, 1, svc));
        await svc.DisposeAsync();
        Assert.Equal(["L↓", "L↑"], keys.Log);
    }
}
