namespace SimDash.Obs;

/// <summary>OBS de mentira para el modo demo: obedece a los botones y avisa como el de verdad.</summary>
public sealed class DemoObsSource : IObsSource
{
    private readonly Lock _gate = new();
    private ObsState _state = new()
    {
        Link = ObsLink.Connected,
        ObsVersion = "31.0.2",
        ReplayAvailable = true,
        ReplayActive = true,
        ReplaySeconds = 30,
        Scenes = ["No Hesi", "No Hesi + cámara", "Pausa"],
        Scene = "No Hesi",
        Mic = "Mic/Aux",
        Recording = true,
        RecordMs = 83_000,
        RecordAt = DateTimeOffset.UtcNow,
    };
    private int _clips;

    public event Action? Changed;
    public event Action<ObsNotice>? Notice;

    public ObsState State { get { lock (_gate) return _state; } }

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    private void Update(Func<ObsState, ObsState> change)
    {
        lock (_gate) _state = change(_state);
        Changed?.Invoke();
    }

    public async Task<ObsReply> CommandAsync(string? command, string? arg)
    {
        var st = State;
        var now = DateTimeOffset.UtcNow;
        switch (command)
        {
            case "clip":
                if (!st.ReplayActive) return ObsClient.ReplayIsOff;
                await Task.Delay(400); // lo que tarda OBS en escribir el fichero
                Notice?.Invoke(new ObsNotice("clipSaved", $"Replay {DateTime.Now:yyyy-MM-dd HH-mm-ss} (demo {++_clips}).mkv"));
                return ObsReply.Done;
            case "grabar":
                bool recording = !st.Recording;
                Update(s => s with { Recording = recording, RecordPaused = false, RecordMs = 0, RecordAt = now });
                if (!recording) Notice?.Invoke(new ObsNotice("recSaved", $"{DateTime.Now:yyyy-MM-dd HH-mm-ss} (demo).mkv"));
                return ObsReply.Done;
            case "replay":
                Update(s => s with { ReplayActive = !s.ReplayActive });
                return ObsReply.Done;
            case "replay_on":
                Update(s => s with { ReplayActive = true });
                return ObsClient.ReplayOn;
            case "escena":
                if (arg is null || !st.Scenes.Contains(arg)) return ObsClient.NoScene(arg);
                Update(s => s with { Scene = arg });
                return ObsReply.Done;
            case "micro":
                Update(s => s with { MicMuted = !s.MicMuted });
                return ObsReply.Done;
            default:
                return ObsClient.Unknown(command);
        }
    }

    public void Dispose() { }
}
