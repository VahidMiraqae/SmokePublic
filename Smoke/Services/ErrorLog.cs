using System.Collections.Concurrent;
using System.IO;

namespace Smoke.Services;

/// <summary>
/// Appends background failures to error.log in the workspace data folder, next to the other stored files. Used where
/// a failure is safe to skip, so it is not silently lost. The file is bounded: past MaxBytes it is moved aside as
/// error.log.old and started again, so a build that fails on every tick cannot fill the data folder.
/// </summary>
public static class ErrorLog
{
    private const long MaxBytes = 1024 * 1024;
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

    public static void Write(string source, Exception ex) => Write(source, ex.ToString());

    /// <summary>For a failure worth recording that is not an exception - a snapshot that could not read some files.</summary>
    public static void Write(string source, string message)
    {
        try
        {
            // Inside the try on purpose: the data root is read from the workspace registry, and a logging call must
            // never fail because of the thing it is reporting on.
            var path = Path.Combine(Smoke.Data.AppDir.Root, "error.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Append(path, $"{DateTime.Now:O}: {source}: {message}\n");
        }
        catch
        {
            // Logging is best effort.
        }
    }

    // Appends, rotating the previous file aside once it is large enough to be worth reading from the end.
    private static void Append(string path, string line)
    {
        if (File.Exists(path) && new FileInfo(path).Length > MaxBytes) File.Move(path, path + ".old", overwrite: true);
        File.AppendAllText(path, line);
    }
}
