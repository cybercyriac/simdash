using System.Diagnostics;

namespace SimDash.Setup;

/// <summary>
/// Regla de entrada del Firewall de Windows para los puertos de simdash, solo en perfil de red privada
/// (la de casa). Necesita administrador: Windows enseña el aviso de UAC.
/// </summary>
public static class Firewall
{
    public const string RuleName = "simdash";

    public static string Commands(SimDashConfig cfg, string exePath)
    {
        string ports = cfg.Https ? $"{cfg.Port},{cfg.HttpsPort}" : cfg.Port.ToString();
        return $"netsh advfirewall firewall delete rule name=\"{RuleName}\" >nul 2>&1 & " +
               $"netsh advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP localport={ports} profile=private program=\"{exePath}\" enable=yes";
    }

    public static int Install(SimDashConfig cfg)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("La regla de firewall solo tiene sentido en Windows.");
            return 1;
        }
        string exe = Environment.ProcessPath ?? "simdash.exe";
        string cmd = Commands(cfg, exe);
        Console.WriteLine("Se va a crear esta regla (Windows pedirá permiso de administrador):");
        Console.WriteLine();
        Console.WriteLine("  " + cmd.Replace(" & ", Environment.NewLine + "  "));
        Console.WriteLine();
        try
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + cmd)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            })!;
            p.WaitForExit();
            if (p.ExitCode == 0)
            {
                Log.Ok($"Regla «{RuleName}» creada: entrada TCP {(cfg.Https ? $"{cfg.Port} y {cfg.HttpsPort}" : cfg.Port)}, solo redes privadas, solo para este exe.");
                Log.Info("Comprueba que la red Wi-Fi/Ethernet del PC está como «Red privada» (Configuración → Red e Internet → Propiedades).");
                return 0;
            }
            Log.Error($"netsh terminó con código {p.ExitCode}.");
            return p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Log.Warn("Cancelado: sin permiso de administrador no se puede crear la regla.");
            return 1;
        }
    }
}
