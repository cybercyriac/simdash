using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using SimDash.Web;

namespace SimDash.Music;

public enum MusicCommand { Toggle, Next, Previous, VolumeUp, VolumeDown, Mute }

/// <summary>Lo que suena ahora. <see cref="PositionS"/> es la posición en el momento de <see cref="At"/>.</summary>
public sealed record NowPlaying(string Title, string Artist, string Album, string App, bool Playing, double PositionS, double DurationS, DateTimeOffset At);

public sealed record Artwork(byte[] Data, string ContentType)
{
    public string Key { get; } = Convert.ToHexString(SHA1.HashData(Data))[..12];
}

public interface IMusicSource : IDisposable
{
    /// <summary>Algo ha cambiado (canción, play/pausa, posición, carátula).</summary>
    event Action? Changed;
    NowPlaying? Current { get; }
    Artwork? Artwork { get; }
    Task StartAsync(CancellationToken ct);
    Task<bool> CommandAsync(MusicCommand command);
}

public static class MusicCommands
{
    public static MusicCommand? Parse(string? s) => s switch
    {
        "toggle" => MusicCommand.Toggle,
        "next" => MusicCommand.Next,
        "prev" => MusicCommand.Previous,
        "volup" => MusicCommand.VolumeUp,
        "voldown" => MusicCommand.VolumeDown,
        "mute" => MusicCommand.Mute,
        _ => null,
    };
}

/// <summary>Publica «lo que suena» a los móviles: al cambiar y, para corregir la deriva, cada pocos segundos.</summary>
public sealed class MusicService(IMusicSource source, ClientHub hub) : BackgroundService
{
    private readonly SemaphoreSlim _changed = new(0, 1);
    private string _lastLogged = "";

    public IMusicSource Source => source;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        source.Changed += Signal;
        try
        {
            await source.StartAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Warn($"Música no disponible: {e.Message}");
            hub.SetSticky("music", Serialize(null, null));
            return;
        }

        while (!ct.IsCancellationRequested)
        {
            // Espera a un cambio o, como mucho, 5 s.
            try { await _changed.WaitAsync(TimeSpan.FromSeconds(5), ct); }
            catch (OperationCanceledException) { break; }
            var now = source.Current;
            hub.SetSticky("music", Serialize(now, source.Artwork));
            string line = now is null ? "" : $"{now.Artist} — {now.Title}";
            if (line != _lastLogged && line.Length > 0) Log.ConsoleOnly($"♪  {line} ({now!.App})"); // lo que escuchas no va al log
            _lastLogged = line;
        }
    }

    private void Signal()
    {
        if (_changed.CurrentCount == 0) _changed.Release();
    }

    public static byte[] Serialize(NowPlaying? m, Artwork? art)
    {
        var buffer = new ArrayBufferWriter<byte>(512);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "music");
            w.WriteNumber("on", m is null ? 0 : 1);
            if (m is not null)
            {
                double pos = m.PositionS;
                if (m.Playing) pos += (DateTimeOffset.UtcNow - m.At).TotalSeconds;
                if (m.DurationS > 0) pos = Math.Min(pos, m.DurationS);
                w.WriteString("title", m.Title);
                w.WriteString("artist", m.Artist);
                w.WriteString("album", m.Album);
                w.WriteString("app", m.App);
                w.WriteNumber("playing", m.Playing ? 1 : 0);
                w.WriteNumber("pos", Math.Round(Math.Max(0, pos), 1));
                w.WriteNumber("dur", Math.Round(m.DurationS, 1));
                w.WriteString("art", art?.Key ?? "");
            }
            w.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>"Spotify.exe" → "Spotify"; "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify" → "Spotify"; "MSEdge" → "Edge".</summary>
    /// <summary>
    /// Lo que suena a partir de lo que dé Windows, que puede faltar a trozos: una app que se registra sin propiedades,
    /// sin estado de reproducción o sin línea de tiempo (null) no debe tumbar el repaso. Sin línea de tiempo, 0 s.
    /// </summary>
    public static NowPlaying Snapshot(string? title, string? artist, string? albumArtist, string? album, string? appId, bool playing,
        TimeSpan? start, TimeSpan? end, TimeSpan? position, DateTimeOffset? updated, DateTimeOffset now)
    {
        var from = start ?? TimeSpan.Zero;
        double duration = end is { } e ? (e - from).TotalSeconds : 0;
        double pos = position is { } p ? (p - from).TotalSeconds : 0;
        var at = updated is { Year: >= 2000 } u ? u : now;
        return new NowPlaying(title ?? "", string.IsNullOrEmpty(artist) ? albumArtist ?? "" : artist, album ?? "", PrettyApp(appId), playing,
            double.IsFinite(pos) ? Math.Max(0, pos) : 0, double.IsFinite(duration) ? Math.Max(0, duration) : 0, at);
    }

    public static string PrettyApp(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "";
        string s = id;
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s[(bang + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        int slash = s.LastIndexOfAny(['\\', '/']);
        if (slash >= 0) s = s[(slash + 1)..];
        return s.ToLowerInvariant() switch
        {
            "msedge" => "Edge",
            "chrome" => "Chrome",
            "firefox" => "Firefox",
            "app" => "Spotify",
            "zunemusic" or "microsoft.zunemusic" => "Reproductor multimedia",
            _ => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s,
        };
    }
}
