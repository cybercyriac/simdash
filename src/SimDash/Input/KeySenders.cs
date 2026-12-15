using System.Runtime.InteropServices;

namespace SimDash.Input;

public interface IKeySender
{
    void Send(IReadOnlyList<KeyStroke> strokes);
}

/// <summary>Modo demo / Linux: no pulsa nada, solo lo cuenta por consola.</summary>
public sealed class ConsoleKeySender : IKeySender
{
    public void Send(IReadOnlyList<KeyStroke> strokes) =>
        Log.Info($"⌨  {string.Join(" ", strokes.Select(s => s.Key.Name + (s.Up ? "↑" : "↓")))}");
}

// Estructuras de SendInput. Definidas fuera de #if para poder comprobar su tamaño en los tests:
// en x64, INPUT mide 40 bytes (4 de tipo + 4 de relleno + 32 de la unión, que es MOUSEINPUT).
[StructLayout(LayoutKind.Sequential)]
internal struct NativeInput
{
    public uint Type;
    public InputUnion U;
    public const uint Keyboard = 1;
}

[StructLayout(LayoutKind.Explicit)]
internal struct InputUnion
{
    [FieldOffset(0)] public MouseInput Mouse;
    [FieldOffset(0)] public KeybdInput Keyboard;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MouseInput
{
    public int Dx, Dy;
    public uint MouseData, Flags, Time;
    public nint ExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal struct KeybdInput
{
    public ushort Vk;
    public ushort Scan;
    public uint Flags;
    public uint Time;
    public nint ExtraInfo;

    public const uint ExtendedKey = 0x0001, KeyUp = 0x0002, ScanCode = 0x0008;
}

internal static class KeyInputBuilder
{
    /// <summary>Marca en dwExtraInfo para reconocer las pulsaciones de simdash.</summary>
    public const nint Signature = 0x51D5;

    /// <summary>
    /// Convierte pulsaciones en entradas de SendInput por scancode (lo que ve DirectInput/raw input y
    /// también GetAsyncKeyState, porque Windows deduce la VK del scancode). <paramref name="scanOf"/>
    /// da el scancode real con la distribución activa. Excepción: teclado numérico con Bloq Num
    /// apagado; ahí el scancode se traduciría a flecha/Inicio, así que se manda la VK con su scancode.
    /// </summary>
    public static NativeInput[] Build(IReadOnlyList<KeyStroke> strokes, Func<Key, (ushort Scan, bool Extended)> scanOf, bool numLockOn)
    {
        var inputs = new NativeInput[strokes.Count];
        for (int i = 0; i < strokes.Count; i++)
        {
            var (key, up) = strokes[i];
            var (scan, ext) = key.Physical ? (key.Scan, key.Extended) : scanOf(key);
            uint flags = up ? KeybdInput.KeyUp : 0;
            if (ext) flags |= KeybdInput.ExtendedKey;
            ushort vk = key.Vk;
            if (!(key.IsNumPad && !numLockOn)) flags |= KeybdInput.ScanCode;
            inputs[i] = new NativeInput
            {
                Type = NativeInput.Keyboard,
                U = new InputUnion { Keyboard = new KeybdInput { Vk = vk, Scan = scan, Flags = flags, ExtraInfo = Signature } },
            };
        }
        return inputs;
    }
}

#if WINDOWS
/// <summary>Pulsaciones reales con SendInput. Van a la ventana activa: AC tiene que estar en primer plano.</summary>
public sealed class WindowsKeySender : IKeySender
{
    private static readonly int InputSize = Marshal.SizeOf<NativeInput>();
    private static readonly bool WeAreElevated = Environment.IsPrivilegedProcess;
    private bool _warnedBlocked;

    public void Send(IReadOnlyList<KeyStroke> strokes)
    {
        bool pressing = strokes.Count > 0 && !strokes[0].Up;
        if (pressing) Describe(strokes);

        bool numLock = (GetKeyState(0x90) & 1) != 0;
        var inputs = KeyInputBuilder.Build(strokes, ScanFor, numLock);
        uint sent = SendInput((uint)inputs.Length, inputs, InputSize);
        // 0 = Windows no ha metido nada en la cola de entrada (otra cosa lo bloquea: escritorio seguro, UIPI…).
        // Así sale en el log como error del botón en vez de «no hace nada» sin explicación.
        if (sent != inputs.Length)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), $"SendInput solo aceptó {sent} de {inputs.Length} pulsaciones");
    }

    /// <summary>
    /// Cuenta en consola a qué ventana va cada pulsación (lo más útil para saber por qué «no hace nada»)
    /// y avisa si es un proceso elevado: Windows (UIPI) tira esas pulsaciones sin dar ningún error.
    /// </summary>
    private void Describe(IReadOnlyList<KeyStroke> strokes)
    {
        string combo = string.Join("+", strokes.Select(s => s.Key.Name));
        string target = "?";
        bool elevated = false;
        try
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            target = p.ProcessName;
            elevated = !WeAreElevated && IsElevated(pid);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        Log.Info($"⌨  {combo} → {target}");
        if (elevated && !_warnedBlocked)
        {
            _warnedBlocked = true;
            Log.Warn($"«{target}» se está ejecutando como administrador y Windows no deja que simdash le pulse teclas. Abre simdash también como administrador.");
        }
    }

    private static bool IsElevated(uint pid)
    {
        const uint QueryLimited = 0x1000, TokenQuery = 0x0008;
        IntPtr process = OpenProcess(QueryLimited, false, pid);
        if (process == IntPtr.Zero) return false;
        try
        {
            if (!OpenProcessToken(process, TokenQuery, out IntPtr token)) return Marshal.GetLastWin32Error() == 5; // acceso denegado ⇒ elevado
            try
            {
                return GetTokenInformation(token, 20 /* TokenElevation */, out int elevation, sizeof(int), out _) && elevation != 0;
            }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    /// <summary>Scancode según la distribución de teclado actual (en un teclado español la tecla de Oemtilde no está donde en uno US).</summary>
    private static (ushort, bool) ScanFor(Key key)
    {
        // Los genéricos Ctrl/Shift/Alt y las teclas E0 se quedan con la tabla: MapVirtualKey no distingue izquierda/derecha ni numérico/flechas.
        if (key.IsModifier || key.Extended || key.IsNumPad || key.Vk is >= 0x70 and <= 0x87) return (key.Scan, key.Extended);
        uint sc = MapVirtualKeyW(key.Vk, 4 /* MAPVK_VK_TO_VSC_EX */);
        if (sc == 0) return (key.Scan, key.Extended);
        return ((ushort)(sc & 0xFF), (sc & 0xFF00) is 0xE000 or 0xE100);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, NativeInput[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
#endif
