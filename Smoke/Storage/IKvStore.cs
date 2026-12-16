using System.Text.Json;

namespace Smoke.Storage;

/// <summary>
/// What Smoke's stored settings and lists need from wherever they are kept: read a key, write a key only if the
/// caller still holds the version it read, list everything, and replace a value under a read-modify-write.
/// The version tag is the hash of the stored text, so it changes exactly when the text does; the browser sends it
/// back as If-Match and sync compares it to decide whether anything changed.
/// </summary>
public interface IKvStore
{
    Dictionary<string, JsonElement> All();

    (JsonElement Value, string Tag) Get(string key);

    string Put(string key, JsonElement value);

    string PutIfMatch(string key, JsonElement value, string tag);

    void Remove(string key);

    void Update(string key, Func<string?, string?> change);
}
