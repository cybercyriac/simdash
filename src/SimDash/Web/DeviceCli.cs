namespace SimDash.Web;

/// <summary>
/// «simdash --dispositivos» (lista los móviles emparejados) y «simdash --olvidar id|todos» (los olvida). Funciona con
/// simdash cerrado o abierto: el que está en marcha vigila el fichero y aplica el cambio al momento.
/// </summary>
public static class DeviceCli
{
    public static string DevicesPath(string appDir) => Path.Combine(appDir, "simdash-datos", "dispositivos.json");

    /// <summary>Si los argumentos son de estos comandos, los ejecuta y devuelve el código de salida; si no, null.</summary>
    public static int? TryRun(string[] args, string appDir, TextWriter output)
    {
        if (args.Length == 0) return null;
        switch (args[0])
        {
            case "--dispositivos" or "--devices" when args.Length == 1:
            {
                using var pairing = new DevicePairing(DevicesPath(appDir));
                var list = pairing.Devices;
                if (list.Count == 0)
                {
                    output.WriteLine("No hay ningún móvil emparejado.");
                    return 0;
                }
                output.WriteLine($"Móviles emparejados ({list.Count}):");
                foreach (var d in list)
                    output.WriteLine($"  {d.Id}  {d.Name,-28} emparejado {d.PairedAt.ToLocalTime():yyyy-MM-dd HH:mm} · visto {d.LastSeen.ToLocalTime():yyyy-MM-dd HH:mm}");
                output.WriteLine("Para olvidar uno: simdash --olvidar <id>   (o «simdash --olvidar todos»)");
                return 0;
            }
            case "--olvidar" or "--forget":
            {
                if (args.Length != 2)
                {
                    output.WriteLine("--olvidar necesita el id de un móvil (simdash --dispositivos) o «todos».");
                    return 2;
                }
                using var pairing = new DevicePairing(DevicesPath(appDir));
                int n = pairing.Revoke(args[1]);
                output.WriteLine(n == 0 ? $"No hay ningún móvil emparejado con id «{args[1]}»."
                    : n == 1 ? "Olvidado. Ese móvil tendrá que emparejarse otra vez para usar los botones."
                    : $"Olvidados {n} móviles. Tendrán que emparejarse otra vez para usar los botones.");
                return n == 0 ? 1 : 0;
            }
            default:
                return null;
        }
    }
}
