using SimDash.Mirror;

namespace SimDash.Tests;

public class MirrorTests
{
    [Fact]
    public void Region_maps_to_even_pixels_inside_the_screen()
    {
        var r = new Region(0.33, 0.0, 0.34, 0.13);
        var (x, y, w, h) = r.ToPixels(1920, 1080);
        Assert.Equal((634, 0, 652, 140), (x, y, w, h));
        Assert.True(x + w <= 1920 && y + h <= 1080);
    }

    [Fact]
    public void Region_is_clamped_to_the_screen_and_a_minimum_size()
    {
        var r = new Region(0.9, -0.2, 0.5, 0.0001).Clamped();
        Assert.Equal(0.5, r.X, 6);
        Assert.Equal(0, r.Y);
        Assert.Equal(Region.MinSize, r.H);

        var nan = new Region(double.NaN, 0.5, double.PositiveInfinity, 0.2).Clamped();
        Assert.Equal((0.0, 1.0), (nan.X, nan.W));

        var (_, _, w, h) = new Region(0.999, 0.999, 0.001, 0.001).ToPixels(1920, 1080);
        Assert.True(w >= 16 && h >= 16);
    }

    [Fact]
    public void Frames_carry_their_kind_in_the_first_byte()
    {
        var f = new MirrorFrame(MirrorFrame.Jpeg, [0xFF, 0xD8, 0xFF]);
        Assert.Equal([MirrorFrame.Jpeg, 0xFF, 0xD8, 0xFF], f.Wire);
    }

    private sealed class FakeSource : IMirrorSource
    {
        public List<MirrorSettings> Updates { get; } = [];
        public event Action<MirrorFrame>? FrameReady { add { } remove { } }
        public string? Status => "fake";
        public void Start(MirrorSettings s) => Updates.Add(s);
        public void Update(MirrorSettings s) => Updates.Add(s);
        public void Stop() { }
        public void Dispose() { }
    }

    [Fact]
    public void Saving_a_zone_from_the_phone_persists_it_and_leaves_calibration()
    {
        var path = Path.GetTempFileName();
        try
        {
            var cfg = new SimDashConfig();
            var svc = new MirrorService(new FakeSource(), cfg, path);

            Assert.True(svc.HandleCommand("""{"cmd":"calibrar"}"""u8));
            Assert.True(svc.Settings().FullScreen);

            Assert.True(svc.HandleCommand("""{"cmd":"zona","x":0.25,"y":0.05,"w":0.5,"h":0.2}"""u8));
            Assert.False(svc.Settings().FullScreen);
            Assert.Equal(new Region(0.25, 0.05, 0.5, 0.2), svc.Settings().Region);

            var saved = SimDashConfig.LoadOrCreate(path, out _);
            Assert.Equal(0.25, saved.Mirror.Region.X);
            Assert.Equal(0.2, saved.Mirror.Region.Height);
            Assert.NotEmpty(saved.Actions);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Bad_commands_are_ignored()
    {
        var cfg = new SimDashConfig();
        var svc = new MirrorService(new FakeSource(), cfg, Path.Combine(Path.GetTempPath(), "no-se-usa.json"));
        Assert.False(svc.HandleCommand("""{"cmd":"zona","x":0.1}"""u8));
        Assert.False(svc.HandleCommand("""{"cmd":"bailar"}"""u8));
        Assert.False(svc.HandleCommand("basura"u8));
        Assert.Equal(0.33, cfg.Mirror.Region.X);
    }
}
