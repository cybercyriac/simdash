using System.Text;

namespace SimDash.Music;

/// <summary>Música de mentira para el modo demo: una lista que avanza sola y obedece a los botones.</summary>
public sealed class DemoMusicSource : IMusicSource
{
    private static readonly (string Title, string Artist, string Album, double Duration, string C1, string C2)[] Tracks =
    [
        ("Nightcall", "Kavinsky", "OutRun", 258, "#ff2d6f", "#3d1c7a"),
        ("Midnight City", "M83", "Hurry Up, We're Dreaming", 244, "#00e0ff", "#1b2a6b"),
        ("Tokyo Drift", "Teriyaki Boyz", "The Fast and the Furious: Tokyo Drift", 254, "#ffb020", "#7a1c1c"),
        ("Deja Vu", "Dave Rodgers", "Super Eurobeat Vol. 81", 263, "#2bff88", "#123d4a"),
    ];

    private readonly Lock _gate = new();
    private int _index;
    private bool _playing = true;
    private double _pos = 37;
    private DateTimeOffset _at = DateTimeOffset.UtcNow;
    private Timer? _timer;

    public event Action? Changed;

    public NowPlaying? Current
    {
        get
        {
            lock (_gate)
            {
                var t = Tracks[_index];
                return new NowPlaying(t.Title, t.Artist, t.Album, "Spotify", _playing, _pos, t.Duration, _at);
            }
        }
    }

    public Artwork? Artwork { get; private set; }

    public Task StartAsync(CancellationToken ct)
    {
        Artwork = Cover(_index);
        _timer = new Timer(_ => Tick(), null, 1000, 1000);
        return Task.CompletedTask;
    }

    private void Tick()
    {
        bool changed = false;
        lock (_gate)
        {
            if (!_playing) return;
            var now = DateTimeOffset.UtcNow;
            _pos += (now - _at).TotalSeconds;
            _at = now;
            if (_pos >= Tracks[_index].Duration) { Move(1); changed = true; }
        }
        if (changed) Changed?.Invoke();
    }

    private void Move(int delta)
    {
        _index = (_index + delta + Tracks.Length) % Tracks.Length;
        _pos = 0;
        _at = DateTimeOffset.UtcNow;
        Artwork = Cover(_index);
    }

    public Task<bool> CommandAsync(MusicCommand command)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (_playing) _pos += (now - _at).TotalSeconds;
            _at = now;
            switch (command)
            {
                case MusicCommand.Toggle: _playing = !_playing; break;
                case MusicCommand.Next: Move(1); break;
                case MusicCommand.Previous: if (_pos > 3) _pos = 0; else Move(-1); break;
                default: Log.Info($"🔊 {command}"); break;
            }
        }
        Changed?.Invoke();
        return Task.FromResult(true);
    }

    /// <summary>Carátula inventada: degradado y las iniciales del disco.</summary>
    private static Artwork Cover(int i)
    {
        var t = Tracks[i];
        string initials = string.Concat(t.Album.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));
        string svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 400">
              <defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="{t.C1}"/><stop offset="1" stop-color="{t.C2}"/></linearGradient></defs>
              <rect width="400" height="400" fill="url(#g)"/>
              <circle cx="300" cy="110" r="70" fill="#fff" opacity=".18"/>
              <path d="M0 300 L120 230 L220 280 L400 180 L400 400 L0 400Z" fill="#000" opacity=".25"/>
              <text x="36" y="350" font-family="sans-serif" font-weight="800" font-size="120" fill="#fff" opacity=".9">{initials}</text>
            </svg>
            """;
        return new Artwork(Encoding.UTF8.GetBytes(svg), "image/svg+xml");
    }

    public void Dispose() => _timer?.Dispose();
}
