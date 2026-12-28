using System.Diagnostics;
using System.IO;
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

/// <summary>A workspace in the shared data repository's workspace list.</summary>
public sealed class RemoteWorkspace
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

/// <summary>The workspace list, stored as workspaces.json at the root of the data repository.</summary>
internal sealed class RemoteRegistry
{
    public List<RemoteWorkspace> Workspaces { get; set; } = new();
}

/// <summary>What to do with a section the first time this PC links it. Anything that could lose data is a choice.</summary>
public enum FirstLinkAction { Nothing, TakeGitHub, PushLocal, Merge, Choose }

/// <summary>The account and the chosen sections of one workspace. Stored in that workspace's KvStore under "sync".</summary>
public sealed class SyncConfig
{
    public List<string> Sections { get; set; } = new();
    /// <summary>False until the user has ticked sections themselves. Until then every section worth syncing is
    /// synced, so a newly linked workspace does not sit there sending nothing (issue #36).</summary>
    public bool SectionsChosen { get; set; }
    /// <summary>GitHub login of the connected account, or null when not connected.</summary>
    public string? Owner { get; set; }
    /// <summary>Credential Manager target that holds the connected account's token.</summary>
    public string? Target { get; set; }
    /// <summary>Only set on a workspace that synced to its own repository before the shared repository. Migration clears it.</summary>
    public string? Repo { get; set; }
    public string? LastSync { get; set; }
    public Dictionary<string, SectionState> States { get; set; } = new();
}

/// <summary>What was last synced for a section: a hash of this PC's copy and the GitHub file's blob sha at that time.</summary>
public sealed class SectionState
{
    public string LocalHash { get; set; } = string.Empty;
    public string RemoteSha { get; set; } = string.Empty;
    /// <summary>Whether that remote copy is stored encrypted, so an unchanged section need not be downloaded to check.</summary>
    public bool Sealed { get; set; }
}

/// <summary>
/// Keeps chosen sections in one private GitHub repository. Every workspace of the account is a folder in it,
/// listed in workspaces.json, and each PC loads one of them. The token comes from the GitHub login already on
/// this PC (Windows Credential Manager). The Vault is never synced.
/// </summary>
public sealed partial class DataSync
{
    public const string ConfigKey = "sync";
    private const string Api = "https://api.github.com";
    private const string NoGit = "Git is not installed. Install Git for Windows from https://git-scm.com, then try again.";
    private const string RegistryFile = "workspaces.json";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions RegistryOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    private static readonly Dictionary<string, (string Label, string Description)> Labels = new()
    {
        ["notes"] = ("Notes", "Your notes. Notes from both PCs are merged."),
        ["notes.deleted"] = ("Deleted notes", "Notes you deleted, so they stay deleted on the other PC too. Travel with the notes."),
        ["shortcuts"] = ("Shortcuts", "Shortcut links and their folders."),
        ["shortcuts.folders"] = ("Shortcut folders", "The folder names used on the Shortcuts page. Travel with the shortcuts."),
        ["shortcuts.deleted"] = ("Deleted shortcuts", "Shortcuts you deleted, so they stay deleted on the other PC too. Travel with the shortcuts."),
        ["smoke.multitask"] = ("Multitask pages", "The Multitask page: which Smoke pages sit side by side in each of its layouts."),
        ["smoke.turns"] = ("Turns", "Turn-taking: the people, the rotations and their history."),
        ["smoke.todos"] = ("Todos", "Todo lists and their reminders."),
        ["smoke.timers"] = ("Countdown timers", "Saved countdown timers."),
        ["smoke.stopwatches"] = ("Stopwatches", "Stopwatches and their laps."),
        ["smoke.clocks.zones"] = ("World clock zones", "Time zones shown on the Clocks page."),
        ["smoke.clocks.format"] = ("Clock format", "12 or 24 hour display."),
        ["smoke.clocks.tab"] = ("Clocks page tab", "The tab you last opened on the Clocks page."),
        ["smoke.http.saved"] = ("Saved HTTP requests", "Requests you saved on the HTTP page."),
        ["smoke.snippets"] = ("Snippets", "Saved text snippets."),
        ["smoke.topbar.shortcuts"] = ("Top bar shortcuts", "Shortcuts pinned to the top bar."),
        ["smoke.topbar.align"] = ("Top bar shortcut position", "Whether pinned shortcuts sit at the left, centre or right of the top bar."),
        ["smoke.topbar.owners"] = ("Top bar icon owners", "Which section each top bar icon belongs to."),
        ["smoke.topbar.muted"] = ("Muted top bar icons", "Top bar icons whose notifications are muted."),
        ["smoke.topbar.strip"] = ("Top bar items", "What the top bar shows beside the shortcuts."),
        ["smoke.topbar.clock"] = ("Top bar date and time", "How the date and time look in the top bar and the dock."),
        ["smoke.topbar.hidden"] = ("Hidden top bar icons", "Top bar icons hidden one at a time by right-clicking them."),
        ["smoke.usage"] = ("Claude usage", "Last usage numbers reported to Smoke."),
        ["smoke.smtp.form"] = ("SMTP form", "The SMTP form as you last left it."),
        ["smoke.smtp.profiles"] = ("SMTP profiles", "Saved SMTP profiles. Includes passwords."),
        ["smoke.smtp.active"] = ("Active SMTP profile", "The SMTP profile selected last."),
        ["smoke.gear.params"] = ("Gear studio parameters", "Parameters used in the Gear studio."),
        ["smoke.bankCards"] = ("Bank cards", "Bank card details, stored in your private repository."),
        ["smoke.prayer.cards"] = ("Prayer times", "Prayer time locations."),
        ["smoke.lan"] = ("LAN access", "Which sections are shared on the local network. Often differs between PCs."),
        ["gitlab.mrs"] = ("GitLab merge requests", "Last loaded merge request list."),
        ["smoke.nav.favorites"] = ("Left panel favourites", "Sections you starred in the left panel."),
        ["smoke.nav.hidden"] = ("Hidden left panel sections", "Sections you hid from the left panel."),
        ["smoke.timetracker.local"] = ("Time tracker", "Today's work and break timer."),
        ["smoke.trash"] = ("Trash", "Deleted items that can still be restored, with the encrypted value of deleted secrets."),
        ["smoke.notifications"] = ("Notification history", "The notifications Smoke has shown."),
        ["smoke.vault"] = ("Vault", "Every saved secret, still encrypted. Replaces the whole vault of the workspace it is copied into."),
        ["smoke.prayer"] = ("Prayer location (single)", "The one prayer location saved before there were several. Still used when no prayer cards are saved."),
    };

