#if WINDOWS
using System.Runtime.InteropServices;
using Windows.Media.Control;
using Windows.Storage.Streams;
using SimDash.Input;

namespace SimDash.Music;

/// <summary>
/// «Lo que suena» en Windows: la misma información que el control multimedia de la barra de tareas
/// (GlobalSystemMediaTransportControlsSessionManager). Vale para Spotify, YouTube en el navegador,
/// el reproductor de Windows… Solo lee y manda play/pausa/siguiente/anterior.
/// </summary>
public sealed class WindowsMusicSource : IMusicSource
{
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private string _artFor = "";
    private Timer? _timer;

    public event Action? Changed;
    public NowPlaying? Current { get; private set; }
    public Artwork? Artwork { get; private set; }

    public async Task StartAsync(CancellationToken ct)
    {
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.CurrentSessionChanged += (_, _) => Attach(_manager.GetCurrentSession());
        _manager.SessionsChanged += (_, _) => Attach(_manager.GetCurrentSession());
        Attach(_manager.GetCurrentSession());
        // Algunas apps no avisan de la posición: repaso periódico.
        _timer = new Timer(_ => _ = RefreshAsync(), null, 2000, 2000);
    }

    private void Attach(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(session, _session)) return;
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnMedia;
            _session.PlaybackInfoChanged -= OnPlayback;
            _session.TimelinePropertiesChanged -= OnTimeline;
        }
        _session = session;
        if (session is not null)
        {
            session.MediaPropertiesChanged += OnMedia;
            session.PlaybackInfoChanged += OnPlayback;
            session.TimelinePropertiesChanged += OnTimeline;
        }
        _ = RefreshAsync();
    }

    private void OnMedia(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => _ = RefreshAsync();
    private void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => _ = RefreshAsync();
    private void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        if (!await _refresh.WaitAsync(0)) return; // ya hay uno en marcha
        try
        {
            var s = _session;
            if (s is null)
            {
                if (Current is not null) { Current = null; Artwork = null; _artFor = ""; Changed?.Invoke(); }
                return;
            }

            var props = await s.TryGetMediaPropertiesAsync();
            var playback = s.GetPlaybackInfo();
            var timeline = s.GetTimelineProperties();
            bool playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            double duration = (timeline.EndTime - timeline.StartTime).TotalSeconds;
            double position = (timeline.Position - timeline.StartTime).TotalSeconds;
            var at = timeline.LastUpdatedTime;
            if (at.Year < 2000) at = DateTimeOffset.UtcNow;

            var next = new NowPlaying(props?.Title ?? "", props?.Artist ?? props?.AlbumArtist ?? "", props?.AlbumTitle ?? "",
                MusicService.PrettyApp(s.SourceAppUserModelId), playing, Math.Max(0, position), Math.Max(0, duration), at);

            string artKey = next.Artist + "\n" + next.Title + "\n" + next.Album;
            if (artKey != _artFor)
            {
                _artFor = artKey;
                Artwork = props?.Thumbnail is { } thumb ? await ReadThumbnailAsync(thumb) : null;
            }

            bool changed = Current is null || Current.Title != next.Title || Current.Artist != next.Artist || Current.Playing != next.Playing
                || Math.Abs(Current.DurationS - next.DurationS) > 0.5 || Current.At != next.At || Current.App != next.App;
            Current = next;
            if (changed) Changed?.Invoke();
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or ObjectDisposedException)
        {
            // La app de música se ha cerrado a mitad de consulta: en el siguiente repaso se arregla.
        }
        finally
        {
            _refresh.Release();
        }
    }

    private static async Task<Artwork?> ReadThumbnailAsync(IRandomAccessStreamReference reference)
    {
        try
        {
            using var stream = await reference.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > 8_000_000) return null;
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[stream.Size];
            reader.ReadBytes(bytes);
            string type = stream.ContentType;
            if (string.IsNullOrEmpty(type) || type == "application/octet-stream")
                type = bytes.Length > 3 && bytes[0] == 0x89 && bytes[1] == (byte)'P' ? "image/png" : "image/jpeg";
            return new Artwork(bytes, type);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<bool> CommandAsync(MusicCommand command)
    {
        switch (command)
        {
            // El volumen es el de Windows: teclas multimedia, que no dependen de la ventana activa.
            case MusicCommand.VolumeUp: MediaKeys.Send(0xAF); return true;
            case MusicCommand.VolumeDown: MediaKeys.Send(0xAE); return true;
            case MusicCommand.Mute: MediaKeys.Send(0xAD); return true;
        }

        var s = _session;
        if (s is null)
        {
            // Sin sesión (nada abierto o una app que no se registra): tecla multimedia de toda la vida.
            MediaKeys.Send(command switch { MusicCommand.Next => 0xB0, MusicCommand.Previous => 0xB1, _ => 0xB3 });
            return true;
        }
        bool ok = command switch
        {
            MusicCommand.Toggle => await s.TryTogglePlayPauseAsync(),
            MusicCommand.Next => await s.TrySkipNextAsync(),
            MusicCommand.Previous => await s.TrySkipPreviousAsync(),
            _ => false,
        };
        await RefreshAsync();
        return ok;
    }

    public void Dispose() => _timer?.Dispose();
}

/// <summary>Teclas multimedia (volumen, play/pausa…) por VK: Windows las atiende vaya a la ventana que vaya.</summary>
internal static class MediaKeys
{
    public static void Send(ushort vk)
    {
        var inputs = new NativeInput[2];
        for (int i = 0; i < 2; i++)
        {
            inputs[i] = new NativeInput
            {
                Type = NativeInput.Keyboard,
                U = new InputUnion { Keyboard = new KeybdInput { Vk = vk, Flags = KeybdInput.ExtendedKey | (i == 1 ? KeybdInput.KeyUp : 0), ExtraInfo = KeyInputBuilder.Signature } },
            };
        }
        SendInput(2, inputs, Marshal.SizeOf<NativeInput>());
    }

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint nInputs, NativeInput[] pInputs, int cbSize);
}
#endif
