using System.Runtime.InteropServices;

namespace SimDash;

public static class ConsoleSetup
{
    /// <summary>
    /// En la consola de Windows, hacer clic dentro activa la «selección rápida» y congela cualquier
    /// escritura en pantalla hasta pulsar una tecla: simdash se quedaría parado a media frase sin que
    /// se note. Se desactiva para esta ventana.
    /// </summary>
    public static void DisableQuickEdit()
    {
        if (!OperatingSystem.IsWindows()) return;
        const int StdInput = -10;
        const uint QuickEdit = 0x0040, ExtendedFlags = 0x0080;
        var handle = GetStdHandle(StdInput);
        if (handle == IntPtr.Zero || !GetConsoleMode(handle, out uint mode)) return;
        SetConsoleMode(handle, (mode & ~QuickEdit) | ExtendedFlags);
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);
}