    // Labels of Smoke-only sections are added in DataSync.SmokeOnly.cs. SmokePublic has no implementation, so the call
    // is removed there.
    static partial void AddSmokeOnlyLabels(Dictionary<string, (string Label, string Description)> labels);

    static DataSync() => AddSmokeOnlyLabels(Labels);

    private readonly NotesStore _notes;
    private readonly ShortcutStore _shortcuts;

    public DataSync(NotesStore notes, ShortcutStore shortcuts)
    {
        _notes = notes;
        _shortcuts = shortcuts;
    }

    /// <summary>Sections changed on both sides, or first linked with differing content. They are reported and not overwritten.</summary>
    public List<string> Conflicts { get; private set; } = new();

    /// <summary>Why the last run failed, or null.</summary>
    public string? LastError { get; private set; }

    /// <summary>The sync settings of the active workspace, with the PC's GitHub account.</summary>
    public static SyncConfig LoadConfig()
    {
        var (value, _) = KvStore.Get(ConfigKey);
        var config = JsonSerializer.Deserialize<SyncConfig>(value.GetRawText()) ?? new SyncConfig();
        (config.Owner, config.Target) = DataWorkspaces.GitHubAccount();
        return config;
    }

    /// <summary>Saves the active workspace's settings. The GitHub account is saved for the PC, not the workspace.</summary>
    public static void SaveConfig(SyncConfig config)
    {
        DataWorkspaces.SetGitHubAccount(config.Owner, config.Target);
        KvStore.Put(ConfigKey, JsonSerializer.SerializeToElement(Stored(config)));
    }

    /// <summary>The part of the settings that belongs to one workspace: its sections and sync state, never the account.</summary>
    private static SyncConfig Stored(SyncConfig config) => new()
    {
        Sections = config.Sections,
        SectionsChosen = config.SectionsChosen,
        States = config.States,
        LastSync = config.LastSync,
        Repo = config.Repo,
    };

    /// <summary>Every section that can be synced: notes, shortcuts and each stored data key except the sync settings.</summary>
    public static List<string> AvailableSections() =>
        new[] { "notes", "shortcuts" }.Concat(KvStore.All().Keys.Where(k => k != ConfigKey && !LocalOnly(k)))
            .Distinct().OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// What this workspace actually syncs: the user's own choice once they have made one, and everything
    /// available until then. Sections holding passwords or card details are left out of the default and
    /// still need turning on deliberately.
    /// </summary>
    public static List<string> EffectiveSections(SyncConfig config) =>
        config.SectionsChosen
            ? config.Sections.Where(s => !LocalOnly(s)).ToList()
            : AvailableSections().Where(s => !Sensitive(s)).ToList();

    /// <summary>
    /// The keys that name a place on this PC: the gallery's folder settings and albums, the top bar's place on the
    /// screen, the JSON page's list of opened files and its pins, the file plans' absolute paths, the downloads with their
    /// folders and half-finished files, and the ShareIt
    /// history, which names the machines on this LAN and what they were handed. They mean nothing in another workspace
    /// or on another machine, so they are neither synced nor transferred. Everything is named exactly, because the
    /// other <c>smoke.topbar.*</c> keys (muted owners, hidden icons, app tokens) do travel with a workspace.
    /// </summary>
    public static bool MachineLocal(string key) =>
        key.StartsWith("smoke.gallery.", StringComparison.OrdinalIgnoreCase) ||
        key is "smoke.topbar" or "smoke.json.pins" or "smoke.json.links" or Smoke.ShareIt.ShareItStore.Key ||
        key == Smoke.Files.FilePlanStore.Key || key == Smoke.Storage.RootDocuments.DownloadsKey;

    /// <summary>
    /// What the GitHub sync must not offer as a section of its own: either it belongs to this PC (<see
    /// cref="MachineLocal"/>), or GitHub already carries it inside the <c>notes</c> and <c>shortcuts</c> sections whose
    /// text is built from the store objects, which makes the keys behind them an implementation detail. The trash, the notification
    /// history and the vault (<see cref="Smoke.Storage.RootDocuments.Private"/>) never leave this PC either. A workspace
    /// transfer uses <see cref="MachineLocal"/> instead, so the deletions and folder names do travel with their parent.
    /// </summary>
    public static bool LocalOnly(string section) => MachineLocal(section) || Smoke.Storage.RootDocuments.SubKey(section)
        || Smoke.Storage.RootDocuments.Private(section);

    /// <summary>Sections that hold passwords or card details. They are off unless the user turns them on, and the settings page asks first.</summary>
    public static bool Sensitive(string section) => section is "smoke.smtp.profiles" or "smoke.bankCards";

    public static (string Label, string Description) Describe(string section) =>
        Labels.TryGetValue(section, out var d) ? d : (section, "Stored data.");

    /// <summary>True when Git is installed. Its sign-in is what puts a GitHub login on the PC.</summary>
    public static bool GitInstalled()
    {
        try
        {
            using var git = StartGit("--version");
            git.StandardInput.Close();
            if (!git.WaitForExit(5000))
            {
                git.Kill();
                return false;
            }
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
            var previous = config.Owner;
            var (status, _) = await Call(token, HttpMethod.Get, $"/repos/{owner}/{DataWorkspaces.SyncRepo}");
            if (status == HttpStatusCode.NotFound)
                await Call(token, HttpMethod.Post, "/user/repos",
                    new { name = DataWorkspaces.SyncRepo, description = "Smoke data sync", @private = true, auto_init = true });
            config.Owner = owner;
            config.Target = target;
            SaveConfig(config);
            // Reconnecting the same account keeps what each workspace last synced, so nothing is compared again.
            if (!string.Equals(previous, owner, StringComparison.OrdinalIgnoreCase)) { ResetAllSyncState(); SyncCrypto.Unknown(); }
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
            SaveConfig(config);
            ResetAllSyncState();
            SyncCrypto.Unknown();
            Conflicts = new();
            LastError = null;
        }
        finally { Gate.Release(); }
    }

