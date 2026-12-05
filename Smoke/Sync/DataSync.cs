using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Smoke.Data;
using Smoke.Notes;
using Smoke.Shortcuts;

namespace Smoke.Sync;

public sealed record GitHubAccount(string Login, string Target);

/// <summary>The connected account and the chosen sections. Stored in the KvStore under "sync".</summary>
public sealed class SyncConfig
{
    public List<string> Sections { get; set; } = new();
    /// <summary>GitHub login of the connected account, or null when not connected.</summary>
    public string? Owner { get; set; }
    /// <summary>Credential Manager target that holds the connected account's token.</summary>
    public string? Target { get; set; }
    public string Repo { get; set; } = DataWorkspaces.SyncRepoName(DataWorkspaces.ActiveId, DataWorkspaces.ActiveName);
    public string? LastSync { get; set; }
    public Dictionary<string, SectionState> States { get; set; } = new();
}

/// <summary>What was last synced for a section: a hash of this PC's copy and the GitHub file's blob sha at that time.</summary>
public sealed class SectionState
{
    public string LocalHash { get; set; } = string.Empty;
    public string RemoteSha { get; set; } = string.Empty;
}

/// <summary>
/// Keeps chosen sections in a private GitHub repository, one JSON file per section, in step with this PC.
/// The token comes from the GitHub login already on this PC (Windows Credential Manager). The Vault is never synced.
/// </summary>
public sealed class DataSync
{
    public const string ConfigKey = "sync";
    private const string Api = "https://api.github.com";
    private const string NoGit = "Git is not installed. Install Git for Windows from https://git-scm.com, then try again.";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly Dictionary<string, (string Label, string Description)> Labels = new()
    {
        ["notes"] = ("Notes", "Your notes. Notes from both PCs are merged."),
        ["shortcuts"] = ("Shortcuts", "Shortcut links and their folders."),
        ["smoke.todos"] = ("Todos", "Todo lists and their reminders."),
        ["smoke.timers"] = ("Countdown timers", "Saved countdown timers."),
        ["smoke.stopwatches"] = ("Stopwatches", "Stopwatches and their laps."),
        ["smoke.clocks.zones"] = ("World clock zones", "Time zones shown on the Clocks page."),
        ["smoke.clocks.format"] = ("Clock format", "12 or 24 hour display."),
        ["smoke.clocks.tab"] = ("Clocks page tab", "The tab you last opened on the Clocks page."),
        ["smoke.http.saved"] = ("Saved HTTP requests", "Requests you saved on the HTTP page."),
        ["smoke.snippets"] = ("Snippets", "Saved text snippets."),
        ["smoke.topbar.shortcuts"] = ("Top bar shortcuts", "Shortcuts pinned to the top bar."),
        ["smoke.topbar.owners"] = ("Top bar icon owners", "Which section each top bar icon belongs to."),
        ["smoke.topbar.muted"] = ("Muted top bar icons", "Top bar icons whose notifications are muted."),
        ["smoke.usage"] = ("Claude usage", "Last usage numbers reported to Smoke."),
        ["smoke.smtp.form"] = ("SMTP form", "The SMTP form as you last left it."),
        ["smoke.smtp.profiles"] = ("SMTP profiles", "Saved SMTP profiles. Includes passwords."),
        ["smoke.smtp.active"] = ("Active SMTP profile", "The SMTP profile selected last."),
        ["smoke.gear.params"] = ("Gear studio parameters", "Parameters used in the Gear studio."),
        ["smoke.bankCards"] = ("Bank cards", "Bank card details, stored in plain text in your private repository."),
        ["smoke.prayer.cards"] = ("Prayer times", "Prayer time locations."),
        ["smoke.lan"] = ("LAN access", "Which sections are shared on the local network. Often differs between PCs."),
        ["gitlab.mrs"] = ("GitLab merge requests", "Last loaded merge request list."),
        ["smoke.nav.favorites"] = ("Left panel favourites", "Sections you starred in the left panel."),
        ["smoke.nav.hidden"] = ("Hidden left panel sections", "Sections you hid from the left panel."),
        ["smoke.timetracker.local"] = ("Time tracker", "Today's work and break timer."),
        ["smoke.prayer"] = ("Prayer location (single)", "The one prayer location saved before there were several. Still used when no prayer cards are saved."),
    };

