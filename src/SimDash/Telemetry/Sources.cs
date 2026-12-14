using SimDash.Input;
#if WINDOWS
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
#endif

namespace SimDash.Telemetry;

/// <summary>Juego del que viene un <see cref="RawFrame"/>.</summary>
public enum Game
{
    /// <summary>Assetto Corsa (memoria compartida + app de CSP). El de siempre y el valor por defecto.</summary>
    Ac,
    /// <summary>Forza («Data Out» por UDP): solo se rellena <see cref="RawFrame.Forza"/>.</summary>
    Forza,
}

/// <summary>
/// Lo que se lee del juego en cada vuelta del bucle. Con <see cref="Game.Ac"/> valen las estructuras de AC; con
/// <see cref="Game.Forza"/>, solo <see cref="Forza"/> (lo de AC puede quedar de una lectura anterior y no se usa).
/// </summary>
public struct RawFrame
{
    public Game Game;
    public ForzaPacket Forza;
    public AcPhysics Physics;
    public AcGraphics Graphics;
    public AcStatic Static;
    public CspCarState Csp;
    /// <summary>La app de CSP está publicando (y su contador avanza).</summary>
    public bool CspAlive;
}

/// <summary>De dónde sale la telemetría: AC, Forza, el selector entre ambos o la demo.</summary>
public interface ITelemetrySource : IDisposable
{
    /// <summary>Rellena <paramref name="frame"/>. Devuelve false si el juego no está en marcha.</summary>
    bool TryRead(ref RawFrame frame);

    /// <summary>Solo para la demo: reaccionar a los botones del móvil.</summary>
    void OnAction(string id, ActionPhase phase) { }

    /// <summary>El juego activo aunque no lleguen datos (Forza en un menú), si la fuente lo sabe; si no, null.</summary>
    Game? ActiveGame => null;

    /// <summary>El proceso de Forza abierto, si la fuente lo mira.</summary>
    string? ForzaProcessName => null;
}

#if WINDOWS
/// <summary>
/// Lee <c>Local\acpmf_physics</c>, <c>acpmf_graphics</c> y <c>acpmf_static</c> como hace SimHub: abrir
/// en solo lectura y copiar. No escribe nada ni se inyecta en el proceso de AC.
/// </summary>
public sealed class AcSharedMemorySource : ITelemetrySource
{
    private readonly SharedView<AcPhysics> _physics = new(@"Local\acpmf_physics");
    private readonly SharedView<AcGraphics> _graphics = new(@"Local\acpmf_graphics");
    private readonly SharedView<AcStatic> _static = new(@"Local\acpmf_static");
    private readonly SharedView<CspCarState> _csp = new(CspCarState.MappingName);
    private long _nextOpenTry;
    private int _lastPacket = int.MinValue;
    private long _lastPacketChange;
    private int _lastCspCounter = int.MinValue;
    private long _lastCspChange;
    private long _nextCspTry;

    public bool TryRead(ref RawFrame frame)
    {
        long now = Environment.TickCount64;
        if (!_physics.IsOpen)
        {
            if (now < _nextOpenTry) return false;
            _nextOpenTry = now + 2000;
            if (!_physics.TryOpen() || !_graphics.TryOpen() || !_static.TryOpen()) { CloseAll(); return false; }
            _lastPacketChange = now;
        }

        _physics.Read(ref frame.Physics);
        _graphics.Read(ref frame.Graphics);
        _static.Read(ref frame.Static);

        if (frame.Physics.PacketId != _lastPacket) { _lastPacket = frame.Physics.PacketId; _lastPacketChange = now; }

        // En pausa la física no avanza; fuera de pausa, 5 s sin paquetes nuevos = AC cerrado o colgado.
        // La memoria sigue existiendo mientras la tengamos abierta, así que pasados 15 s se suelta para
        // que desaparezca y se vuelve a buscar.
        long quiet = now - _lastPacketChange;
        if (frame.Graphics.Status != AcStatus.Pause && quiet > 15000) { CloseAll(); return false; }
        if (frame.Graphics.Status == AcStatus.Off || (frame.Graphics.Status != AcStatus.Pause && quiet > 5000)) return false;

        frame.CspAlive = false;
        if (!_csp.IsOpen && now >= _nextCspTry)
        {
            _nextCspTry = now + 2000;
            _csp.TryOpen();
        }
        if (_csp.IsOpen)
        {
            _csp.Read(ref frame.Csp);
            if (frame.Csp.Counter != _lastCspCounter) { _lastCspCounter = frame.Csp.Counter; _lastCspChange = now; }
            frame.CspAlive = frame.Csp.Version == CspCarState.CurrentVersion && now - _lastCspChange < 2000;
        }
        return true;
    }

    private void CloseAll()
    {
        _physics.Close(); _graphics.Close(); _static.Close(); _csp.Close();
    }

    public void Dispose() => CloseAll();

    private sealed class SharedView<T>(string name) where T : unmanaged
    {
        private MemoryMappedFile? _file;
        private MemoryMappedViewAccessor? _view;
        private readonly byte[] _buffer = new byte[Unsafe.SizeOf<T>()];

        public bool IsOpen => _view is not null;

        public bool TryOpen()
        {
            if (_view is not null) return true;
            try
            {
                _file = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
                _view = _file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                return true;
            }
            catch (Exception e) when (e is FileNotFoundException or IOException or UnauthorizedAccessException)
            {
                Close();
                return false;
            }
        }

        public void Read(ref T value)
        {
            if (_view is null) return;
            int n = (int)Math.Min(_view.Capacity, _buffer.Length);
            _view.ReadArray(0, _buffer, 0, n);
            value = AcText.ReadStruct<T>(_buffer.AsSpan(0, n));
        }

        public void Close()
        {
            _view?.Dispose(); _view = null;
            _file?.Dispose(); _file = null;
        }
    }
}
#endif
