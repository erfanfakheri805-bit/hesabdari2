using System.IO;
using System.Text.Json;

namespace AccountingERP.Presentation.Wpf;

/// <summary>
/// Minimal structured log (one JSON object per line, one file per day). Levels: information, warning, error,
/// security, database, synchronization. Never pass passwords, tokens or other secrets to it.
/// Logging can never crash the application.
/// </summary>
internal static class AppLog
{
    private static readonly object Gate = new();
    private static string? _directory;

    public static void Initialize(string directory) => _directory = directory;

    public static void Info(string category, string message) => Write("information", category, message, null);

    public static void Warning(string category, string message) => Write("warning", category, message, null);

    public static void Error(string category, string message, Exception? exception = null) =>
        Write("error", category, message, exception);

    private static void Write(string level, string category, string message, Exception? exception)
    {
        try
        {
            if (_directory is null)
            {
                return;
            }

            var record = new
            {
                timestamp = DateTimeOffset.UtcNow.ToString("O"),
                level,
                category,
                message,
                exception = exception?.ToString()
            };
            var line = JsonSerializer.Serialize(record);
            var file = Path.Combine(_directory, "app-" + DateTime.UtcNow.ToString("yyyyMMdd") + ".log");
            lock (Gate)
            {
                File.AppendAllText(file, line + Environment.NewLine);
            }
        }
        catch (Exception)
        {
            // intentionally ignored: a failing log must never take the application down
        }
    }
}