    private readonly NotesStore _notes;
    private readonly ShortcutStore _shortcuts;

    public DataSync(NotesStore notes, ShortcutStore shortcuts)
    {
        _notes = notes;
        _shortcuts = shortcuts;
    }

    /// <summary>Sections changed on both sides in the last run. They are reported and not overwritten.</summary>
    public List<string> Conflicts { get; private set; } = new();

    /// <summary>Why the last run failed, or null.</summary>
    public string? LastError { get; private set; }

    public static SyncConfig LoadConfig()
    {
        var (value, _) = KvStore.Get(ConfigKey);
        return JsonSerializer.Deserialize<SyncConfig>(value.GetRawText()) ?? new SyncConfig();
    }

    public static void SaveConfig(SyncConfig config) =>
        KvStore.Put(ConfigKey, JsonSerializer.SerializeToElement(config));

    /// <summary>Every section that can be synced: notes, shortcuts and each stored data key except the sync settings.</summary>
    public static List<string> AvailableSections() =>
        new[] { "notes", "shortcuts" }.Concat(KvStore.All().Keys.Where(k => k != ConfigKey && !LocalOnly(k)))
            .Distinct().OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The gallery keeps its own data on this PC (the folder setting and the albums in the library folder), so it is never synced.</summary>
    public static bool LocalOnly(string section) => section.StartsWith("smoke.gallery.", StringComparison.OrdinalIgnoreCase);

    public static (string Label, string Description) Describe(string section) =>
        Labels.TryGetValue(section, out var d) ? d : (section, "Stored data.");

    /// <summary>True when Git is installed. Its sign-in is what puts a GitHub login on the PC.</summary>
    public static bool GitInstalled()
    {
        try
        {
            using var git = StartGit("--version");
            git.StandardInput.Close();
            git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            return git.ExitCode == 0;
        }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>GitHub logins found on this PC. Each one is checked against GitHub, so only working logins are listed.</summary>
    public static async Task<List<GitHubAccount>> AccountsAsync()
    {
        var found = new Dictionary<string, GitHubAccount>(StringComparer.OrdinalIgnoreCase);
        foreach (var cred in WindowsCredentials.GitHub())
        {
            try
            {
                var (_, user) = await Call(cred.Secret, HttpMethod.Get, "/user");
                var login = user.GetProperty("login").GetString()!;
                found.TryAdd(login, new GitHubAccount(login, cred.Target));
            }
            catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException) { /* expired or revoked token */ }
        }
        return found.Values.OrderBy(a => a.Login, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Starts Git's GitHub sign-in. When no login exists yet, Git Credential Manager shows its own sign-in window.</summary>
    public static async Task SignInAsync()
    {
        using var git = StartGit("credential fill");
        await git.StandardInput.WriteAsync("protocol=https\nhost=github.com\n\n");
        git.StandardInput.Close();
        await git.StandardOutput.ReadToEndAsync();
        await git.WaitForExitAsync();
        if (git.ExitCode != 0) throw new InvalidOperationException("Git could not sign in to GitHub.");
    }

    /// <summary>Connects this PC to the account behind the given credential, creating the data repository if needed, then syncs.</summary>
    public async Task ConnectAsync(string target)
    {
        var token = TokenFor(target);
        var (_, user) = await Call(token, HttpMethod.Get, "/user");
        var owner = user.GetProperty("login").GetString()!;

        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            var (status, _) = await Call(token, HttpMethod.Get, $"/repos/{owner}/{config.Repo}");
            if (status == HttpStatusCode.NotFound)
                await Call(token, HttpMethod.Post, "/user/repos",
                    new { name = config.Repo, description = "Smoke data sync", @private = true, auto_init = true });
            config.Owner = owner;
            config.Target = target;
            config.States = new();
            config.LastSync = null;
            SaveConfig(config);
            Conflicts = new();
            LastError = null;
        }
        finally { Gate.Release(); }
        await SyncAsync();
    }

    public async Task DisconnectAsync()
    {
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            config.Owner = null;
            config.Target = null;
            config.States = new();
            config.LastSync = null;
            SaveConfig(config);
            Conflicts = new();
            LastError = null;
        }
        finally { Gate.Release(); }
    }

