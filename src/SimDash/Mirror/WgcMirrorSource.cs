#if WINDOWS
using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace SimDash.Mirror;

/// <summary>
/// Captura una zona de la pantalla con Windows Graphics Capture (lo mismo que usa OBS o la Recortes):
/// la GPU copia solo el trozo que interesa a una textura que se lee desde la CPU, se pasa a JPEG con el
/// codificador de Windows y se manda al móvil. Solo lee la imagen que ya está en pantalla; no toca AC.
/// </summary>
public sealed class WgcMirrorSource : IMirrorSource
{
    private static readonly Guid Texture2DIid = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private readonly Lock _gate = new();
    private MirrorSettings _settings;
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private IDirect3DDevice? _rtDevice;
    private GraphicsCaptureItem? _item;
    private Direct3D11CaptureFramePool? _pool;
    private GraphicsCaptureSession? _session;
    private SizeInt32 _poolSize;
    private ID3D11Texture2D? _staging;
    private int _stagingW, _stagingH;
    private byte[] _pixels = [];
    private long _lastFrame;
    private int _encoding;
    private bool _warnedBlack;

    public event Action<MirrorFrame>? FrameReady;
    public string? Status { get; private set; }

    public void Start(MirrorSettings settings)
    {
        lock (_gate)
        {
            _settings = settings;
            if (_session is not null) return;
            try
            {
                if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("este Windows no tiene Windows Graphics Capture (hace falta Windows 10 2004 o posterior)");
                EnsureDevice();
                IntPtr monitor = PickMonitor(settings.Monitor);
                _item = CaptureInterop.CreateItemForMonitor(monitor);
                _poolSize = _item.Size;
                _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_rtDevice!, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _poolSize);
                _pool.FrameArrived += OnFrameArrived;
                _session = _pool.CreateCaptureSession(_item);
                _session.IsCursorCaptureEnabled = false;
                TryHideBorder(_session);
                _session.StartCapture();
                Status = $"{_poolSize.Width}×{_poolSize.Height}";
                Log.Ok($"Retrovisor: capturando la pantalla {Status} a {settings.Fps} fps.");
            }
            catch (Exception e)
            {
                Status = "Error: " + e.Message;
                Log.Error($"Retrovisor: no se pudo empezar a capturar: {e.Message}");
                StopLocked();
            }
        }
    }

    public void Update(MirrorSettings settings)
    {
        lock (_gate) _settings = settings;
    }

    public void Stop()
    {
        lock (_gate) StopLocked();
    }

    private void StopLocked()
    {
        if (_pool is not null) _pool.FrameArrived -= OnFrameArrived;
        _session?.Dispose(); _session = null;
        _pool?.Dispose(); _pool = null;
        _item = null;
        _staging?.Dispose(); _staging = null;
        _stagingW = _stagingH = 0;
    }

    private void EnsureDevice()
    {
        if (_device is not null) return;
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1], out _device, out _context).CheckError();
        using var dxgi = _device!.QueryInterface<IDXGIDevice>();
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out IntPtr inspectable));
        _rtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        Marshal.Release(inspectable);
    }

    /// <summary>En Windows 11 se puede pedir que no dibuje el borde amarillo de «se está capturando».</summary>
    private static void TryHideBorder(GraphicsCaptureSession session)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348)) return;
        if (!Windows.Foundation.Metadata.ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired")) return;
        try
        {
            GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless).AsTask().Wait(2000);
            session.IsBorderRequired = false;
        }
        catch (Exception) { /* con borde, entonces */ }
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool pool, object _)
    {
        using var frame = pool.TryGetNextFrame();
        if (frame is null || !_gate.TryEnter()) return;
        try
        {
            if (_session is null || _context is null || _device is null) return;
            var s = _settings;

            // La resolución ha cambiado (AC cambió de modo de pantalla): rehacer la cola de imágenes.
            if (frame.ContentSize.Width != _poolSize.Width || frame.ContentSize.Height != _poolSize.Height)
            {
                _poolSize = frame.ContentSize;
                pool.Recreate(_rtDevice!, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _poolSize);
                Status = $"{_poolSize.Width}×{_poolSize.Height}";
                return;
            }

            int fps = s.FullScreen ? 4 : s.Fps;
            long now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(_lastFrame, now).TotalMilliseconds < 1000.0 / fps - 3) return;
            if (Volatile.Read(ref _encoding) != 0) return; // el JPEG anterior aún no ha salido: saltar
            _lastFrame = now;

            var (x, y, w, h) = s.FullScreen ? (0, 0, _poolSize.Width & ~1, _poolSize.Height & ~1) : s.Region.ToPixels(_poolSize.Width, _poolSize.Height);
            EnsureStaging(w, h);

            using var texture = SurfaceTexture(frame.Surface);
            _context.CopySubresourceRegion(_staging!, 0, 0, 0, 0, texture, 0, new Vortice.Mathematics.Box(x, y, 0, x + w, y + h, 1));
            var map = _context.Map(_staging!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                int row = w * 4;
                if (_pixels.Length != row * h) _pixels = new byte[row * h];
                for (int r = 0; r < h; r++)
                    Marshal.Copy(map.DataPointer + (nint)(r * (long)map.RowPitch), _pixels, r * row, row);
            }
            finally
            {
                _context.Unmap(_staging!, 0);
            }

            Interlocked.Exchange(ref _encoding, 1);
            var pixels = _pixels;
            _ = Task.Run(async () =>
            {
                try
                {
                    if (!_warnedBlack && IsBlack(pixels))
                    {
                        _warnedBlack = true;
                        Log.Warn("Retrovisor: la zona sale negra. Si AC está en pantalla completa exclusiva, prueba en «ventana sin bordes» (Content Manager → Ajustes → Vídeo).");
                    }
                    int outW = Math.Min(w, s.FullScreen ? 960 : s.MaxWidth);
                    int outH = Math.Max(2, (int)Math.Round(h * (outW / (double)w)));
                    var jpeg = await EncodeJpegAsync(pixels, w, h, outW, outH, s.FullScreen ? 60 : s.Quality);
                    FrameReady?.Invoke(new MirrorFrame(MirrorFrame.Jpeg, jpeg));
                }
                catch (Exception e)
                {
                    Log.Warn($"Retrovisor: error codificando la imagen: {e.Message}");
                }
                finally
                {
                    Volatile.Write(ref _encoding, 0);
                }
            });
        }
        catch (Exception e) when (e is COMException or SharpGen.Runtime.SharpGenException or ObjectDisposedException)
        {
            Status = "Error: " + e.Message;
        }
        finally
        {
            _gate.Exit();
        }
    }

    private void EnsureStaging(int w, int h)
    {
        if (_staging is not null && _stagingW == w && _stagingH == h) return;
        _staging?.Dispose();
        _staging = _device!.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)w,
            Height = (uint)h,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None,
        });
        _stagingW = w;
        _stagingH = h;
    }

    private static ID3D11Texture2D SurfaceTexture(IDirect3DSurface surface)
    {
        var access = surface.As<IDirect3DDxgiInterfaceAccess>();
        var iid = Texture2DIid;
        return new ID3D11Texture2D(access.GetInterface(ref iid));
    }

    private static bool IsBlack(byte[] bgra)
    {
        for (int i = 0; i < bgra.Length; i += 64) if ((bgra[i] | bgra[i + 1] | bgra[i + 2]) > 8) return false;
        return true;
    }

    /// <summary>JPEG con el codificador de Windows (WIC), reduciendo si hace falta.</summary>
    internal static async Task<byte[]> EncodeJpegAsync(byte[] bgra, int w, int h, int outW, int outH, int quality)
    {
        using var stream = new InMemoryRandomAccessStream();
        var options = new BitmapPropertySet
        {
            ["ImageQuality"] = new BitmapTypedValue(Math.Clamp(quality, 1, 100) / 100f, Windows.Foundation.PropertyType.Single),
        };
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, options);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)w, (uint)h, 96, 96, bgra);
        if (outW != w || outH != h)
        {
            encoder.BitmapTransform.ScaledWidth = (uint)outW;
            encoder.BitmapTransform.ScaledHeight = (uint)outH;
            encoder.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Linear;
        }
        await encoder.FlushAsync();
        var bytes = new byte[stream.Size];
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size);
        reader.ReadBytes(bytes);
        return bytes;
    }

    /// <summary>-1: el monitor donde está la ventana de AC (acs.exe), o el principal. 0, 1…: por orden de Windows.</summary>
    private static IntPtr PickMonitor(int index)
    {
        if (index >= 0)
        {
            var monitors = new List<IntPtr>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) => { monitors.Add(h); return true; }, IntPtr.Zero);
            if (index < monitors.Count) return monitors[index];
            Log.Warn($"Retrovisor: no hay monitor {index} (hay {monitors.Count}); uso el principal.");
        }
        else
        {
            foreach (var p in Process.GetProcessesByName("acs"))
            {
                using (p)
                {
                    if (p.MainWindowHandle != IntPtr.Zero) return MonitorFromWindow(p.MainWindowHandle, 1);
                }
            }
        }
        return MonitorFromPoint(new Point32 { X = 0, Y = 0 }, 1);
    }

    public void Dispose()
    {
        Stop();
        _context?.Dispose();
        _device?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32 { public int X, Y; }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point32 pt, uint flags);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), ComVisible(true)]
    private interface IDirect3DDxgiInterfaceAccess
    {
        IntPtr GetInterface([In] ref Guid iid);
    }
}

internal static class CaptureInterop
{
    private static readonly Guid GraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), ComVisible(true)]
    private interface IGraphicsCaptureItemInterop
    {
        IntPtr CreateForWindow([In] IntPtr window, [In] ref Guid iid);
        IntPtr CreateForMonitor([In] IntPtr monitor, [In] ref Guid iid);
    }

    public static GraphicsCaptureItem CreateItemForMonitor(IntPtr monitor)
    {
        var interop = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
        var iid = GraphicsCaptureItemIid;
        IntPtr ptr = interop.CreateForMonitor(monitor, ref iid);
        try { return GraphicsCaptureItem.FromAbi(ptr); }
        finally { Marshal.Release(ptr); }
    }
}
#endif
