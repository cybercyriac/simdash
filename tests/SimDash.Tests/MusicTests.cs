using System.Text.Json;
using SimDash.Input;
using SimDash.Music;
using SimDash.Web;

namespace SimDash.Tests;

public class MusicTests
{
    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("MSEdge", "Edge")]
    [InlineData("Chrome", "Chrome")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Reproductor multimedia")]
    [InlineData("C:\\Program Files\\foobar2000\\foobar2000.exe", "Foobar2000")]
    [InlineData(null, "")]
    public void App_names_are_readable(string? id, string expected) =>
        Assert.Equal(expected, MusicService.PrettyApp(id));

    [Fact]
    public void Position_is_extrapolated_while_playing_and_capped_at_the_end()
    {
        var playing = new NowPlaying("T", "A", "B", "Spotify", true, 10, 200, DateTimeOffset.UtcNow.AddSeconds(-5));
        var doc = JsonDocument.Parse(MusicService.Serialize(playing, null)).RootElement;
        Assert.Equal("music", doc.GetProperty("t").GetString());
        Assert.InRange(doc.GetProperty("pos").GetDouble(), 14.9, 15.5);
        Assert.Equal("", doc.GetProperty("art").GetString());

        var paused = playing with { Playing = false };
        Assert.Equal(10, JsonDocument.Parse(MusicService.Serialize(paused, null)).RootElement.GetProperty("pos").GetDouble());

        var overrun = playing with { PositionS = 199, At = DateTimeOffset.UtcNow.AddSeconds(-30) };
        Assert.Equal(200, JsonDocument.Parse(MusicService.Serialize(overrun, null)).RootElement.GetProperty("pos").GetDouble());
    }

    [Fact]
    public void Nothing_playing_is_reported_as_off()
    {
        var doc = JsonDocument.Parse(MusicService.Serialize(null, null)).RootElement;
        Assert.Equal(0, doc.GetProperty("on").GetInt32());
    }

    [Fact]
    public async Task Phone_music_commands_reach_the_source()
    {
        var (actions, _) = ActionDef.FromConfig([]);
        await using var svc = new ActionService(actions, new ConsoleKeySender(), null, 20, 1000);
        var got = new List<MusicCommand>();
        Task<bool> Handler(MusicCommand c) { got.Add(c); return Task.FromResult(true); }

        Assert.Null(ClientHub.HandleMessage("""{"t":"m","cmd":"toggle"}"""u8, 1, svc, Handler));
        Assert.Null(ClientHub.HandleMessage("""{"t":"m","cmd":"next"}"""u8, 1, svc, Handler));
        Assert.Null(ClientHub.HandleMessage("""{"t":"m","cmd":"volup"}"""u8, 1, svc, Handler));
        Assert.Null(ClientHub.HandleMessage("""{"t":"m","cmd":"bailar"}"""u8, 1, svc, Handler));
        Assert.NotNull(ClientHub.HandleMessage("""{"t":"m","cmd":"toggle"}"""u8, 1, svc, null));
        Assert.Equal([MusicCommand.Toggle, MusicCommand.Next, MusicCommand.VolumeUp], got);
    }

    [Fact]
    public async Task Demo_player_toggles_skips_and_has_artwork()
    {
        using var demo = new DemoMusicSource();
        await demo.StartAsync(CancellationToken.None);
        var first = demo.Current!;
        Assert.True(first.Playing);
        Assert.NotNull(demo.Artwork);

        await demo.CommandAsync(MusicCommand.Toggle);
        Assert.False(demo.Current!.Playing);
        string firstKey = demo.Artwork!.Key;
        await demo.CommandAsync(MusicCommand.Next);
        Assert.NotEqual(first.Title, demo.Current!.Title);
        Assert.Equal(0, demo.Current.PositionS);
        Assert.NotEqual(firstKey, demo.Artwork!.Key);
    }
}
