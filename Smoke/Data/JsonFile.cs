using System.IO;

namespace Smoke.Data;

/// <summary>Safe file handling for the JSON stores.</summary>
internal static class JsonFile
{
    /// <summary>
    /// Writes to a temp file and moves it into place, so a failed write leaves the previous file intact. The bytes are
    /// sent to the disk before the move: the move only changes the directory entry, so without that flush a power cut
    /// can leave the new entry pointing at a file with nothing - or half - behind it, and a store that reads an
    /// unparsable file as absent then shows the data as gone rather than reporting a write that failed. With the flush
    /// the file on disk is either the old one or the new one in full. (The directory entry itself cannot be flushed
    /// from here, so after a cut in that moment an update can be lost - the old contents or nothing, never half.)
    /// These are small documents saved on a real change, so paying one disk flush per save is the cheap side of it.
    /// </summary>
    public static void WriteAtomic(string path, string json) => WriteFlushed(path, System.Text.Encoding.UTF8.GetBytes(json));

    /// <summary>Byte overload of <see cref="WriteAtomic(string, string)"/>, for files that keep a BOM or other raw bytes.</summary>
    public static void WriteAtomic(string path, byte[] bytes) => WriteFlushed(path, bytes);

    private static void WriteFlushed(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(bytes);
            file.Flush(flushToDisk: true); // the point of the temp file: its contents are on the disk before the move
        }
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Renames a file that cannot be parsed, so the next save cannot overwrite its contents.</summary>
    public static void SetAside(string path) =>
        File.Move(path, $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss-fff}");

    /// <summary>
    /// Loads a System.Text.Json document, or returns <paramref name="factory"/>() when the file is missing, is null JSON,
    /// or cannot be parsed. An unparseable file is set aside first, so the next save cannot overwrite it.
    /// Read errors (locked, permission) are not caught and propagate.
    /// </summary>
    public static T LoadOrDefault<T>(string path, Func<T> factory) where T : class =>
        LoadOrDefault(path, text => System.Text.Json.JsonSerializer.Deserialize<T>(text), factory);

    /// <summary>
    /// Same as the System.Text.Json overload, for stores that parse with a custom reader (for example Newtonsoft).
    /// <paramref name="parse"/> must throw a JSON exception for text it cannot parse.
    /// </summary>
    public static T LoadOrDefault<T>(string path, Func<string, T?> parse, Func<T> factory) where T : class
    {
        if (!File.Exists(path)) return factory();
        var text = File.ReadAllText(path);
        try
        {
            return parse(text) ?? factory();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or Newtonsoft.Json.JsonException)
        {
            SetAside(path);
            return factory();
        }
    }
}
