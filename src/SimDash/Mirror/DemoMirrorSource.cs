using System.Globalization;
using System.Text;

namespace SimDash.Mirror;

/// <summary>
/// Retrovisor de mentira para el modo demo: una autopista de noche vista hacia atrás, con un coche que
/// se acerca y se aleja. En modo «ajustar zona» enseña una pantalla de juego entera para probar la selección.
/// Manda SVG en vez de JPEG (no hace falta ningún codificador de imagen en Linux).
/// </summary>
public sealed class DemoMirrorSource : IMirrorSource
{
    private const int ScreenW = 1920, ScreenH = 1080;
    private readonly Lock _gate = new();
    private Timer? _timer;
    private MirrorSettings _settings;
    private double _t;

    public event Action<MirrorFrame>? FrameReady;
    public string? Status => $"demo {ScreenW}×{ScreenH}";

    public void Start(MirrorSettings settings)
    {
        lock (_gate)
        {
            _settings = settings;
            _timer ??= new Timer(_ => Tick(), null, 0, Timeout.Infinite);
        }
    }

    public void Update(MirrorSettings settings)
    {
        lock (_gate) _settings = settings;
    }

    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private void Tick()
    {
        MirrorSettings s;
        lock (_gate)
        {
            if (_timer is null) return;
            s = _settings;
            int fps = s.FullScreen ? 4 : s.Fps;
            _timer.Change(1000 / fps, Timeout.Infinite);
            _t += 1.0 / fps;
        }
        string svg = s.FullScreen ? FullScreen() : Mirror(s.Region);
        FrameReady?.Invoke(new MirrorFrame(MirrorFrame.Svg, Encoding.UTF8.GetBytes(svg)));
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Vista trasera: punto de fuga en el centro, líneas que se alejan, faros que se acercan.</summary>
    private string Mirror(Region r)
    {
        var (_, _, w, h) = r.ToPixels(ScreenW, ScreenH);
        double cx = w / 2.0, hy = h * 0.42;
        var sb = new StringBuilder(4096);
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{w}\" height=\"{h}\" viewBox=\"0 0 {w} {h}\">");
        sb.Append("<defs><linearGradient id=\"sky\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#0a1030\"/><stop offset=\"1\" stop-color=\"#2a2050\"/></linearGradient>");
        sb.Append("<radialGradient id=\"lamp\"><stop offset=\"0\" stop-color=\"#fff\"/><stop offset=\".25\" stop-color=\"#e8f0ff\"/><stop offset=\"1\" stop-color=\"#9cc0ff\" stop-opacity=\"0\"/></radialGradient></defs>");
        sb.Append($"<rect width=\"{w}\" height=\"{F(hy)}\" fill=\"url(#sky)\"/>");
        sb.Append($"<rect y=\"{F(hy)}\" width=\"{w}\" height=\"{F(h - hy)}\" fill=\"#121318\"/>");
        // Calzada en perspectiva.
        sb.Append($"<path d=\"M{F(cx - 6)} {F(hy)} L{F(cx + 6)} {F(hy)} L{F(w * 0.98)} {h} L{F(w * 0.02)} {h}Z\" fill=\"#24252c\"/>");
        // Líneas discontinuas: se van hacia el punto de fuga (nos alejamos de ellas).
        for (int lane = -1; lane <= 1; lane += 2)
        {
            for (int k = 0; k < 6; k++)
            {
                double z0 = ((k / 6.0) + _t * 0.9) % 1.0; // 0 = cerca, 1 = horizonte
                double z1 = Math.Min(1, z0 + 0.07);
                double y0 = h - (h - hy) * Math.Sqrt(z0), y1 = h - (h - hy) * Math.Sqrt(z1);
                double x0 = cx + lane * (w * 0.16) * (1 - Math.Sqrt(z0)), x1 = cx + lane * (w * 0.16) * (1 - Math.Sqrt(z1));
                sb.Append($"<line x1=\"{F(x0)}\" y1=\"{F(y0)}\" x2=\"{F(x1)}\" y2=\"{F(y1)}\" stroke=\"#c9c9b0\" stroke-width=\"{F(4 * (1 - z0) + 1)}\" opacity=\"{F(0.9 - z0 * 0.6)}\"/>");
            }
        }
        // Farolas a los lados.
        for (int k = 0; k < 5; k++)
        {
            double z = ((k / 5.0) + _t * 0.5) % 1.0;
            double y = hy - (hy * 0.8) * (1 - Math.Sqrt(z)) - 2;
            foreach (int side in new[] { -1, 1 })
            {
                double x = cx + side * (w * 0.55) * (1 - Math.Sqrt(z));
                sb.Append($"<circle cx=\"{F(x)}\" cy=\"{F(y)}\" r=\"{F(6 * (1 - z) + 1)}\" fill=\"#ffb35c\" opacity=\"{F(0.9 - z * 0.5)}\"/>");
            }
        }
        // Coche detrás: se acerca y se aleja, cambiando de carril.
        double d = 0.35 + 0.3 * Math.Sin(_t * 0.6);
        double lanePos = Math.Sin(_t * 0.25) * 0.11 * w;
        double carY = h - (h - hy) * Math.Sqrt(d);
        double scale = 1 - Math.Sqrt(d);
        double carX = cx + lanePos * scale;
        double sep = w * 0.06 * scale + 4;
        sb.Append($"<rect x=\"{F(carX - sep * 1.3)}\" y=\"{F(carY - sep * 0.9)}\" width=\"{F(sep * 2.6)}\" height=\"{F(sep * 1.2)}\" rx=\"{F(sep * 0.3)}\" fill=\"#0a0b10\"/>");
        foreach (int side in new[] { -1, 1 })
            sb.Append($"<circle cx=\"{F(carX + side * sep)}\" cy=\"{F(carY - sep * 0.35)}\" r=\"{F(sep * 0.9)}\" fill=\"url(#lamp)\"/>");
        sb.Append($"<text x=\"12\" y=\"{h - 10}\" font-family=\"sans-serif\" font-size=\"14\" fill=\"#fff\" opacity=\".35\">DEMO</text>");
        sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>Pantalla de juego entera (para elegir la zona): carretera, salpicadero y el retrovisor virtual arriba.</summary>
    private static string FullScreen()
    {
        var sb = new StringBuilder(4096);
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{ScreenW}\" height=\"{ScreenH}\" viewBox=\"0 0 {ScreenW} {ScreenH}\">");
        sb.Append("<defs><linearGradient id=\"sky\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#081028\"/><stop offset=\"1\" stop-color=\"#3a2a58\"/></linearGradient></defs>");
        sb.Append($"<rect width=\"{ScreenW}\" height=\"520\" fill=\"url(#sky)\"/><rect y=\"520\" width=\"{ScreenW}\" height=\"560\" fill=\"#15161b\"/>");
        sb.Append("<path d=\"M940 520 L980 520 L1700 1080 L220 1080Z\" fill=\"#26272e\"/>");
        sb.Append("<path d=\"M955 520 L840 1080 M965 520 L1080 1080\" stroke=\"#bdbda8\" stroke-width=\"6\" stroke-dasharray=\"40 50\"/>");
        sb.Append("<path d=\"M0 760 Q960 640 1920 760 L1920 1080 L0 1080Z\" fill=\"#0b0c10\"/>");
        sb.Append("<circle cx=\"960\" cy=\"930\" r=\"190\" fill=\"none\" stroke=\"#2b2d36\" stroke-width=\"34\"/>");
        sb.Append("<rect x=\"40\" y=\"40\" width=\"300\" height=\"120\" rx=\"10\" fill=\"#000\" opacity=\".45\"/><text x=\"60\" y=\"110\" font-family=\"sans-serif\" font-size=\"40\" fill=\"#fff\" opacity=\".7\">APP</text>");
        // El retrovisor virtual de AC está arriba en el centro: un rectángulo con una vista trasera simplificada.
        sb.Append("<g><rect x=\"640\" y=\"8\" width=\"640\" height=\"130\" rx=\"14\" fill=\"#1a1d30\" stroke=\"#000\" stroke-width=\"6\"/>");
        sb.Append("<path d=\"M940 60 L980 60 L1260 132 L660 132Z\" fill=\"#2a2b33\"/><circle cx=\"920\" cy=\"88\" r=\"12\" fill=\"#fff\"/><circle cx=\"980\" cy=\"88\" r=\"12\" fill=\"#fff\"/></g>");
        sb.Append("<text x=\"1880\" y=\"1050\" text-anchor=\"end\" font-family=\"sans-serif\" font-size=\"36\" fill=\"#fff\" opacity=\".35\">DEMO</text>");
        sb.Append("</svg>");
        return sb.ToString();
    }

    public void Dispose() => Stop();
}
