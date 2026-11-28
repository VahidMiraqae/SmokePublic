using System.IO;

namespace AShort.Services;

/// <summary>
/// Appends background failures to error.log next to the executable, the same file the web host writes to.
/// Used where a failure is safe to skip, so it is not silently lost.
/// </summary>
public static class ErrorLog
{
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
