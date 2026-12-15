using Microsoft.Extensions.Logging;

namespace SimDash.Web;

/// <summary>Los avisos y errores de ASP.NET/Kestrel (que salen en consola con su propio formato) también al log.</summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName);

    public void Dispose() { }

    private sealed class FileLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            string text = $"{category}: {formatter(state, exception)}" + (exception is null ? "" : $" — {exception}");
            SimDash.Log.File(text, logLevel >= LogLevel.Error ? FileLogLevel.Error : FileLogLevel.Warn);
        }
    }
}
