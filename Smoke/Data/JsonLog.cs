using System.IO;
using System.Text;

namespace Smoke.Data;

/// <summary>
/// Append-only log files: one JSON record per line, appended and flushed as it happens. A line that cannot be parsed
/// is skipped by the reader, and the owning store rewrites the log (compacts it) when it loads a damaged or large file.
/// </summary>
internal static class JsonLog
{
    /// <summary>A log larger than this is compacted to one record per live item.</summary>
    public const long CompactThresholdBytes = 1024 * 1024;

    /// <summary>Returns the non-empty lines. <paramref name="endsClean"/> is false when the file does not end with a newline, which means the last write was cut short.</summary>
    public static List<string> ReadLines(string path, out bool endsClean)
    {
        endsClean = true;
        if (!File.Exists(path)) return new List<string>();
        var text = File.ReadAllText(path);
        endsClean = text.Length == 0 || text[^1] == '\n';
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    /// <summary>Appends one record and flushes it to disk. Returns the log length in bytes.</summary>
    public static long Append(string path, string line)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        stream.Write(Encoding.UTF8.GetBytes(line + "\n"));
        stream.Flush(flushToDisk: true);
        return stream.Length;
    }

    /// <summary>Replaces the whole log with the given records, atomically. Returns the new length in bytes.</summary>
    public static long Rewrite(string path, IEnumerable<string> lines)
    {
        var text = new StringBuilder();
        foreach (var line in lines) text.Append(line).Append('\n');
        JsonFile.WriteAtomic(path, text.ToString());
        return new FileInfo(path).Length;
    }

    /// <summary>Length of the log in bytes, or 0 when it does not exist.</summary>
    public static long Size(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;
}
