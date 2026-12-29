using System.IO;

namespace Smoke.Data;

/// <summary>
/// Reads the append-only log files older versions of Smoke kept: one JSON record per line. What they held is in the
/// workspace database now, so nothing writes one any more. A line that cannot be parsed is skipped by the caller.
/// </summary>
internal static class JsonLog
{
    /// <summary>Returns the non-empty lines. <paramref name="endsClean"/> is false when the file does not end with a newline, which means the last write was cut short.</summary>
    public static List<string> ReadLines(string path, out bool endsClean)
    {
        endsClean = true;
        if (!File.Exists(path)) return new List<string>();
        var text = File.ReadAllText(path);
        endsClean = text.Length == 0 || text[^1] == '\n';
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