    /// <summary>Sets the synced sections. A sensitive section that is newly turned on must be listed in <paramref name="confirmed"/>.</summary>
    public async Task SetSectionsAsync(List<string> sections, List<string> confirmed)
    {
        await Gate.WaitAsync();
        try
        {
            var available = AvailableSections();
            var config = LoadConfig();
            var unconfirmed = sections.FirstOrDefault(s => Sensitive(s) && !config.Sections.Contains(s) && !confirmed.Contains(s));
            if (unconfirmed is not null)
                throw new InvalidOperationException($"{Describe(unconfirmed).Label} holds passwords or card details and needs your confirmation before it is synced.");
            config.Sections = sections.Where(s => available.Contains(s) && !LocalOnly(s)).Distinct().ToList();
            // From here on the list is theirs: unticking everything means nothing is synced.
            config.SectionsChosen = true;
            SaveConfig(config);
        }
        finally { Gate.Release(); }
        // The choice is saved. The sync runs in the background so the settings page does not wait for GitHub.
        _ = SyncAsync();
    }

    /// <summary>
    /// Unlocks this PC with the passphrase. If the repository has no encryption yet, creates it with this passphrase
    /// (the data is then encrypted at the next sync).
    /// </summary>
    public async Task SetPassphraseAsync(string passphrase)
    {
        if (string.IsNullOrEmpty(passphrase)) throw new InvalidOperationException("Enter a passphrase.");
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            if (string.IsNullOrEmpty(config.Owner)) throw new InvalidOperationException("Connect a GitHub account first.");
            var token = TokenFor(config.Target);
            var owner = config.Owner;
            var repoKey = $"{owner}/{DataWorkspaces.SyncRepo}";
            var (status, file) = await Call(token, HttpMethod.Get, Contents(owner, DataWorkspaces.SyncRepo, SyncCrypto.RecordFile));
            if (status == HttpStatusCode.NotFound)
            {
                // A new passphrase cannot open data that was encrypted with a record which has since vanished, so refuse.
                if (SyncCrypto.WasSeen(repoKey))
                    throw new InvalidOperationException("The encryption record is missing on GitHub. Restore crypto.json in smoke-data before unlocking; a new passphrase cannot open the existing data.");
                var record = SyncCrypto.CreateRecord(passphrase);
                var body = new Dictionary<string, object?>
                {
                    ["message"] = "Smoke: encryption",
                    ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(record)),
                };
                var (saved, _) = await Call(token, HttpMethod.Put, Contents(owner, DataWorkspaces.SyncRepo, SyncCrypto.RecordFile), body);
                if (saved is not HttpStatusCode.OK and not HttpStatusCode.Created)
                    throw new InvalidOperationException("GitHub did not save the encryption record. Try again.");
                return;
            }
            var stored = await ReadStoredAsync(token, owner, DataWorkspaces.SyncRepo, file);
            if (!SyncCrypto.Unlock(passphrase, stored))
                throw new InvalidOperationException("That passphrase does not open the data on GitHub.");
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Brings every chosen section of the active workspace up to date with its folder in the data repository.
    /// Runs on a timer and after each change to the settings. A change on one side is copied to the other.
    /// A section changed on both sides is listed in Conflicts and left alone until the user picks a side.
    /// </summary>
    public async Task SyncAsync()
    {
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            if (string.IsNullOrEmpty(config.Owner)) return;
            if (string.IsNullOrEmpty(config.Target))
            {
                LastError = "This PC is not linked to a GitHub login. Disconnect, then connect again.";
                return;
            }
            var token = TokenFor(config.Target);
            var owner = config.Owner;
            await RefreshCryptoAsync(token, owner);
            if (SyncCrypto.Current == SyncCrypto.Mode.Locked)
            {
                LastError = SyncCrypto.LockedMessage;
                return;
            }
            await MigrateAsync(config, token);

            var remoteId = DataWorkspaces.ActiveRemoteId;
            if (remoteId is null)
            {
                Conflicts = new();
                LastError = "This workspace is not linked to a GitHub workspace yet. Connect it in Settings > Workspaces.";
                return;
            }
            var (items, _) = await ReadRegistryAsync(token, owner);
            if (items.All(i => i.Id != remoteId))
            {
                // The GitHub copy is gone (for example the repository was deleted). The local data stays; the link is dropped.
                DataWorkspaces.SetRemoteId(DataWorkspaces.ActiveId, null);
                Conflicts = new();
                LastError = "The GitHub copy of this workspace is gone. Connect it again in Settings > Workspaces.";
                return;
            }
            var sections = EffectiveSections(config);
            if (sections.Count == 0) return;

            var conflicts = new List<string>();
            // One listing of the sections folder gives every file's sha, so a section that did not change on GitHub
            // is not downloaded: the contents API puts the whole file in every response, so reading each section on
            // every tick was sending the notes file up and down every minute.
            var remoteFiles = await ListFilesAsync(token, owner, DataWorkspaces.SyncRepo, $"workspaces/{remoteId}/sections");
            foreach (var section in sections)
            {
                var local = Export(section);
                var localHash = Hash(local);
                var path = SectionPath(remoteId, section);
                config.States.TryGetValue(section, out var state);

                var remoteSha = remoteFiles.FirstOrDefault(f => f.Name == section + ".json").Sha;
                if (remoteSha is null)
                {
                    var sha = await PutFile(token, owner, path, local, null, $"Smoke sync: {section}");
                    Record(config, section, localHash, sha, SealedAfterWrite);
                    continue;
                }

                if (state is null)
                {
                    var storedText = await ReadStoredTextAsync(token, owner, path);
                    var remoteText = SyncCrypto.Open(storedText);
                    var action = FirstLink(section, local, remoteText);
                    if (action == FirstLinkAction.Choose)
                    {
                        conflicts.Add(section);
                        continue;
                    }
                    await Adopt(token, owner, config, section, path, action, local, remoteText, remoteSha, SyncCrypto.IsSealed(storedText));
                    continue;
                }

                var remoteChanged = remoteSha != state.RemoteSha;
                var localChanged = localHash != state.LocalHash;
                if (!remoteChanged && !localChanged)
                {
                    // Once encryption is on, a file still stored as plain text is rewritten encrypted. The state
                    // remembers that the copy is sealed, so this reads GitHub once per file and not on every tick.
                    if (SyncCrypto.Current == SyncCrypto.Mode.Unlocked && !state.Sealed)
                    {
                        var storedText = await ReadStoredTextAsync(token, owner, path);
                        var sha = SyncCrypto.IsSealed(storedText)
                            ? remoteSha
                            : await PutFile(token, owner, path, local, remoteSha, $"Smoke sync: {section}");
                        Record(config, section, localHash, sha, true);
                    }
                    continue;
                }

                if (!remoteChanged)
                {
                    var sha = await PutFile(token, owner, path, local, remoteSha, $"Smoke sync: {section}");
                    Record(config, section, localHash, sha, SealedAfterWrite);
                }
                else if (!localChanged)
                {
                    var storedText = await ReadStoredTextAsync(token, owner, path);
                    var stored = Import(section, SyncCrypto.Open(storedText), local);
                    Record(config, section, Hash(stored), remoteSha, SyncCrypto.IsSealed(storedText));
                }
                else if (Mergeable(section))
                {
                    var storedText = await ReadStoredTextAsync(token, owner, path);
                    await MergeSection(token, owner, config, section, path, local, SyncCrypto.Open(storedText), remoteSha, SyncCrypto.IsSealed(storedText));
                }
                else conflicts.Add(section);
            }

            Conflicts = conflicts;
            LastError = null;
            config.LastSync = DateTime.UtcNow.ToString("o");
            SaveConfig(config);
        }
        catch (SyncRetryException) { /* changed mid-sync: the next run picks it up */ }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Decides a section the first time this PC links it, from the two texts alone. Only the Choose case needs the user.
    /// A side that is empty never overwrites the other, and notes and shortcuts are merged by id.
    /// </summary>
    public static FirstLinkAction FirstLink(string section, string local, string remote)
    {
        if (Hash(local) == Hash(remote)) return FirstLinkAction.Nothing;
        if (IsEmpty(section, remote)) return FirstLinkAction.PushLocal;
        if (IsEmpty(section, local)) return FirstLinkAction.TakeGitHub;
        return Mergeable(section) ? FirstLinkAction.Merge : FirstLinkAction.Choose;
    }

