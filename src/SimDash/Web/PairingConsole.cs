namespace SimDash.Web;

/// <summary>
/// El código de emparejamiento, bien visible en la consola del PC. Va directo a la consola (no a ningún fichero de
/// log): es un secreto de dos minutos.
/// </summary>
public static class PairingConsole
{
    private static readonly Lock Gate = new();

    public static void ShowCode(string code, string who, int seconds)
    {
        lock (Gate)
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.Write($"{DateTime.Now:HH:mm:ss} ");
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write($"Emparejar móvil ({who}): código ");
            Console.BackgroundColor = ConsoleColor.White;
            Console.ForegroundColor = ConsoleColor.Black;
            Console.Write($" {code[..3]} {code[3..]} ");
            Console.ResetColor();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"  (caduca en {Math.Max(1, (seconds + 59) / 60)} min; si no lo has pedido tú, no hagas nada)");
            Console.ResetColor();
        }
    }
}
