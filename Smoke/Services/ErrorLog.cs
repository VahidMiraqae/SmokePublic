using System.Collections.Concurrent;
using System.IO;

namespace Smoke.Services;

/// <summary>
/// Appends background failures to error.log next to the executable, the same file the web host writes to.
/// Used where a failure is safe to skip, so it is not silently lost.
/// </summary>
public static class ErrorLog
{
    private static readonly ConcurrentDictionary<string, string> LastMessage = new();

    /// <summary>
    /// Like <see cref="Write"/>, but writes only when the message differs from the last one written for the same source.
    /// For failures that repeat on every timer tick.
    /// </summary>
    public static void WriteOnce(string source, Exception ex)
    {
        if (LastMessage.TryGetValue(source, out var last) && last == ex.Message) return;
        LastMessage[source] = ex.Message;
        Write(source, ex);
    }

    public static void Write(string source, Exception ex)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(AppContext.BaseDirectory, "error.log"),
                $"{DateTime.Now:O}: {source}: {ex}\n");
        }
        catch
        {
            // Logging is best effort.
        }
    }
}