    /// <summary>Settles a section that was listed as a conflict: keeps GitHub's copy or this PC's copy.</summary>
    public async Task ResolveAsync(string section, bool useGitHub)
    {
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            var (token, owner) = Account(config);
            var remoteId = DataWorkspaces.ActiveRemoteId ?? throw new InvalidOperationException("This workspace is not linked to GitHub.");
            if (!EffectiveSections(config).Contains(section)) throw new InvalidOperationException("That section is not synced.");

            var path = SectionPath(remoteId, section);
            var (status, file) = await Call(token, HttpMethod.Get, Contents(owner, DataWorkspaces.SyncRepo, path));
            var remoteSha = status == HttpStatusCode.NotFound ? null : file.GetProperty("sha").GetString();
            if (useGitHub && remoteSha != null)
            {
                var storedText = await ReadStoredAsync(token, owner, DataWorkspaces.SyncRepo, file);
                var stored = Import(section, SyncCrypto.Open(storedText), Export(section));
                Record(config, section, Hash(stored), remoteSha, SyncCrypto.IsSealed(storedText));
            }
            else
            {
                var local = Export(section);
                var sha = await PutFile(token, owner, path, local, remoteSha, $"Smoke sync: {section}");
                Record(config, section, Hash(local), sha, SealedAfterWrite);
            }
            Conflicts = Conflicts.Where(c => c != section).ToList();
            LastError = null;
        }
        finally { Gate.Release(); }
    }

    /// <summary>The GitHub workspaces of the connected account.</summary>
    public async Task<List<RemoteWorkspace>> ListWorkspacesAsync()
    {
        var (token, owner) = Account(LoadConfig());
        var (items, _) = await ReadRegistryAsync(token, owner);
        return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Makes a GitHub workspace the one this PC uses. A workspace already loaded here is opened. Otherwise a local
    /// workspace is created and its sections are filled from GitHub by the first sync, so nothing is overwritten.
    /// Returns the local workspace id. The caller restarts Smoke into it.
    /// </summary>
    public async Task<string> LoadAsync(string remoteId)
    {
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            var (token, owner) = Account(config);
            var (items, _) = await ReadRegistryAsync(token, owner);
            var remote = items.FirstOrDefault(i => i.Id == remoteId) ?? throw new InvalidOperationException("That workspace is not on GitHub.");

            var loaded = DataWorkspaces.FindByRemoteId(remoteId);
            if (loaded is not null)
            {
                DataWorkspaces.SetActive(loaded.Id);
                return loaded.Id;
            }

            var local = DataWorkspaces.AddLinked(remote.Name, remoteId);
            var sections = (await ListFilesAsync(token, owner, DataWorkspaces.SyncRepo, $"workspaces/{remoteId}/sections"))
                .Select(f => Path.GetFileNameWithoutExtension(f.Name))
                .Where(s => s.Length > 0 && !LocalOnly(s))
                .ToList();
            WriteConfigFor(local.Id, new SyncConfig { Owner = owner, Target = config.Target, Sections = sections });
            DataWorkspaces.SetActive(local.Id);
            return local.Id;
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Creates a workspace on GitHub and a local workspace linked to it. The new workspace takes the active workspace's
    /// sections and is not switched to; its data goes up the first time it is used on this PC.
    /// </summary>
    public async Task CreateAsync(string name)
    {
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            var (token, owner) = Account(config);
            var id = await AddRemoteAsync(token, owner, CleanName(name), uniquify: false);
            var local = DataWorkspaces.AddLinked(CleanName(name), id);
            WriteConfigFor(local.Id, new SyncConfig { Sections = config.Sections.ToList() });
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Links a local workspace that is not on GitHub yet. Its data is then matched with the chosen GitHub workspace by
    /// the first-link rules (notes and shortcuts merge by id, other sections with different data are reported), or,
    /// with no remoteId, it becomes a new GitHub workspace named newName. The sync runs now when it is the active
    /// workspace and otherwise when it is used on this PC.
    /// </summary>
    public async Task LinkAsync(string localId, string? remoteId, string? newName)
    {
        await Gate.WaitAsync();
        try
        {
            var (token, owner) = Account(LoadConfig());
            var local = DataWorkspaces.All().FirstOrDefault(w => w.Id == localId)
                ?? throw new InvalidOperationException("That workspace does not exist.");
            var (items, _) = await ReadRegistryAsync(token, owner);
            if (local.RemoteId is not null && items.Any(i => i.Id == local.RemoteId))
                throw new InvalidOperationException("This workspace is already on GitHub.");
            if (remoteId is null)
            {
                remoteId = await AddRemoteAsync(token, owner, CleanName(newName ?? local.Name), uniquify: false);
            }
            else
            {
                if (items.All(i => i.Id != remoteId)) throw new InvalidOperationException("That workspace is not on GitHub.");
                var other = DataWorkspaces.FindByRemoteId(remoteId);
                if (other is not null && other.Id != localId)
                    throw new InvalidOperationException($"That GitHub workspace is already used by '{other.Name}' on this PC.");
            }
            DataWorkspaces.SetRemoteId(localId, remoteId);
            ResetSyncState(localId);
            Conflicts = new();
            LastError = null;
        }
        finally { Gate.Release(); }
        if (localId == DataWorkspaces.ActiveId) await SyncAsync();
    }

    /// <summary>Renames a GitHub workspace, and the local workspace that is linked to it.</summary>
    public async Task RenameAsync(string remoteId, string name)
    {
        var clean = CleanName(name);
        await Gate.WaitAsync();
        try
        {
            var (token, owner) = Account(LoadConfig());
            await WriteRegistryAsync(token, owner, items =>
            {
                var item = items.FirstOrDefault(i => i.Id == remoteId) ?? throw new InvalidOperationException("That workspace is not on GitHub.");
                if (items.Any(i => i.Id != remoteId && string.Equals(i.Name, clean, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"A workspace named '{clean}' already exists on GitHub.");
                if (item.Name == clean) return false;
                item.Name = clean;
                return true;
            });
            DataWorkspaces.RenameLinked(remoteId, clean);
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Removes a GitHub workspace from the list and deletes its files. It disappears for every PC; a PC that has it
    /// loaded reports that it was deleted. The local workspace on this PC linked to it is deleted too, except Default,
    /// which only loses its link. The active workspace is refused first, so nothing is deleted half way.
    /// </summary>
    public async Task DeleteAsync(string remoteId)
    {
        await Gate.WaitAsync();
        try
        {
            var (token, owner) = Account(LoadConfig());
            var (items, _) = await ReadRegistryAsync(token, owner);
            if (items.All(i => i.Id != remoteId)) throw new InvalidOperationException("That workspace is not on GitHub.");
            var local = DataWorkspaces.FindByRemoteId(remoteId);
            if (local != null && local.Id == DataWorkspaces.ActiveId)
                throw new InvalidOperationException("Switch to another workspace before deleting this one from GitHub.");
            // Files first, then the list entry: if a file fails, the workspace stays listed and can be deleted again.
            foreach (var file in await ListFilesAsync(token, owner, DataWorkspaces.SyncRepo, $"workspaces/{remoteId}/sections"))
                await DeleteFileAsync(token, owner, DataWorkspaces.SyncRepo, $"workspaces/{remoteId}/sections/{file.Name}", file.Sha);
            await WriteRegistryAsync(token, owner, list => list.RemoveAll(i => i.Id == remoteId) > 0);
            if (local != null && local.Id != DataWorkspaces.DefaultId) DataWorkspaces.Delete(local.Id);
            DataWorkspaces.UnlinkRemote(remoteId);
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Moves 1.6 data into the shared layout, once per PC. Every step can be repeated: a file already in the target is
    /// never overwritten, and the link to the GitHub workspace is saved before the files are moved, so an interrupted
    /// run finishes on the next sync. Default's sections/ move from the repository root into workspaces/default. A
    /// workspace with its own repository (smoke-data-&lt;name&gt;) links to the GitHub workspace of the same name, or a
    /// new one, and its sections are copied in. Old repositories are not deleted.
    /// </summary>
    private static async Task MigrateAsync(SyncConfig config, string token)
    {
        if (string.IsNullOrEmpty(config.Repo)) return;
        var owner = config.Owner!;

        if (config.Repo == DataWorkspaces.SyncRepo)
        {
            if (DataWorkspaces.ActiveId == DataWorkspaces.DefaultId)
            {
                foreach (var file in await ListFilesAsync(token, owner, DataWorkspaces.SyncRepo, "sections"))
                    await MoveFileAsync(token, owner, DataWorkspaces.SyncRepo, $"sections/{file.Name}",
                        SectionPath(DataWorkspaces.DefaultId, Path.GetFileNameWithoutExtension(file.Name)), deleteSource: true);
                await WriteRegistryAsync(token, owner, list =>
                {
                    if (list.Any(i => i.Id == DataWorkspaces.DefaultId)) return false;
                    list.Add(new RemoteWorkspace { Id = DataWorkspaces.DefaultId, Name = UniqueName(list, "Default") });
                    return true;
                });
                DataWorkspaces.SetRemoteId(DataWorkspaces.DefaultId, DataWorkspaces.DefaultId);
            }
        }
        else
        {
            var id = DataWorkspaces.ActiveRemoteId ?? await FindOrAddRemoteAsync(token, owner, DataWorkspaces.ActiveName);
            DataWorkspaces.SetRemoteId(DataWorkspaces.ActiveId, id);
            foreach (var file in await ListFilesAsync(token, owner, config.Repo, "sections"))
                await MoveFileAsync(token, owner, config.Repo, $"sections/{file.Name}",
                    SectionPath(id, Path.GetFileNameWithoutExtension(file.Name)), deleteSource: false);
        }

        // The sections are linked by content, so the first sync compares each one with what is on GitHub.
        config.Repo = null;
        config.States = new();
        SaveConfig(config);
    }

    /// <summary>The GitHub workspace with this name, or a new one. Linking to an existing one keeps what it holds.</summary>
    private static async Task<string> FindOrAddRemoteAsync(string token, string owner, string name)
    {
        var (items, _) = await ReadRegistryAsync(token, owner);
        var existing = items.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
        return existing?.Id ?? await AddRemoteAsync(token, owner, CleanName(name), uniquify: false);
    }

    private static string UniqueName(List<RemoteWorkspace> items, string name)
    {
        var unique = name;
        for (var n = 2; items.Any(i => string.Equals(i.Name, unique, StringComparison.OrdinalIgnoreCase)); n++) unique = $"{name} ({n})";
        return unique;
    }

    private static string SectionPath(string remoteId, string section) => $"workspaces/{remoteId}/sections/{section}.json";

    private static string Contents(string owner, string repo, string path) => $"/repos/{owner}/{repo}/contents/{path}";

    private static (string Token, string Owner) Account(SyncConfig config)
    {
        if (string.IsNullOrEmpty(config.Owner) || string.IsNullOrEmpty(config.Target))
            throw new InvalidOperationException("Connect a GitHub account first.");
        return (TokenFor(config.Target), config.Owner);
    }

    private static string CleanName(string? name)
    {
        var clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0) throw new InvalidOperationException("Name is required.");
        if (clean.Length > 50) throw new InvalidOperationException("Name must be at most 50 characters.");
        return clean;
    }

    private static async Task<(List<RemoteWorkspace> Items, string? Sha)> ReadRegistryAsync(string token, string owner)
    {
        await RefreshCryptoAsync(token, owner);
        if (SyncCrypto.Current == SyncCrypto.Mode.Locked) throw new InvalidOperationException(SyncCrypto.LockedMessage);
        var (status, file) = await Call(token, HttpMethod.Get, Contents(owner, DataWorkspaces.SyncRepo, RegistryFile));
        if (status == HttpStatusCode.NotFound) return (new List<RemoteWorkspace>(), null);
        var registry = JsonSerializer.Deserialize<RemoteRegistry>(await ReadTextAsync(token, owner, DataWorkspaces.SyncRepo, file), RegistryOptions) ?? new RemoteRegistry();
        var items = registry.Workspaces.Where(w => !string.IsNullOrEmpty(w.Id)).ToList();
        return (items, file.GetProperty("sha").GetString());
    }

    /// <summary>
    /// Changes the workspace list and writes it back, checked against the sha it was read with. If someone else wrote
    /// first (409), it reads again and applies the change once more. The change returns false when nothing needs writing.
    /// </summary>
    private static async Task WriteRegistryAsync(string token, string owner, Func<List<RemoteWorkspace>, bool> change)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (items, sha) = await ReadRegistryAsync(token, owner);
            if (!change(items)) return;
            var body = new Dictionary<string, object?>
            {
                ["message"] = "Smoke: workspaces",
                ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(SyncCrypto.Wrap(JsonSerializer.Serialize(new RemoteRegistry { Workspaces = items }, RegistryOptions)))),
            };
            if (sha != null) body["sha"] = sha;
            var (status, _) = await Call(token, HttpMethod.Put, Contents(owner, DataWorkspaces.SyncRepo, RegistryFile), body);
            if (status != HttpStatusCode.Conflict) return;
            if (attempt == 3) throw new InvalidOperationException("The workspace list changed on GitHub at the same time. Try again.");
        }
    }

    /// <summary>Adds a workspace to the list and returns its id. With uniquify, a name already in use gets a number.</summary>
    private static async Task<string> AddRemoteAsync(string token, string owner, string name, bool uniquify)
    {
        var id = Guid.NewGuid().ToString("N");
        await WriteRegistryAsync(token, owner, items =>
        {
            var unique = name;
            for (var n = 2; items.Any(i => string.Equals(i.Name, unique, StringComparison.OrdinalIgnoreCase)); n++)
            {
                if (!uniquify) throw new InvalidOperationException($"A workspace named '{name}' already exists on GitHub.");
                unique = $"{name} ({n})";
            }
            items.Add(new RemoteWorkspace { Id = id, Name = unique });
            return true;
        });
        return id;
    }

    /// <summary>The files in a folder of the repository: name and blob sha. A missing folder has none.</summary>
    private static async Task<List<(string Name, string Sha)>> ListFilesAsync(string token, string owner, string repo, string folder)
    {
        var (status, listing) = await Call(token, HttpMethod.Get, Contents(owner, repo, folder));
        if (status == HttpStatusCode.NotFound || listing.ValueKind != JsonValueKind.Array) return new();
        return listing.EnumerateArray()
            .Where(f => f.GetProperty("type").GetString() == "file" && f.GetProperty("name").GetString()!.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            .Select(f => (f.GetProperty("name").GetString()!, f.GetProperty("sha").GetString()!))
            .ToList();
    }

    /// <summary>Moves one legacy file into the shared layout. A target that already exists is kept as it is; the source is deleted only after this run wrote the copy.</summary>
    private static async Task MoveFileAsync(string token, string owner, string fromRepo, string fromPath, string toPath, bool deleteSource)
    {
        var (targetStatus, _) = await Call(token, HttpMethod.Get, Contents(owner, DataWorkspaces.SyncRepo, toPath));
        if (targetStatus != HttpStatusCode.NotFound) return;
        var (_, source) = await Call(token, HttpMethod.Get, Contents(owner, fromRepo, fromPath));
        await PutFile(token, owner, toPath, await ReadTextAsync(token, owner, fromRepo, source), null, $"Smoke: move {fromPath}");
        if (deleteSource) await DeleteFileAsync(token, owner, fromRepo, fromPath, source.GetProperty("sha").GetString()!);
    }

    private static async Task DeleteFileAsync(string token, string owner, string repo, string path, string sha)
    {
        await Call(token, HttpMethod.Delete, Contents(owner, repo, path),
            new Dictionary<string, object?> { ["message"] = "Smoke: remove", ["sha"] = sha });
    }

    /// <summary>Applies the first-link decision to one section. <paramref name="remoteSealed"/> is whether GitHub's copy is stored encrypted.</summary>
    private async Task Adopt(string token, string owner, SyncConfig config, string section, string path,
        FirstLinkAction action, string local, string remoteText, string remoteSha, bool remoteSealed)
    {
        switch (action)
        {
            case FirstLinkAction.TakeGitHub:
            {
                var stored = Import(section, remoteText, local);
                Record(config, section, Hash(stored), remoteSha, remoteSealed);
                break;
            }
            case FirstLinkAction.Merge:
                await MergeSection(token, owner, config, section, path, local, remoteText, remoteSha, remoteSealed);
                break;
            case FirstLinkAction.PushLocal:
            {
                var sha = await PutFile(token, owner, path, local, remoteSha, $"Smoke sync: {section}");
                Record(config, section, Hash(local), sha, SealedAfterWrite);
                break;
            }
            default:
                Record(config, section, Hash(local), remoteSha, remoteSealed);
                break;
        }
    }

    /// <summary>Merges a mergeable section with GitHub's copy, saves the result on this PC, and writes it to GitHub when GitHub's copy differs.</summary>
    private async Task MergeSection(string token, string owner, SyncConfig config, string section, string path,
        string local, string remoteText, string remoteSha, bool remoteSealed)
    {
        var merged = Import(section, MergeText(section, local, remoteText), local);
        var keptRemote = Hash(merged) == Hash(remoteText);
        var sha = keptRemote
            ? remoteSha
            : await PutFile(token, owner, path, merged, remoteSha, $"Smoke sync: {section}");
        Record(config, section, Hash(merged), sha, keptRemote ? remoteSealed : SealedAfterWrite);
    }

    /// <summary>Writes a workspace's sync settings before Smoke switches into it, so the first sync there already knows the account.</summary>
    private static void WriteConfigFor(string workspaceId, SyncConfig config)
    {
        using var store = Smoke.Storage.KvStores.Open(DataWorkspaces.LocalRootFor(workspaceId));
        store.Put(ConfigKey, JsonSerializer.SerializeToElement(Stored(config)));
    }

    /// <summary>Clears what was last seen on each side for one workspace, so its next sync starts fresh. Its sections stay.</summary>
    private static void ResetSyncState(string workspaceId)
    {
        if (workspaceId == DataWorkspaces.ActiveId)
        {
            var active = LoadConfig();
            active.States = new();
            active.LastSync = null;
            SaveConfig(active);
            return;
        }
        // Read and written through the store of that workspace, which is what knows where its settings live. The text
        // is read as it is kept, so a settings file that cannot be parsed is left where it is (the parse throws) rather
        // than being replaced by an empty one. A workspace with no settings yet starts from an empty config, as before.
        using var store = Smoke.Storage.KvStores.Open(DataWorkspaces.LocalRootFor(workspaceId));
        var text = Smoke.Storage.KvStores.StoredText(store, ConfigKey);
        var stored = text is null
            ? new SyncConfig()
            : JsonSerializer.Deserialize<SyncConfig>(JsonDocument.Parse(text).RootElement.GetRawText()) ?? new SyncConfig();
        stored.States = new();
        stored.LastSync = null;
        store.Put(ConfigKey, JsonSerializer.SerializeToElement(Stored(stored)));
    }

    private static void ResetAllSyncState()
    {
        foreach (var w in DataWorkspaces.All()) ResetSyncState(w.Id);
    }

    private static bool Mergeable(string section) => section is "notes" or "shortcuts";

    private static bool IsEmpty(string section, string text)
    {
        var t = text.Trim();
        if (t is "" or "null" or "[]" or "{}") return true;
        return section switch
        {
            "notes" => SyncMerge.Parse<Note>(t) is { Items.Count: 0, Deleted.Count: 0 },
            "shortcuts" => SyncMerge.Parse<Smoke.Shortcuts.Shortcut>(t) is { Items.Count: 0, Deleted.Count: 0 },
            _ => false,
        };
    }

    /// <summary>Combines this PC's copy and GitHub's copy of a mergeable section. Deletions on either side are kept.</summary>
    private static string MergeText(string section, string local, string remote) => section switch
    {
        "notes" => JsonSerializer.Serialize(SyncMerge.Merge(SyncMerge.Parse<Note>(local), SyncMerge.Parse<Note>(remote), n => n.Id, n => n.UpdatedUtc)),
        "shortcuts" => JsonSerializer.Serialize(SyncMerge.Merge(
            SyncMerge.Parse<Smoke.Shortcuts.Shortcut>(local), SyncMerge.Parse<Smoke.Shortcuts.Shortcut>(remote), s => s.Id, s => s.UpdatedUtc)),
        _ => throw new InvalidOperationException($"{section} cannot be merged."),
    };

    private static void Record(SyncConfig config, string section, string localHash, string remoteSha, bool storedSealed)
    {
        config.States[section] = new SectionState { LocalHash = localHash, RemoteSha = remoteSha, Sealed = storedSealed };
        SaveConfig(config);
    }

    /// <summary>Whether a file Smoke just wrote to GitHub is stored encrypted: it is when encryption is on and unlocked.</summary>
    private static bool SealedAfterWrite => SyncCrypto.Current == SyncCrypto.Mode.Unlocked;

    /// <summary>The text of one file as stored in the repository (encrypted when encryption is on), read by path.</summary>
    private static async Task<string> ReadStoredTextAsync(string token, string owner, string path)
    {
        var (status, file) = await Call(token, HttpMethod.Get, Contents(owner, DataWorkspaces.SyncRepo, path));
        if (status == HttpStatusCode.NotFound)
            throw new SyncRetryException($"{path} is no longer on GitHub. Smoke tries again on the next sync.");
        return await ReadStoredAsync(token, owner, DataWorkspaces.SyncRepo, file);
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

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Decode(JsonElement file) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(file.GetProperty("content").GetString()!.Replace("\n", string.Empty)));

    /// <summary>The text of a file. GitHub's contents API leaves the content out of files over 1 MB, so those are read from their blob.</summary>
    private static async Task<string> ReadTextAsync(string token, string owner, string repo, JsonElement file) =>
        SyncCrypto.Open(await ReadStoredAsync(token, owner, repo, file));

    /// <summary>The text as stored in the repository (encrypted when encryption is on).</summary>
    private static async Task<string> ReadStoredAsync(string token, string owner, string repo, JsonElement file)
    {
        if (file.TryGetProperty("encoding", out var encoding) && encoding.GetString() == "base64")
            return Decode(file);
        var sha = file.GetProperty("sha").GetString()!;
        var (_, blob) = await Call(token, HttpMethod.Get, $"/repos/{owner}/{repo}/git/blobs/{sha}");
        return Decode(blob);
    }

    /// <summary>Reads the repository's encryption record and sets the mode from it. Locked means this PC cannot read or write the data yet.</summary>
    private static async Task RefreshCryptoAsync(string token, string owner)
    {
        var (status, file) = await Call(token, HttpMethod.Get, Contents(owner, DataWorkspaces.SyncRepo, SyncCrypto.RecordFile));
        SyncCrypto.Use($"{owner}/{DataWorkspaces.SyncRepo}", status == HttpStatusCode.NotFound ? null : await ReadStoredAsync(token, owner, DataWorkspaces.SyncRepo, file));
    }

    /// <summary>Reads the encryption record under the sync gate, so the status page never races a running sync.</summary>
    public async Task RefreshEncryptionAsync()
    {
        // A running sync holds the gate for a long time; the status page must not hang on it. It shows Unknown and the sync sets the mode itself.
        if (!await Gate.WaitAsync(TimeSpan.FromSeconds(2))) return;
        try
        {
            var config = LoadConfig();
            if (string.IsNullOrEmpty(config.Owner) || string.IsNullOrEmpty(config.Target)) return;
            await RefreshCryptoAsync(TokenFor(config.Target), config.Owner);
        }
        finally { Gate.Release(); }
    }

    /// <summary>Resets encryption on this PC, but only when GitHub has no encryption record. Otherwise it would hide a live encrypted copy.</summary>
    public async Task ForgetEncryptionAsync()
    {
        await Gate.WaitAsync();
        try
        {
            var config = LoadConfig();
            if (string.IsNullOrEmpty(config.Owner) || string.IsNullOrEmpty(config.Target))
                throw new InvalidOperationException("Connect to GitHub first.");
            var (status, _) = await Call(TokenFor(config.Target), HttpMethod.Get, Contents(config.Owner, DataWorkspaces.SyncRepo, SyncCrypto.RecordFile));
            if (status == HttpStatusCode.OK)
                throw new InvalidOperationException("The encryption record is still on GitHub, so there is nothing to reset.");
            if (status != HttpStatusCode.NotFound)
                throw new InvalidOperationException($"Could not check GitHub for the encryption record (answer {(int)status}). Try again.");
            SyncCrypto.Forget($"{config.Owner}/{DataWorkspaces.SyncRepo}");
            LastError = null;
        }
        finally { Gate.Release(); }
    }

    private static async Task<string> PutFile(string token, string owner, string path, string text, string? sha, string message)
    {
        var body = new Dictionary<string, object?>
        {
            ["message"] = message,
            ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(SyncCrypto.Wrap(text))),
        };
        if (sha != null) body["sha"] = sha;
        var (status, result) = await Call(token, HttpMethod.Put, Contents(owner, DataWorkspaces.SyncRepo, path), body);
        if (status == HttpStatusCode.Conflict)
            throw new SyncRetryException("GitHub changed this file while Smoke was saving it. Smoke tries again on the next sync.");
        if (status is not HttpStatusCode.OK and not HttpStatusCode.Created)
            throw new InvalidOperationException($"GitHub did not save {path} (answer {(int)status}).");
        return result.GetProperty("content").GetProperty("sha").GetString()!;
    }

    private string Export(string section) => section switch
    {
        "notes" => JsonSerializer.Serialize(_notes.Snapshot()),
        "shortcuts" => JsonSerializer.Serialize(_shortcuts.Snapshot()),
        _ => KvStore.Get(section).Value.GetRawText(),
    };

    /// <summary>
    /// Writes a pulled or merged copy into this PC's data, only if the local data still reads as <paramref name="expected"/>
    /// (the text the decision was based on), so an edit made meanwhile is never overwritten. Returns the stored text.
    /// </summary>
    private string Import(string section, string text, string expected)
    {
        switch (section)
        {
            case "notes":
                return _notes.ReplaceFromSync(SyncMerge.Parse<Note>(text), expected);
            case "shortcuts":
                return _shortcuts.ReplaceFromSync(SyncMerge.Parse<Smoke.Shortcuts.Shortcut>(text), expected);
            default:
            {
                var value = JsonSerializer.Deserialize<JsonElement>(text);
                KvStore.Update(section, current =>
                {
                    var stored = current is null ? "null" : JsonSerializer.Deserialize<JsonElement>(current).GetRawText();
                    if (stored != expected) throw new SyncRetryException("This data changed while syncing. Smoke tries again on the next sync.");
                    return value.GetRawText();
                });
                return value.GetRawText();
            }
        }
    }

    /// <summary>Calls the GitHub REST API. A 404 and a 409 (a write that lost a race) are returned to the caller; other failures throw.</summary>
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
        if (!response.IsSuccessStatusCode
            && response.StatusCode is not HttpStatusCode.NotFound and not HttpStatusCode.Conflict)
            throw new InvalidOperationException($"GitHub answered {(int)response.StatusCode}: {(text.Length > 200 ? text[..200] : text)}");
        var json = string.IsNullOrWhiteSpace(text) ? default : JsonSerializer.Deserialize<JsonElement>(text);
        return (response.StatusCode, json);
    }
}
