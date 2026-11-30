using System.IO;

namespace AShort.Data;

/// <summary>Safe file handling for the JSON stores.</summary>
internal static class JsonFile
{
    /// <summary>Writes to a temp file and moves it into place, so a failed write leaves the previous file intact.</summary>
    public static void WriteAtomic(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Byte overload of <see cref="WriteAtomic(string, string)"/>, for files that keep a BOM or other raw bytes.</summary>
    public static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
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
