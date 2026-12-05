using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Smoke.Data;
using Smoke.Notes;
using Smoke.Shortcuts;

namespace Smoke.Sync;

/// <summary>Which sections are synced and where they went. Stored in the KvStore under "sync".</summary>
public sealed class SyncConfig
{
    public List<string> Sections { get; set; } = new();
    public string? Owner { get; set; }
    public string Repo { get; set; } = "smoke-data";
    public string? LastPush { get; set; }
    public string? LastPull { get; set; }
}

/// <summary>
/// Copies chosen sections to a private GitHub repository and back. Each section is one JSON file under sections/.
/// The Vault is never synced: its secrets are encrypted with DPAPI for this Windows user only.
/// </summary>
public sealed class DataSync
{
    public const string ConfigKey = "sync";
    private const string NoGit = "Git is not installed. Install Git for Windows from https://git-scm.com, then connect again.";
    private const string Api = "https://api.github.com";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly NotesStore _notes;
    private readonly ShortcutStore _shortcuts;

    public DataSync(NotesStore notes, ShortcutStore shortcuts)
    {
        _notes = notes;
        _shortcuts = shortcuts;
    }

    public static SyncConfig LoadConfig()
    {
        var (value, _) = KvStore.Get(ConfigKey);
        return JsonSerializer.Deserialize<SyncConfig>(value.GetRawText()) ?? new SyncConfig();
    }

    public static void SaveConfig(SyncConfig config) =>
        KvStore.Put(ConfigKey, JsonSerializer.SerializeToElement(config));

    /// <summary>Every section that can be synced: notes, shortcuts and each stored data key except the sync settings.</summary>
    public static List<string> AvailableSections() =>
        new[] { "notes", "shortcuts" }.Concat(KvStore.All().Keys.Where(k => k != ConfigKey))
            .Distinct().OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>True when Git is installed. Its GitHub login is what Smoke uses.</summary>
    public static bool GitInstalled()
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git", "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
            if (git is null) return false;
            git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            return git.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>
    /// The GitHub login Git already has on this PC (Git Credential Manager). When there is none, Git opens its own GitHub sign-in.
    /// </summary>
    private static string Token()
    {
        Process git;
        try
        {
            git = Process.Start(new ProcessStartInfo("git", "credential fill")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            }) ?? throw new InvalidOperationException(NoGit);
        }
        catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(NoGit); }

        using (git)
        {
            git.StandardInput.Write("protocol=https\nhost=github.com\n\n");
            git.StandardInput.Close();
            var output = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            const string prefix = "password=";
            var password = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal));
            if (git.ExitCode != 0 || password is null || password.Length == prefix.Length)
                throw new InvalidOperationException("Git has no GitHub login on this PC. Sign in to GitHub when Git asks, then connect again.");
            return password[prefix.Length..];
        }
    }

    /// <summary>Finds the GitHub user for the token and creates the private data repository if it does not exist yet.</summary>
    public async Task<SyncConfig> ConnectAsync()
    {
        var token = Token();
        var (_, user) = await Call(token, HttpMethod.Get, "/user");
        var owner = user.GetProperty("login").GetString()!;
        var config = LoadConfig();
        var (status, _) = await Call(token, HttpMethod.Get, $"/repos/{owner}/{config.Repo}");
        if (status == HttpStatusCode.NotFound)
            await Call(token, HttpMethod.Post, "/user/repos",
                new { name = config.Repo, description = "Smoke data sync", @private = true, auto_init = true });
        config.Owner = owner;
        SaveConfig(config);
        return config;
    }

    public async Task<SyncConfig> PushAsync()
    {
        var token = Token();
        var config = RequireConnected(LoadConfig());
        foreach (var section in config.Sections)
        {
            var path = ContentsPath(config, section);
            var (status, existing) = await Call(token, HttpMethod.Get, path);
            var body = new Dictionary<string, object?>
            {
                ["message"] = $"Smoke sync: {section}",
                ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Export(section))),
            };
            if (status == HttpStatusCode.OK) body["sha"] = existing.GetProperty("sha").GetString();
            await Call(token, HttpMethod.Put, path, body);
        }
        config.LastPush = DateTime.UtcNow.ToString("o");
        SaveConfig(config);
        return config;
    }

    /// <summary>Applies the repository copy of each selected section. Notes and shortcuts are added or updated, data keys are replaced.</summary>
    public async Task<SyncConfig> PullAsync()
    {
        var token = Token();
        var config = RequireConnected(LoadConfig());
        foreach (var section in config.Sections)
        {
            var (status, file) = await Call(token, HttpMethod.Get, ContentsPath(config, section));
            if (status == HttpStatusCode.NotFound) continue;
            var base64 = file.GetProperty("content").GetString()!.Replace("\n", string.Empty);
            Import(section, Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
        }
        config.LastPull = DateTime.UtcNow.ToString("o");
        SaveConfig(config);
        return config;
    }

    private static SyncConfig RequireConnected(SyncConfig config)
    {
        if (string.IsNullOrEmpty(config.Owner)) throw new InvalidOperationException("Connect to GitHub first.");
        return config;
    }

    private static string ContentsPath(SyncConfig config, string section) =>
        $"/repos/{config.Owner}/{config.Repo}/contents/sections/{section}.json";

    private string Export(string section) => section switch
    {
        "notes" => JsonSerializer.Serialize(_notes.GetAll().ToList()),
        "shortcuts" => JsonSerializer.Serialize(_shortcuts.GetAll().ToList()),
        _ => KvStore.Get(section).Value.GetRawText(),
    };

    private void Import(string section, string text)
    {
        switch (section)
        {
            case "notes":
            {
                var notes = JsonSerializer.Deserialize<List<Note>>(text) ?? new List<Note>();
                var have = _notes.GetAll().Select(n => n.Id).ToHashSet();
                foreach (var n in notes) _notes.Upsert(have.Contains(n.Id) ? n.Id : null, n);
                break;
            }
            case "shortcuts":
            {
                var shortcuts = JsonSerializer.Deserialize<List<Smoke.Shortcuts.Shortcut>>(text) ?? new List<Smoke.Shortcuts.Shortcut>();
                var have = _shortcuts.GetAll().Select(s => s.Id).ToHashSet();
                foreach (var s in shortcuts)
                {
                    try
                    {
                        if (have.Contains(s.Id)) _shortcuts.Update(s.Id, s); else _shortcuts.Add(s);
                    }
                    catch { /* skip shortcuts that no longer validate */ }
                }
                break;
            }
            default:
                KvStore.Put(section, JsonSerializer.Deserialize<JsonElement>(text));
                break;
        }
    }

    /// <summary>Calls the GitHub REST API. A 404 is returned to the caller; other failures throw.</summary>
    private static async Task<(HttpStatusCode Status, JsonElement Body)> Call(string token, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, Api + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.ParseAdd("Smoke");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (body != null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            throw new InvalidOperationException($"GitHub answered {(int)response.StatusCode}: {(text.Length > 200 ? text[..200] : text)}");
        var json = string.IsNullOrWhiteSpace(text) ? default : JsonSerializer.Deserialize<JsonElement>(text);
        return (response.StatusCode, json);
    }
}
