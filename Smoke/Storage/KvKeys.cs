namespace Smoke.Storage;

using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Key rules shared by every key/value implementation. A key becomes a file name for the JSON store, a GitHub path
/// segment for sync (<c>workspaces/&lt;id&gt;/sections/&lt;key&gt;.json</c>) and a name the transfer UI shows, so the
/// allowed characters and the length limit are part of the storage contract, not of one engine.
/// </summary>
public static class KvKeys
{
    /// <summary>The stored form of a key: unsafe characters become underscores. Throws for a key with nothing safe in it, or longer than the limit.</summary>
    public static string Normalize(string key)
    {
        var safe = new string(key.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
        if (safe.Length == 0 || safe.Length > 100) throw new ArgumentException("Invalid key.");
        return safe;
    }

    /// <summary>True when the key is already in its stored form, so it can be used as a file name without change.</summary>
    public static bool IsStoredForm(string key) =>
        key.Length is > 0 and <= 100 && key.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_');

    /// <summary>The version tag of a stored value: the hash of its text, so any change to the text changes the tag. This is what the browser sends back as If-Match and what sync compares.</summary>
    public static string Tag(string? text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text ?? "")));
}
