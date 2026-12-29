using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Smoke.AiGateway.OpenCode;

public enum ToolState
{
    NotInstalled,
    UpToDate,
    Different,
}

/// <summary>
/// Installs and removes the opencode tool plugins (describe_video.ts, generate_image.ts) from the
/// copies embedded in this build. Installing a different version keeps a timestamped backup of the
/// old one and makes sure the plugin package is declared in the config folder's package.json.
/// </summary>
public static class VideoToolInstaller
{
    public const string ToolFileName = "describe_video.ts";
    public const string ImageToolFileName = "generate_image.ts";
    public const string PluginPackage = "@opencode-ai/plugin";

    public static string ReadEmbedded(string fileName = ToolFileName)
    {
        using var stream = typeof(VideoToolInstaller).Assembly.GetManifestResourceStream(fileName)
                           ?? throw new InvalidOperationException($"the {fileName} resource is missing from the build");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Normalize(reader.ReadToEnd());
    }

    public static string DefaultToolDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "opencode", "tool");

    public static ToolState GetState(string toolDir, string expected, string fileName = ToolFileName)
    {
        var file = Path.Combine(toolDir, fileName);
        if (!File.Exists(file)) return ToolState.NotInstalled;
        return Hash(Normalize(File.ReadAllText(file))) == Hash(Normalize(expected)) ? ToolState.UpToDate : ToolState.Different;
    }

    public static IReadOnlyList<string> Install(string toolDir, string content, Func<DateTime>? now = null, string fileName = ToolFileName)
    {
        var notes = new List<string>();
        Directory.CreateDirectory(toolDir);
        var file = Path.Combine(toolDir, fileName);

        if (File.Exists(file) && GetState(toolDir, content, fileName) == ToolState.Different)
        {
            var backup = file + ".bak-" + (now?.Invoke() ?? DateTime.Now).ToString("yyyyMMdd-HHmmss");
            File.Copy(file, backup, overwrite: true);
            notes.Add($"previous {fileName} saved as {Path.GetFileName(backup)}");
            foreach (var stale in Directory.GetFiles(toolDir, fileName + ".bak-*").OrderByDescending(f => f, StringComparer.Ordinal).Skip(3)) File.Delete(stale);
        }

        File.WriteAllText(file, Normalize(content), new UTF8Encoding(false));
        notes.Add($"tool written to {file}");

        var dependency = EnsurePluginDependency(Path.GetDirectoryName(Path.GetFullPath(toolDir))!);
        if (dependency != null) notes.Add(dependency);
        return notes;
    }

    public static bool Remove(string toolDir, Func<DateTime>? now = null, string fileName = ToolFileName)
    {
        var file = Path.Combine(toolDir, fileName);
        if (!File.Exists(file)) return false;
        File.Copy(file, file + ".bak-" + (now?.Invoke() ?? DateTime.Now).ToString("yyyyMMdd-HHmmss"), overwrite: true);
        File.Delete(file);
        return true;
    }

    public static string? EnsurePluginDependency(string configDir)
    {
        var path = Path.Combine(configDir, "package.json");
        JsonObject root;
        if (File.Exists(path))
        {
            root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new InvalidOperationException($"{path} is not a JSON object");
            var declared = (root["dependencies"] as JsonObject)?.ContainsKey(PluginPackage) == true
                           || (root["devDependencies"] as JsonObject)?.ContainsKey(PluginPackage) == true;
            if (declared) return null;
        }
        else
        {
            root = new JsonObject();
        }

        if (root["dependencies"] is not JsonObject dependencies)
        {
            dependencies = new JsonObject();
            root["dependencies"] = dependencies;
        }
        dependencies[PluginPackage] = "latest";
        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine, new UTF8Encoding(false));
        return $"{PluginPackage} added to {path}; opencode installs it when it starts";
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
