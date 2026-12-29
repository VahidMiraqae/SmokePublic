using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Smoke.AiGateway.OpenCode;

public sealed class OpenCodeConfigException(string message) : Exception(message);

public sealed record MergeResult(string Json, IReadOnlyList<string> Notes);

public sealed record OpenCodeStatus(
    bool FileExists,
    string? Error,
    bool ProviderPresent,
    bool IsDefaultModel,
    bool ImageInputEnabled,
    string? BaseUrl,
    string? ApiKeyReference);

/// <summary>
/// Merges the local provider into opencode's config file without disturbing anything else in it,
/// and reads the file back to report what it holds. Writing is backup-first: the old file is kept
/// beside the new one, and only the newest few backups are retained.
/// </summary>
public static class OpenCodeConfig
{
    private static readonly JsonDocumentOptions Tolerant = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    public static JsonObject BuildProvider(OpenCodeSettings s)
    {
        var model = new JsonObject
        {
            ["name"] = s.ModelName,
            ["tool_call"] = true,
            ["limit"] = new JsonObject { ["context"] = s.ContextLimit, ["output"] = s.OutputLimit },
        };
        if (s.ImageInput)
        {
            model["modalities"] = new JsonObject { ["input"] = new JsonArray("text", "image"), ["output"] = new JsonArray("text") };
        }
        return new JsonObject
        {
            ["npm"] = "@ai-sdk/openai-compatible",
            ["name"] = s.ProviderName,
            ["options"] = new JsonObject { ["baseURL"] = s.BaseUrl, ["apiKey"] = "{env:" + s.ApiKeyVariable + "}" },
            ["models"] = new JsonObject { [s.ModelId] = model },
        };
    }

    public static MergeResult Merge(string? existing, OpenCodeSettings s)
    {
        var notes = new List<string>();
        var root = ParseRoot(existing, notes);

        if (root["provider"] is not JsonObject providers)
        {
            providers = new JsonObject();
            root["provider"] = providers;
        }

        var removedLegacy = false;
        if (s.RemoveLegacyProvider && s.LegacyProviderId != s.ProviderId && providers.Remove(s.LegacyProviderId))
        {
            removedLegacy = true;
            notes.Add($"old provider {s.LegacyProviderId} removed");
        }

        providers[s.ProviderId] = BuildProvider(s);
        notes.Add($"provider {s.ProviderId} written ({s.BaseUrl}, key from {s.ApiKeyVariable})");

        if (s.SetAsDefault)
        {
            root["model"] = s.DefaultModelRef;
            root["small_model"] = s.DefaultModelRef;
            notes.Add($"default model and small model set to {s.DefaultModelRef}");
        }
        else if (removedLegacy && root["model"] is JsonValue current && current.TryGetValue<string>(out var currentModel) && currentModel.StartsWith(s.LegacyProviderId + "/", StringComparison.Ordinal))
        {
            notes.Add($"warning: the default model still points to the removed provider {s.LegacyProviderId}");
        }

        return new MergeResult(root.ToJsonString(Pretty) + Environment.NewLine, notes);
    }

    private static JsonObject ParseRoot(string? existing, List<string> notes)
    {
        if (string.IsNullOrWhiteSpace(existing)) return new JsonObject();
        try
        {
            var root = JsonNode.Parse(existing, documentOptions: Tolerant) as JsonObject
                       ?? throw new OpenCodeConfigException("the existing config is not a JSON object; nothing was changed");
            if (!IsStrictJson(existing)) notes.Add("the existing config had comments or trailing commas; they are not preserved (a backup is kept)");
            return root;
        }
        catch (JsonException e)
        {
            throw new OpenCodeConfigException($"the existing config could not be parsed ({e.Message}); nothing was changed");
        }
    }

    private static bool IsStrictJson(string text)
    {
        try
        {
            using var _ = JsonDocument.Parse(text);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static string? WriteWithBackup(string path, string content, int keepBackups = 3, Func<DateTime>? now = null)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);

        string? backup = null;
        if (File.Exists(full))
        {
            backup = full + ".bak-" + (now?.Invoke() ?? DateTime.Now).ToString("yyyyMMdd-HHmmss");
            File.Copy(full, backup, overwrite: true);
            var stale = Directory.GetFiles(dir, Path.GetFileName(full) + ".bak-*")
                .OrderByDescending(f => f, StringComparer.Ordinal)
                .Skip(keepBackups);
            foreach (var file in stale) File.Delete(file);
        }

        var temp = full + ".tmp";
        File.WriteAllText(temp, content, new UTF8Encoding(false));
        File.Move(temp, full, overwrite: true);
        return backup;
    }

    public static OpenCodeStatus ReadStatus(string path, OpenCodeSettings s)
    {
        if (!File.Exists(path)) return new OpenCodeStatus(false, null, false, false, false, null, null);
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: Tolerant) as JsonObject;
            if (root == null) return new OpenCodeStatus(true, "not a JSON object", false, false, false, null, null);

            var provider = (root["provider"] as JsonObject)?[s.ProviderId] as JsonObject;
            var model = (provider?["models"] as JsonObject)?[s.ModelId] as JsonObject;
            var modalities = (model?["modalities"] as JsonObject)?["input"] as JsonArray;
            var image = modalities?.Any(n => n is JsonValue v && v.TryGetValue<string>(out var text) && text == "image") == true;
            var isDefault = root["model"] is JsonValue m && m.TryGetValue<string>(out var current) && current == s.DefaultModelRef;
            var options = provider?["options"] as JsonObject;
            return new OpenCodeStatus(
                true, null, provider != null, isDefault, image,
                options?["baseURL"]?.GetValue<string>(), options?["apiKey"]?.GetValue<string>());
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or IOException)
        {
            return new OpenCodeStatus(true, e.Message, false, false, false, null, null);
        }
    }
}
