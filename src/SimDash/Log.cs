namespace SimDash;

/// <summary>Mensajes cortos en la consola de simdash, con hora y color.</summary>
public static class Log
{
    private static readonly Lock Gate = new();

    public static void Info(string msg) => Write(msg, ConsoleColor.Gray);
    public static void Ok(string msg) => Write(msg, ConsoleColor.Green);
    public static void Warn(string msg) => Write(msg, ConsoleColor.Yellow);
    public static void Error(string msg) => Write(msg, ConsoleColor.Red);

    private static void Write(string msg, ConsoleColor color)
    {
        lock (Gate)
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.Write($"{DateTime.Now:HH:mm:ss} ");
            Console.ForegroundColor = color;
            Console.WriteLine(msg);
            Console.ResetColor();
        }
    }
}
