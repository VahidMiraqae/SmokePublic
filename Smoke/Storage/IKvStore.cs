using System.Text.Json;

namespace Smoke.Storage;

/// <summary>
/// What Smoke's stored settings and lists need from wherever they are kept: read a key, write a key only if the
/// caller still holds the version it read, list everything, and replace a value under a read-modify-write.
/// The version tag is the hash of the stored text, so it changes exactly when the text does; the browser sends it
/// back as If-Match and sync compares it to decide whether anything changed.
/// </summary>
/// <remarks>
/// A store holds whatever it needs open (a folder handle, one database connection), so anything that opens one on a
/// workspace other than the one in use closes it again.
/// </remarks>
public interface IKvStore : IDisposable
{
    Dictionary<string, JsonElement> All();

    (JsonElement Value, string Tag) Get(string key);

    string Put(string key, JsonElement value);

    string PutIfMatch(string key, JsonElement value, string tag);

    void Remove(string key);

    void Update(string key, Func<string?, string?> change);

    /// <summary>
    /// Every key the store holds, without reading the values. Anything Smoke shows as a list of stored items comes
    /// from here rather than from looking into the folder, so the list is the same whichever engine holds the data.
    /// Throws <see cref="Smoke.Data.KvUnavailableException"/> when the store cannot be read at all.
    /// </summary>
    IReadOnlyList<string> Keys();

    /// <summary>How many bytes are stored for a key, or 0 when it has nothing stored.</summary>
    long Size(string key);
}