    public async Task SetSectionsAsync(List<string> sections)
    {
        await Gate.WaitAsync();
        try
        {
            var available = AvailableSections();
            var config = LoadConfig();
            config.Sections = sections.Where(s => available.Contains(s) && !LocalOnly(s)).Distinct().ToList();
            SaveConfig(config);
        }
        finally { Gate.Release(); }
        await SyncAsync();
    }

    /// <summary>
    /// Brings every chosen section up to date with its GitHub file. Runs on a timer and after each change to the settings.
    /// A change on one side is copied to the other. A section changed on both sides is listed in Conflicts and left alone.
    /// </summary>
    public async Task SyncAsync()
    {
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            if (string.IsNullOrEmpty(config.Owner) || config.Sections.Count == 0) return;
            if (string.IsNullOrEmpty(config.Target))
            {
                LastError = "This PC is not linked to a GitHub login. Disconnect, then connect again.";
                return;
            }
            var token = TokenFor(config.Target);
            var conflicts = new List<string>();

            foreach (var section in config.Sections.Where(s => !LocalOnly(s)))
            {
                var local = Export(section);
                var localHash = Hash(local);
                var (status, file) = await Call(token, HttpMethod.Get, ContentsPath(config, section));
                config.States.TryGetValue(section, out var state);

                if (status == HttpStatusCode.NotFound)
                {
                    var sha = await PutFile(token, config, section, local, null);
                    Record(config, section, localHash, sha);
                    continue;
                }

                var remoteSha = file.GetProperty("sha").GetString()!;
                var remoteText = Decode(file);

                if (state is null)
                {
                    // First link on this PC: GitHub's copy is taken unless the two already match.
                    if (Hash(remoteText) != localHash) Import(section, remoteText);
                    Record(config, section, Hash(Export(section)), remoteSha);
                    continue;
                }

                var remoteChanged = remoteSha != state.RemoteSha;
                var localChanged = localHash != state.LocalHash;
                if (!remoteChanged && !localChanged) continue;

                if (!remoteChanged)
                {
                    var sha = await PutFile(token, config, section, local, remoteSha);
                    Record(config, section, localHash, sha);
                }
                else if (!localChanged)
                {
                    Import(section, remoteText);
                    Record(config, section, Hash(Export(section)), remoteSha);
                }
                else conflicts.Add(section);
            }

            Conflicts = conflicts;
            LastError = null;
            config.LastSync = DateTime.UtcNow.ToString("o");
            SaveConfig(config);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
        finally { Gate.Release(); }
    }

    private static void Record(SyncConfig config, string section, string localHash, string remoteSha)
    {
        config.States[section] = new SectionState { LocalHash = localHash, RemoteSha = remoteSha };
        SaveConfig(config);
    }

    private static string TokenFor(string target) =>
        WindowsCredentials.GitHub().FirstOrDefault(c => c.Target == target)?.Secret
        ?? throw new InvalidOperationException("This GitHub login is no longer on this PC. Reload the account list and connect again.");

    private static Process StartGit(string args)
    {
        try
        {
            return Process.Start(new ProcessStartInfo("git", args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            }) ?? throw new InvalidOperationException(NoGit);
        }
        catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(NoGit); }
    }

    private static string ContentsPath(SyncConfig config, string section) =>
        $"/repos/{config.Owner}/{config.Repo}/contents/sections/{section}.json";

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Decode(JsonElement file) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(file.GetProperty("content").GetString()!.Replace("\n", string.Empty)));

    private static async Task<string> PutFile(string token, SyncConfig config, string section, string text, string? sha)
    {
        var body = new Dictionary<string, object?>
        {
            ["message"] = $"Smoke sync: {section}",
            ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(text)),
        };
        if (sha != null) body["sha"] = sha;
        var (_, result) = await Call(token, HttpMethod.Put, ContentsPath(config, section), body);
        return result.GetProperty("content").GetProperty("sha").GetString()!;
    }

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
