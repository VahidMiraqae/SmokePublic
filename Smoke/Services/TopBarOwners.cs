using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Smoke.Data;

namespace Smoke.Services;

/// <summary>
/// Apps that set top bar indicators over HTTP register a name once and receive a token. Only that token can
/// change indicators whose key starts with "{name}.". Only hashes of tokens are stored.
/// </summary>
public static class TopBarOwners
{
    private const string StoreKey = "smoke.topbar.owners";

    // Names used inside Smoke itself. HTTP callers cannot register them.
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) 
    {
        "prayer", "message", "app", "turns", "usage", "gitlab", "clock", "automation", "sync", "backup", "todos", "messages",
    };
    private static readonly Regex NameRule = new("^[a-z0-9][a-z0-9-]{1,31}$", RegexOptions.CultureInvariant);

    public static bool IsValidName(string? name) => name is not null && NameRule.IsMatch(name);

    /// <summary>Registers the name and returns its token, shown once. Returns null when the name is invalid, reserved or taken.</summary>
    public static string? Register(string name)
    {
        if (!IsValidName(name) || Reserved.Contains(name)) return null;

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var hash = Hash(token);
        var taken = false;
        KvStore.Update(StoreKey, text =>
        {
            var map = Read(text);
            if (map.ContainsKey(name))
            {
                taken = true;
                return null;
            }
            map[name] = hash;
            return JsonSerializer.Serialize(map);
        });
        return taken ? null : token;
    }

    /// <summary>The owner name for a token, or null when the token is unknown.</summary>
    public static string? Authenticate(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;

        var hash = Hash(token);
        var (value, _) = KvStore.Get(StoreKey);
        if (value.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in value.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.String &&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(p.Value.GetString()!), Encoding.UTF8.GetBytes(hash)))
            {
                return p.Name;
            }
        }
        return null;
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static Dictionary<string, string> Read(string? text)
    {
        var map = new Dictionary<string, string>();
        if (text is null) return map;
        using var doc = JsonDocument.Parse(text);
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.String) map[p.Name] = p.Value.GetString()!;
        }
        return map;
    }
}
