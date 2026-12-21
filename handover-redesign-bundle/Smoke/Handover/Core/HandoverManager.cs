using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Smoke.Handover.Models;
using Smoke.Handover.Services;

namespace Smoke.Handover.Core
{
    /// <summary>One ticket host as shown in the UI.</summary>
    public class HandoverHostState
    {
        public string Ticket { get; set; } = string.Empty;
        public bool IsRunning { get; set; }
        public bool BackendRunning { get; set; }
        public bool FrontendRunning { get; set; }
        public string? BackendDirectory { get; set; }
        public string? FrontendDirectory { get; set; }
        public string? BackendBranch { get; set; }
        public string? BackendCommit { get; set; }
        public string? FrontendBranch { get; set; }
        public string? FrontendCommit { get; set; }
        public int BackendPort { get; set; }
        public int FrontendPort { get; set; }
        public string? BackendUrl { get; set; }
        public string? FrontendUrl { get; set; }
        public bool HandoverFound { get; set; }
        public DateTime? SqlAppliedUtc { get; set; }
        public bool HasApplySql { get; set; }
        public string SqlState { get; set; } = string.Empty;
        public bool SqlChanged { get; set; }
        public string? Warning { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime? LastReceiveUtc { get; set; }
        public string? LastReceiveCommit { get; set; }
        public string? LastReceiveSummary { get; set; }
        public bool ReceiveRunning { get; set; }
        public string? PendingReceiveQuestion { get; set; }
    }

    /// <summary>Full snapshot of the handover state, sent to the web UI.</summary>
    public class HandoverState
    {
        public HandoverSettings Settings { get; set; } = new();
        public List<HandoverHostState> Hosts { get; set; } = new();
    }

    /// <summary>Read-only look at what the handover branch and the local trees hold for a ticket, shown in the run dialog.</summary>
    public class HandoverPreview
    {
        public string Ticket { get; set; } = string.Empty;
        public bool HandoverFound { get; set; }
        /// <summary>Non-fatal remark (e.g. a failed fetch); the preview still shows existing refs.</summary>
        public string? Note { get; set; }
        public HandoverLayer? Backend { get; set; }
        public HandoverLayer? Frontend { get; set; }
        public bool HasApplySql { get; set; }
        public long ApplySqlBytes { get; set; }
        /// <summary>The manifest sqlRevision, when the handover carries one.</summary>
        public int? SqlRevision { get; set; }
        /// <summary>The manifest's removed trunk paths, shown read-only: Smoke never touches the mirror.</summary>
        public List<string> RemovedFiles { get; set; } = new();
        /// <summary>Broken-handover or unsafe-path remarks about the removed list.</summary>
        public string? RemovedNote { get; set; }
        /// <summary>Ticket folders on the handover branch — listed when the manifest is missing so the add can refuse with the valid keys.</summary>
        public List<string> AvailableTickets { get; set; } = new();
        /// <summary>The ticket's README.md, read from origin (never from a worktree on disk).</summary>
        public string? Readme { get; set; }
        /// <summary>Top-level names under &lt;TICKET&gt;/ on the handover branch.</summary>
        public List<string> HandoverFiles { get; set; } = new();
        public LayerPreview? BackendTree { get; set; }
        public LayerPreview? FrontendTree { get; set; }
    }

    /// <summary>The tree a layer would run from: its worktree when one exists, otherwise what the run would create.</summary>
    public class LayerPreview
    {
        public string Path { get; set; } = string.Empty;
        public bool IsWorktree { get; set; }
        public string? Branch { get; set; }
        public string? Commit { get; set; }
        public bool IsDirty { get; set; }
        /// <summary>What the run would do when no worktree exists yet (create one, or refuse because the path is taken).</summary>
        public string? Plan { get; set; }
    }

    /// <summary>
    /// Runs a Jira ticket's handover locally: fetches both repos, reads the ticket's handover.json,
    /// resolves one worktree per layer (created from the manifest branch when missing; layers the ticket
    /// does not touch get a detached dev worktree — the main repos are never run from), copies
    /// appsettings.Development.json into the backend tree, optionally applies the ticket's apply.sql,
    /// then starts the backend (dotnet run) and the frontend (rsbuild dev) on free ports.
    /// </summary>
    public class HandoverManager
    {
        public const string BackendPart = "backend";
        public const string FrontendPart = "frontend";
        public const string ReceivePart = "receive";

        private const int BackendPortBase = 5100;
        private const int FrontendPortBase = 5300;
        private const int MaxLogLength = 200_000;
        private const int LogTrimLength = 150_000;
        private const long MaxLogFileBytes = 5 * 1024 * 1024;
        private static readonly Regex TicketRegex = new("^[A-Z][A-Z0-9]*-[0-9]+$", RegexOptions.Compiled);
        private static readonly Regex DriveRootRegex = new("^[A-Za-z]:", RegexOptions.Compiled);
        private static readonly string[] BackendProcessNames = { "dotnet" };
        private static readonly string[] FrontendProcessNames = { "cmd", "node", "npm" };

        private readonly object _lock = new();
        // One gate per ticket: operations on different tickets do not wait for each other.
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
        private readonly ConcurrentDictionary<string, Owned> _owned = new();
        // In-memory console buffers, keyed "ticket/part".
        private readonly ConcurrentDictionary<string, StringBuilder> _logs = new();

        // Receive-Handover.ps1 runs: the live process per ticket and the question it is waiting on.
        private readonly ConcurrentDictionary<string, byte> _receiveRunning = new();
        private readonly ConcurrentDictionary<string, Process> _receiveProcesses = new();
        private readonly ConcurrentDictionary<string, string> _pendingReceiveQuestions = new();
        private string? _npmCmdPath;
        private readonly HandoverStore _store;
        private readonly HandoverSettings _settings;
        private readonly List<HandoverHost> _hosts = new();

        /// <summary>Raised whenever a host's state changes.</summary>
        public event Action? StateChanged;

        /// <summary>Raised with each output or state message already serialized as the SSE JSON payload.</summary>
        public event Action<string>? MessageReceived;

        public HandoverManager()
        {
            _store = new HandoverStore();
            _settings = _store.LoadSettings();

            lock (_lock)
            {
                _hosts.AddRange(_store.LoadHosts());
            }
        }

        /// <summary>Called on app exit so hosted apps do not outlive Smoke.</summary>
        public void StopAll()
        {
            List<HandoverHost> hosts;
            lock (_lock) hosts = _hosts.ToList();

            foreach ((string ticket, Process process) in _receiveProcesses.ToList())
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            }

            foreach (string ticket in _owned.Keys.Concat(hosts.Select(h => h.Ticket)).Distinct().ToList())
            {
                HandoverHost host = hosts.FirstOrDefault(h => h.Ticket == ticket) ?? new HandoverHost { Ticket = ticket };
                try { StopProcesses(host); }
                catch { }
            }
        }

        // --- state ---

        public HandoverState GetState()
        {
            List<HandoverHost> hosts;
            lock (_lock) hosts = _hosts.ToList();

            return new HandoverState
            {
                Settings = _settings,
                Hosts = hosts
                    .OrderBy(h => h.Ticket, StringComparer.Ordinal)
                    .Select(h =>
                    {
                        bool backendRunning = IsRunning(h, BackendPart);
                        bool frontendRunning = IsRunning(h, FrontendPart);
                        (bool HasApplySql, string SqlState, bool SqlChanged) sql = SqlCardFor(h);
                        return new HandoverHostState
                        {
                            Ticket = h.Ticket,
                            IsRunning = backendRunning || frontendRunning,
                            BackendRunning = backendRunning,
                            FrontendRunning = frontendRunning,
                            BackendDirectory = h.BackendDirectory,
                            FrontendDirectory = h.FrontendDirectory,
                            BackendBranch = h.BackendBranch,
                            BackendCommit = h.BackendCommit,
                            FrontendBranch = h.FrontendBranch,
                            FrontendCommit = h.FrontendCommit,
                            BackendPort = h.BackendPort,
                            FrontendPort = h.FrontendPort,
                            BackendUrl = h.BackendPort > 0 ? $"http://localhost:{h.BackendPort}" : null,
                            FrontendUrl = h.FrontendPort > 0 ? $"http://localhost:{h.FrontendPort}" : null,
                            HandoverFound = h.HandoverFound,
                            SqlAppliedUtc = h.SqlAppliedUtc,
                            HasApplySql = sql.HasApplySql,
                            SqlState = sql.SqlState,
                            SqlChanged = sql.SqlChanged,
                            Warning = h.Warning,
                            CreatedUtc = h.CreatedUtc,
                            LastReceiveUtc = h.LastReceiveUtc,
                            LastReceiveCommit = h.LastReceiveCommit,
                            LastReceiveSummary = h.LastReceiveSummary,
                            ReceiveRunning = _receiveRunning.ContainsKey(h.Ticket),
                            PendingReceiveQuestion = _pendingReceiveQuestions.TryGetValue(h.Ticket, out string? question) ? question : null,
                        };
                    })
                    .ToList()
            };
        }

        public string GetLog(string ticket, string part)
        {
            string key = $"{ticket}/{part}";
            if (_logs.TryGetValue(key, out StringBuilder? log))
                return log.ToString();

            return ReadLogTail(Path.Combine(HostDir(ticket), part + ".log"));
        }

        /// <summary>Read-only preview for the run dialog: what the handover branch and the local trees hold for the ticket.</summary>
        public async Task<HandoverPreview> PreviewAsync(string rawTicket)
        {
            var read = await ReadManifestAsync(NormalizeTicket(rawTicket), fetch: true);
            return await BuildPreviewAsync(read);
        }

        /// <summary>
        /// Reads the ticket's handover.json from origin — fetch first, never from a worktree on disk.
        /// A missing or unparseable manifest yields AvailableTickets, the folder names on the branch,
        /// so the add can refuse an unknown key with the tickets that do exist.
        /// </summary>
        private async Task<ManifestRead> ReadManifestAsync(string ticket, bool fetch)
        {
            string? fetchProblem = null;
            if (fetch)
            {
                var (backendExit, _, backendErr) = await RunGitAsync(_settings.MainBackendRepo, "fetch origin", 60_000);
                if (backendExit != 0)
                    fetchProblem = $"git fetch failed ({TrimTail(backendErr)}); showing existing refs.";
                _ = await RunGitAsync(_settings.MainFrontendRepo, "fetch origin", 60_000);
            }

            string handoverRef = $"origin/{_settings.HandoverBranch}";
            var (manifestExit, manifestOut, _) = await RunGitAsync(_settings.MainBackendRepo, $"show \"{handoverRef}:{ticket}/handover.json\"", 15_000);
            if (manifestExit != 0 || string.IsNullOrWhiteSpace(manifestOut))
                return new ManifestRead(ticket, null, null, fetchProblem, await ListTicketFoldersAsync(handoverRef));

            try
            {
                var manifest = JsonConvert.DeserializeObject<HandoverManifest>(manifestOut);
                string? problem = manifest is null ? "handover.json is empty." : null;
                return new ManifestRead(ticket, manifest, problem, fetchProblem, await ListTicketFoldersAsync(handoverRef));
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return new ManifestRead(ticket, null, "handover.json could not be parsed.", fetchProblem, await ListTicketFoldersAsync(handoverRef));
            }
        }

        /// <summary>The folder names at the root of the handover branch — its ticket folders.</summary>
        private async Task<List<string>> ListTicketFoldersAsync(string handoverRef)
        {
            var (exit, output, _) = await RunGitAsync(_settings.MainBackendRepo, $"ls-tree \"{handoverRef}\"", 15_000);
            if (exit != 0) return new List<string>();

            var folders = new List<string>();
            foreach (string raw in output.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                int tab = line.IndexOf('\t');
                if (tab < 0) continue;
                string[] meta = line.Substring(0, tab).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (meta.Length >= 2 && meta[1] == "tree") folders.Add(line.Substring(tab + 1));
            }
            return folders;
        }

        private async Task<HandoverPreview> BuildPreviewAsync(ManifestRead read)
        {
            string ticket = read.Ticket;
            string handoverRef = $"origin/{_settings.HandoverBranch}";
            var preview = new HandoverPreview
            {
                Ticket = ticket,
                Note = read.FetchProblem ?? read.Problem,
                Backend = read.Manifest?.Backend,
                Frontend = read.Manifest?.Frontend,
                HandoverFound = read.Manifest?.Backend is not null || read.Manifest?.Frontend is not null,
                SqlRevision = read.Manifest?.SqlRevision,
                RemovedFiles = read.Manifest?.Removed ?? new List<string>(),
                AvailableTickets = read.Available,
            };

            // The ticket README always comes from origin: the preview shows what the handover changed
            // without any worktree or the receive script being involved.
            var (readmeExit, readmeOut, _) = await RunGitAsync(_settings.MainBackendRepo, $"show \"{handoverRef}:{ticket}/README.md\"", 15_000);
            if (readmeExit == 0) preview.Readme = readmeOut;

            // Removed files concern the SVN trunk mirror, which Smoke never touches: show them
            // read-only and flag a broken handover (a removed path still delivered under svn/Trunk).
            var removedNotes = new List<string>();
            foreach (string raw in preview.RemovedFiles)
            {
                string path = raw.Trim();
                if (path.Length == 0) continue;
                if (IsUnsafeTrunkPath(path))
                {
                    removedNotes.Add($"'{path}' is rooted or contains '..'; ignored.");
                    continue;
                }
                var (existsExit, _, _) = await RunGitAsync(_settings.MainBackendRepo, $"cat-file -e \"{handoverRef}:{ticket}/svn/Trunk/{path}\"", 10_000);
                if (existsExit == 0) removedNotes.Add($"'{path}' is listed as removed but is still under svn/Trunk — broken handover.");
            }
            if (removedNotes.Count > 0)
                preview.RemovedNote = string.Join(" ", removedNotes.Take(3)) + (removedNotes.Count > 3 ? $" (+{removedNotes.Count - 3} more)" : string.Empty);

            var (sqlExit, sqlSize, _) = await RunGitAsync(_settings.MainBackendRepo, $"cat-file -s \"{handoverRef}:{ticket}/apply.sql\"", 15_000);
            if (sqlExit == 0 && long.TryParse(sqlSize, out long bytes))
            {
                preview.HasApplySql = true;
                preview.ApplySqlBytes = bytes;
            }

            var (lsExit, lsOut, _) = await RunGitAsync(_settings.MainBackendRepo, $"ls-tree --name-only \"{handoverRef}:{ticket}\"", 15_000);
            if (lsExit == 0)
            {
                preview.HandoverFiles = lsOut
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim().TrimEnd('/'))
                    .Where(line => line.Length > 0)
                    .ToList();
            }

            preview.BackendTree = await TreePreviewAsync(_settings.MainBackendRepo, Path.Combine(_settings.BackendWorktrees, ticket), preview.Backend);
            preview.FrontendTree = await TreePreviewAsync(_settings.MainFrontendRepo, Path.Combine(_settings.FrontendWorktrees, ticket), preview.Frontend);

            return preview;
        }

        private sealed record ManifestRead(string Ticket, HandoverManifest? Manifest, string? Problem, string? FetchProblem, List<string> Available);

        /// <summary>
        /// Refresh repeats the add-time reads for an existing ticket: fetch, read the manifest from
        /// origin, validate, refresh the preview and the SQL bookkeeping. Worktrees and processes are
        /// untouched; the automatic receive runs only when the host is stopped and a new handover landed.
        /// </summary>
        public Task<HandoverPreview> RefreshAsync(string rawTicket)
        {
            string ticket = NormalizeTicket(rawTicket);
            return RunAsync<HandoverPreview>(ticket, async () =>
            {
                HandoverHost host = GetHostOrThrow(ticket);
                var warnings = new List<string>();
                var read = await ReadManifestAsync(ticket, fetch: true);
                if (read.FetchProblem != null) warnings.Add(read.FetchProblem);

                string? previousBackend = host.ManifestBackendCommit;
                string? previousFrontend = host.ManifestFrontendCommit;

                if (read.Manifest is null)
                {
                    host.HandoverFound = false;
                    warnings.Add(read.Problem ?? $"No handover for {ticket} on {_settings.HandoverBranch}.");
                }
                else
                {
                    host.HandoverFound = read.Manifest.Backend is not null || read.Manifest.Frontend is not null;
                    host.SqlManifestRevision = read.Manifest.SqlRevision;
                    host.ManifestBackendCommit = TrimOrNull(read.Manifest.Backend?.Commit);
                    host.ManifestFrontendCommit = TrimOrNull(read.Manifest.Frontend?.Commit);
                    await WriteApplySqlFileAsync(host, $"origin/{_settings.HandoverBranch}");
                    string applySqlPath = Path.Combine(HostDir(ticket), "apply.sql");
                    host.PendingSqlHash = File.Exists(applySqlPath) ? HashFile(applySqlPath) : null;
                    if (!host.HandoverFound) warnings.Add($"handover.json for {ticket} lists no backend or frontend branch.");
                }

                host.Warning = JoinWarnings(warnings);
                _store.SaveHosts(Snapshot());
                RaiseStateChanged();

                var preview = await BuildPreviewAsync(read);
                await MaybeAutoReceiveAsync(host, previousBackend, previousFrontend, warnings);
                host.Warning = JoinWarnings(warnings);
                _store.SaveHosts(Snapshot());
                RaiseStateChanged();
                return preview;
            });
        }

        /// <summary>Reports the tree a layer would run from without touching it: the registered worktree
        /// when one exists, otherwise what the run would create (or refuse).</summary>
        private static async Task<LayerPreview> TreePreviewAsync(string mainRepo, string worktreeDir, HandoverLayer? entry)
        {
            string? branch = string.IsNullOrWhiteSpace(entry?.Branch) ? null : entry.Branch!.Trim();
            var worktrees = await ListWorktreesAsync(mainRepo);
            string mainFull = NormalizePath(mainRepo);
            string? found = FindBranchWorktree(worktrees, branch, mainFull);

            if (found == null && Directory.Exists(worktreeDir) &&
                worktrees.Any(w => NormalizePath(w.Path).Equals(NormalizePath(worktreeDir), StringComparison.OrdinalIgnoreCase)))
                found = worktreeDir;

            if (found != null)
                return new LayerPreview
                {
                    Path = found,
                    IsWorktree = true,
                    Branch = await GitBranchAsync(found),
                    Commit = await GitCommitAsync(found),
                    IsDirty = !await IsGitCleanAsync(found),
                };

            string plan;
            if (Directory.Exists(worktreeDir))
                plan = $"'{worktreeDir}' exists but is not a registered worktree — the run will refuse.";
            else if (branch != null)
                plan = string.IsNullOrWhiteSpace(entry?.Commit)
                    ? $"no worktree yet — the run creates one from {branch}"
                    : $"no worktree yet — the run creates one from {branch} @ {entry.Commit}";
            else if (!string.IsNullOrWhiteSpace(entry?.Commit))
                plan = "no worktree yet — the run creates a detached worktree at the manifest commit";
            else
                plan = "no handover entry — the run creates a dev worktree from origin/dev";

            return new LayerPreview { Path = worktreeDir, IsWorktree = false, Plan = plan };
        }

        public void SaveSettings(HandoverSettings settings)
        {
            if (settings is null) throw new InvalidOperationException("Settings are required.");
            if (!Directory.Exists(settings.MainBackendRepo?.Trim()))
                throw new InvalidOperationException($"Backend repo not found: {settings.MainBackendRepo}");
            if (!Directory.Exists(settings.MainFrontendRepo?.Trim()))
                throw new InvalidOperationException($"Frontend repo not found: {settings.MainFrontendRepo}");
            if (string.IsNullOrWhiteSpace(settings.HandoverBranch))
                throw new InvalidOperationException("The handover branch cannot be empty.");

            _settings.MainBackendRepo = settings.MainBackendRepo.Trim();
            _settings.BackendWorktrees = settings.BackendWorktrees.Trim();
            _settings.MainFrontendRepo = settings.MainFrontendRepo.Trim();
            _settings.FrontendWorktrees = settings.FrontendWorktrees.Trim();
            _settings.HandoverBranch = settings.HandoverBranch.Trim();
            _settings.ReceiveScriptPath = settings.ReceiveScriptPath?.Trim() ?? string.Empty;
            _settings.AutoReceiveAfterResolve = settings.AutoReceiveAfterResolve;

            Directory.CreateDirectory(_settings.BackendWorktrees);
            Directory.CreateDirectory(_settings.FrontendWorktrees);
            _store.SaveSettings(_settings);

            RaiseStateChanged();
        }

        // --- operations ---

        /// <summary>Creates a host for the ticket: resolve trees, optionally apply SQL, then start backend and frontend.</summary>
        public Task RunTicketAsync(string rawTicket, bool applySql)
        {
            string ticket = NormalizeTicket(rawTicket);
            return RunAsync(ticket, async () =>
            {
                lock (_lock)
                {
                    if (_hosts.Any(h => h.Ticket == ticket))
                        throw new InvalidOperationException($"A host for {ticket} already exists. Stop or delete it first.");
                }

                // The key must exist on the handover branch: Smoke reads the manifest from origin and
                // refuses unknown keys with the list of tickets the branch actually carries.
                var read = await ReadManifestAsync(ticket, fetch: true);
                if (read.Manifest is null)
                {
                    string message = read.Problem ?? $"No handover for {ticket} on {_settings.HandoverBranch}.";
                    if (read.Available.Count > 0) message += $" Tickets on the branch: {string.Join(", ", read.Available)}.";
                    if (read.FetchProblem != null) message += $" ({read.FetchProblem})";
                    throw new InvalidOperationException(message);
                }

                var host = new HandoverHost { Ticket = ticket, CreatedUtc = DateTime.UtcNow };
                var warnings = new List<string>();
                await ResolveAsync(host, warnings);
                await MaybeAutoReceiveAsync(host, null, null, warnings);

                if (applySql)
                    await ApplySqlOrNoteAsync(host, warnings);

                host.Warning = JoinWarnings(warnings);

                host.BackendPort = AssignPort(BackendPortBase, TakenPorts(ticket));
                host.FrontendPort = AssignPort(FrontendPortBase, TakenPorts(ticket));
                WriteDevBaseUrl(host);

                try
                {
                    StartBackend(host);
                    await StartFrontendAsync(host);
                }
                catch
                {
                    StopProcesses(host);
                    throw;
                }

                lock (_lock) _hosts.Add(host);
                _store.SaveHosts(Snapshot());
                RaiseStateChanged();
            });
        }

        /// <summary>Stops the host, re-resolves it to the latest handover and starts it again.</summary>
        public Task RepublishAsync(string rawTicket)
        {
            string ticket = NormalizeTicket(rawTicket);
            return RunAsync(ticket, async () =>
            {
                HandoverHost host = GetHostOrThrow(ticket);
                StopProcesses(host);

                string? previousBackend = host.ManifestBackendCommit;
                string? previousFrontend = host.ManifestFrontendCommit;

                var warnings = new List<string>();
                await ResolveAsync(host, warnings);
                await MaybeAutoReceiveAsync(host, previousBackend, previousFrontend, warnings);
                host.Warning = JoinWarnings(warnings);

                host.BackendPort = AssignPort(BackendPortBase, TakenPorts(ticket));
                host.FrontendPort = AssignPort(FrontendPortBase, TakenPorts(ticket));
                WriteDevBaseUrl(host);

                try
                {
                    StartBackend(host);
                    await StartFrontendAsync(host);
                }
                catch
                {
                    StopProcesses(host);
                    throw;
                }

                _store.SaveHosts(Snapshot());
                RaiseStateChanged();
            });
        }

        public Task StopAsync(string rawTicket)
        {
            string ticket = NormalizeTicket(rawTicket);
            return RunAsync(ticket, async () =>
            {
                HandoverHost host = GetHostOrThrow(ticket);
                StopProcesses(host);
                _store.SaveHosts(Snapshot());
                RaiseStateChanged();
            });
        }

        /// <summary>
        /// The card's SQL line: whether the ticket has apply.sql and whether the database still matches
        /// it. The manifest's sqlRevision wins; older manifests fall back to comparing the SHA-256 of
        /// the extracted apply.sql with the one last applied.
        /// </summary>
        private (bool HasApplySql, string State, bool Changed) SqlCardFor(HandoverHost h)
        {
            bool hasSql = File.Exists(Path.Combine(HostDir(h.Ticket), "apply.sql"));
            if (!h.HandoverFound) return (hasSql, "none — no handover", false);
            if (!hasSql) return (false, "no SQL", false);

            if (h.SqlManifestRevision != null)
            {
                int rev = h.SqlManifestRevision.Value;
                int? applied = h.SqlAppliedRevision;
                if (applied == null) return (true, $"SQL changed (rev {rev}, never applied): stop and Apply SQL", true);
                if (rev > applied) return (true, $"SQL changed (rev {rev}, applied rev {applied}): stop and Apply SQL", true);
                if (rev < applied) return (true, $"SQL revision went backwards (manifest rev {rev}, applied rev {applied}): ticket restarted? Apply SQL", true);
                return (true, $"SQL up to date (rev {rev})", false);
            }

            if (h.SqlAppliedHash == null) return (true, "SQL changed (no recorded apply): stop and Apply SQL", true);
            if (h.PendingSqlHash != h.SqlAppliedHash) return (true, "SQL changed (differs from last apply): stop and Apply SQL", true);
            return (true, "SQL up to date", false);
        }

        /// <summary>Runs the ticket's apply.sql against the database from appsettings.Development.json.</summary>
        public Task ApplySqlAsync(string rawTicket)
        {
            string ticket = NormalizeTicket(rawTicket);
            return RunAsync(ticket, async () =>
            {
                HandoverHost host = GetHostOrThrow(ticket);
                if (IsRunning(host, BackendPart) || IsRunning(host, FrontendPart))
                    throw new InvalidOperationException($"Stop {ticket} before applying SQL: the backend caches setup values and must be restarted afterwards.");
                if (string.IsNullOrWhiteSpace(host.BackendDirectory))
                    throw new InvalidOperationException("The backend tree has not been resolved yet.");

                // Contract: applying while another host runs against the same database leaves that
                // backend's cached setup values stale, so refuse with the ticket names.
                var (server, database, _, _) = ReadDatabaseTarget(host.BackendDirectory!);
                List<string> others = RunningSameDatabaseTickets(server, database, host.Ticket);
                if (others.Count > 0)
                    throw new InvalidOperationException(
                        $"Other hosts are running against the same database ({string.Join(", ", others)}). Stop them first: their backends cache setup values.");

                await ApplySqlInternalAsync(host);
                _store.SaveHosts(Snapshot());
                RaiseStateChanged();
            });
        }

        public Task DeleteAsync(string rawTicket)
        {
            string ticket = NormalizeTicket(rawTicket);
            return RunAsync(ticket, async () =>
            {
                HandoverHost host = GetHostOrThrow(ticket);
                StopProcesses(host);

                lock (_lock) _hosts.Remove(host);
                _store.SaveHosts(Snapshot());
                RaiseStateChanged();
            });
        }

        // --- resolve ---

        /// <summary>
        /// Fetches both repos, reads the ticket's handover.json, resolves one worktree per layer
        /// (never the main repos) and copies appsettings into the backend tree.
        /// </summary>
        private async Task ResolveAsync(HandoverHost host, List<string> warnings)
        {
            var (backendExit, _, backendErr) = await RunGitAsync(_settings.MainBackendRepo, "fetch origin", 60_000);
            if (backendExit != 0)
                warnings.Add($"git fetch in the backend repo failed ({TrimTail(backendErr)}); using existing refs.");

            var (frontendExit, _, frontendErr) = await RunGitAsync(_settings.MainFrontendRepo, "fetch origin", 60_000);
            if (frontendExit != 0)
                warnings.Add($"git fetch in the frontend repo failed ({TrimTail(frontendErr)}); using existing refs.");

            string handoverRef = $"origin/{_settings.HandoverBranch}";
            HandoverManifest? manifest = null;
            var (manifestExit, manifestOut, manifestErr) = await RunGitAsync(_settings.MainBackendRepo, $"show \"{handoverRef}:{host.Ticket}/handover.json\"", 15_000);
            if (manifestExit == 0 && !string.IsNullOrWhiteSpace(manifestOut))
            {
                try { manifest = JsonConvert.DeserializeObject<HandoverManifest>(manifestOut); }
                catch (Newtonsoft.Json.JsonException ex) { warnings.Add($"handover.json could not be parsed: {ex.Message}"); }
            }

            if (manifest is not null)
            {
                host.ManifestBackendCommit = TrimOrNull(manifest.Backend?.Commit);
                host.ManifestFrontendCommit = TrimOrNull(manifest.Frontend?.Commit);
            }

            host.HandoverFound = manifest?.Backend is not null || manifest?.Frontend is not null;
            if (manifest is null)
                warnings.Add($"No handover for {host.Ticket} on {_settings.HandoverBranch}.");
            else if (!host.HandoverFound)
                warnings.Add($"handover.json for {host.Ticket} lists no backend or frontend branch.");

            // The recorded commit is guard input: a worktree sitting exactly where the last resolve
            // left it can always be moved to the new handover commit.
            var backend = await ResolveTreeAsync(_settings.MainBackendRepo, Path.Combine(_settings.BackendWorktrees, host.Ticket), manifest?.Backend, warnings, "Backend", host.BackendCommit);
            var frontend = await ResolveTreeAsync(_settings.MainFrontendRepo, Path.Combine(_settings.FrontendWorktrees, host.Ticket), manifest?.Frontend, warnings, "Frontend", host.FrontendCommit);

            host.BackendDirectory = backend.Dir;
            host.BackendBranch = backend.Branch;
            host.BackendCommit = backend.Commit;
            host.FrontendDirectory = frontend.Dir;
            host.FrontendBranch = frontend.Branch;
            host.FrontendCommit = frontend.Commit;

            CopyAppSettings(host.BackendDirectory!);
            await WriteApplySqlFileAsync(host, handoverRef);

            // SQL bookkeeping: the manifest revision (when present) and the hash of the extracted
            // apply.sql let the card tell whether the database still matches the handover.
            host.SqlManifestRevision = manifest?.SqlRevision;
            string applySqlPath = Path.Combine(HostDir(host.Ticket), "apply.sql");
            host.PendingSqlHash = File.Exists(applySqlPath) ? HashFile(applySqlPath) : null;
        }

        /// <summary>
        /// Resolves the tree a layer runs from. A layer with a manifest entry uses the worktree
        /// registered for that branch — found by branch name, so the folder name does not matter —
        /// and gets one created at the manifest commit when missing. Existing worktrees are reset
        /// only when the reset provably cannot lose user work. A layer the ticket does not touch
        /// gets a dedicated detached worktree on origin/dev; the main repos are never run from.
        /// </summary>
        private async Task<(string Dir, string Branch, string Commit)> ResolveTreeAsync(
            string mainRepo, string worktreeDir, HandoverLayer? entry, List<string> warnings, string layerName, string? recordedCommit)
        {
            string? branch = string.IsNullOrWhiteSpace(entry?.Branch) ? null : entry.Branch!.Trim();
            string? target = null;

            if (!string.IsNullOrWhiteSpace(entry?.Commit))
            {
                var (exit, resolved, _) = await RunGitAsync(mainRepo, $"rev-parse --verify \"{entry.Commit}^{{commit}}\"", 10_000);
                if (exit == 0) target = resolved;
                else throw new InvalidOperationException(
                    $"{layerName}: manifest commit {entry.Commit} was not found in '{mainRepo}'. The fetch may have failed; nothing was started.");
            }
            else if (branch != null)
            {
                // Manifest entry without a commit: fall back to the branch tip, said out loud.
                var (exit, tip, _) = await RunGitAsync(mainRepo, $"rev-parse --verify \"refs/remotes/origin/{branch}\"", 10_000);
                if (exit == 0)
                {
                    target = tip;
                    warnings.Add($"{layerName}: the manifest entry has no commit; using origin/{branch} ({Short(tip)}).");
                }
            }

            // Find the worktree for this layer: by branch first (any folder name), then the
            // canonical per-ticket path. The main repo itself is never a candidate.
            var worktrees = await ListWorktreesAsync(mainRepo);
            string mainFull = NormalizePath(mainRepo);
            string? dir = FindBranchWorktree(worktrees, branch, mainFull);

            if (dir == null && branch != null &&
                worktrees.Any(w => string.Equals(w.Branch, $"refs/heads/{branch}", StringComparison.Ordinal) && !Directory.Exists(w.Path)))
            {
                // A registration whose folder was deleted: prune the stale entry and look once more.
                await RunGitAsync(mainRepo, "worktree prune", 15_000);
                worktrees = await ListWorktreesAsync(mainRepo);
                dir = FindBranchWorktree(worktrees, branch, mainFull);
            }

            if (dir == null && Directory.Exists(worktreeDir))
            {
                if (!worktrees.Any(w => NormalizePath(w.Path).Equals(NormalizePath(worktreeDir), StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException(
                        $"'{worktreeDir}' exists but is not a registered worktree of '{mainRepo}'. Move or remove it, then run again.");
                dir = worktreeDir;
            }

            bool created = false;
            if (dir == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(worktreeDir)!);
                if (branch != null)
                {
                    bool branchExists = (await RunGitAsync(mainRepo, $"rev-parse --verify \"refs/heads/{branch}\"", 10_000)).ExitCode == 0;
                    if (branchExists)
                        await RunGitOrThrowAsync(mainRepo, $"worktree add \"{worktreeDir}\" \"{branch}\"", 60_000, $"{layerName} worktree add");
                    else if (target != null)
                    {
                        await RunGitOrThrowAsync(mainRepo, $"worktree add -b \"{branch}\" \"{worktreeDir}\" {target}", 60_000, $"{layerName} worktree create");
                        created = true;
                    }
                    else
                        throw new InvalidOperationException($"{layerName}: branch '{branch}' exists neither locally nor on origin.");
                }
                else if (target != null)
                {
                    await RunGitOrThrowAsync(mainRepo, $"worktree add --detach \"{worktreeDir}\" {target}", 60_000, $"{layerName} worktree create");
                    warnings.Add($"{layerName}: the manifest entry has no branch; running a detached worktree at {Short(target)}.");
                    created = true;
                }
                else
                {
                    await RunGitOrThrowAsync(mainRepo, $"worktree add --detach \"{worktreeDir}\" origin/dev", 60_000, $"{layerName} dev worktree");
                    warnings.Add(entry == null
                        ? $"{layerName}: no handover entry; running a dev worktree created from origin/dev."
                        : $"{layerName}: the handover entry has no usable branch or commit; running a dev worktree created from origin/dev.");
                    created = true;
                }
                dir = worktreeDir;
            }
            else if (!created && target == null)
            {
                warnings.Add(entry == null
                    ? $"{layerName}: no handover entry for this ticket; the worktree was left as it is."
                    : $"{layerName}: the handover does not pin a commit for this layer; the worktree was left as it is.");
            }

            // Bring the tree to the manifest commit, but only when the move cannot lose user work.
            var (_, headFull, _) = await RunGitAsync(dir, "rev-parse HEAD", 10_000);
            string currentBranch = await GitBranchAsync(dir);
            string commitShort = await GitCommitAsync(dir);

            if (target != null && !string.Equals(headFull, target, StringComparison.OrdinalIgnoreCase))
            {
                if (!await IsGitCleanAsync(dir))
                {
                    warnings.Add($"{layerName}: the worktree has uncommitted changes; it was left at {commitShort}.");
                }
                else
                {
                    bool safe =
                        (recordedCommit != null && await SameCommitAsync(dir, recordedCommit, headFull)) ||
                        (await RunGitAsync(mainRepo, $"merge-base --is-ancestor {headFull} {target}", 10_000)).ExitCode == 0 ||
                        (branch != null && (await RemoteReflogHashesAsync(mainRepo, branch)).Contains(headFull));

                    if (safe)
                    {
                        await RunGitOrThrowAsync(dir, $"reset --hard {target}", 30_000, $"{layerName} worktree reset");
                        commitShort = Short(target);
                    }
                    else
                        warnings.Add($"{layerName}: the worktree is at {commitShort}, not the handover commit {Short(target)}, and moving it is not provably safe; it was left as it is.");
                }
            }

            return (dir, currentBranch, commitShort);
        }

        /// <summary>The worktree registered for a branch, ignoring folder names and the main repo itself.</summary>
        private static string? FindBranchWorktree(List<WorktreeEntry> worktrees, string? branch, string mainFull) =>
            branch == null
                ? null
                : worktrees.FirstOrDefault(w =>
                    string.Equals(w.Branch, $"refs/heads/{branch}", StringComparison.Ordinal) &&
                    !NormalizePath(w.Path).Equals(mainFull, StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(w.Path))?.Path;

        /// <summary>The backend tree always gets a fresh copy of appsettings.Development.json from the main repo.</summary>
        private void CopyAppSettings(string backendDir)
        {
            string source = Path.Combine(_settings.MainBackendRepo, "RTProSL.Presentation", "appsettings.Development.json");
            if (!File.Exists(source))
                throw new InvalidOperationException($"appsettings source not found: {source}");

            string dest = Path.Combine(backendDir, "RTProSL.Presentation", "appsettings.Development.json");
            // When the backend tree is the main repo itself the file is already in place.
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(source, dest, overwrite: true);
        }

        /// <summary>Extracts <TICKET>/apply.sql from the handover branch, byte-for-byte. Missing file is not an error.</summary>
        private async Task WriteApplySqlFileAsync(HandoverHost host, string handoverRef)
        {
            string path = Path.Combine(HostDir(host.Ticket), "apply.sql");
            Directory.CreateDirectory(HostDir(host.Ticket));

            var psi = new ProcessStartInfo("git", $"-C \"{_settings.MainBackendRepo}\" show \"{handoverRef}:{host.Ticket}/apply.sql\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = new Process { StartInfo = psi };
            try
            {
                process.Start();
                using (var target = File.Create(path))
                    await process.StandardOutput.BaseStream.CopyToAsync(target);

                using var cts = new CancellationTokenSource(30_000);
                await process.WaitForExitAsync(cts.Token);

                if (process.ExitCode != 0 && File.Exists(path))
                    File.Delete(path);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        // --- SQL ---

        private async Task ApplySqlOrNoteAsync(HandoverHost host, List<string> warnings)
        {
            string sqlPath = Path.Combine(HostDir(host.Ticket), "apply.sql");
            if (!File.Exists(sqlPath))
            {
                // Contract: a ticket without apply.sql simply has no SQL — not a warning.
                HandleLine(host.Ticket, BackendPart, $"[handover] no apply.sql for {host.Ticket}; nothing to apply.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(host.BackendDirectory))
            {
                var (server, database, _, _) = ReadDatabaseTarget(host.BackendDirectory!);
                List<string> others = RunningSameDatabaseTickets(server, database, host.Ticket);
                if (others.Count > 0)
                {
                    warnings.Add($"apply.sql was not applied: {string.Join(", ", others)} running against the same database. Stop them and use Apply SQL.");
                    return;
                }
            }

            await ApplySqlInternalAsync(host);
        }

        private async Task ApplySqlInternalAsync(HandoverHost host)
        {
            string sqlPath = Path.Combine(HostDir(host.Ticket), "apply.sql");
            if (!File.Exists(sqlPath))
                throw new InvalidOperationException($"No apply.sql for {host.Ticket}.");
            if (string.IsNullOrWhiteSpace(host.BackendDirectory))
                throw new InvalidOperationException("The backend tree has not been resolved yet.");

            var (server, database, uid, password) = ReadDatabaseTarget(host.BackendDirectory!);

            HandleLine(host.Ticket, BackendPart, $"[handover] applying apply.sql to {database} on {server}...");

            // apply.sql is Windows-1252 (the SVN sources are ISO-8859-1); -f 1252 keeps sqlcmd from
            // re-reading it in the console code page, which would corrupt any non-ASCII byte.
            var psi = new ProcessStartInfo("sqlcmd", $"-S {server} -U {uid} -d {database} -i \"{sqlPath}\" -b -f 1252")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            // The password travels as an environment variable, not on the command line.
            psi.EnvironmentVariables["SQLCMDPASSWORD"] = password;

            using var process = new Process { StartInfo = psi };
            process.Start();
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            await process.WaitForExitAsync(cts.Token);
            string stdout = await stdoutTask;
            string stderr = await stderrTask;

            if (process.ExitCode != 0)
            {
                string tail = TrimTail(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
                HandleLine(host.Ticket, BackendPart, $"[handover] apply.sql FAILED: {tail}");
                throw new InvalidOperationException($"apply.sql failed: {tail}");
            }

            host.SqlAppliedUtc = DateTime.UtcNow;
            host.SqlAppliedRevision = host.SqlManifestRevision;
            host.SqlAppliedHash = HashFile(sqlPath);
            HandleLine(host.Ticket, BackendPart, $"[handover] apply.sql applied to {database} on {server}.");
        }

        /// <summary>Tickets of other hosts that are running against the same database (server + database match).</summary>
        private List<string> RunningSameDatabaseTickets(string server, string database, string exceptTicket)
        {
            List<HandoverHost> hosts;
            lock (_lock) hosts = _hosts.ToList();

            var matches = new List<string>();
            foreach (HandoverHost other in hosts)
            {
                if (other.Ticket == exceptTicket || string.IsNullOrWhiteSpace(other.BackendDirectory)) continue;
                if (!IsRunning(other, BackendPart) && !IsRunning(other, FrontendPart)) continue;
                try
                {
                    var (otherServer, otherDatabase, _, _) = ReadDatabaseTarget(other.BackendDirectory!);
                    if (string.Equals(otherServer.Trim(), server.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(otherDatabase.Trim(), database.Trim(), StringComparison.OrdinalIgnoreCase))
                        matches.Add(other.Ticket);
                }
                catch
                {
                    // Unreadable appsettings in another tree: cannot verify the target, do not block on it.
                }
            }
            return matches;
        }

        /// <summary>Reads the RTProDatabase connection string from the backend tree's appsettings.Development.json.</summary>
        private static (string Server, string Database, string Uid, string Password) ReadDatabaseTarget(string backendDir)
        {
            string path = Path.Combine(backendDir, "RTProSL.Presentation", "appsettings.Development.json");
            if (!File.Exists(path))
                throw new InvalidOperationException($"appsettings.Development.json not found in the backend tree: {path}");

            string connectionString;
            using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
            {
                if (!doc.RootElement.TryGetProperty("ConnectionStrings", out JsonElement connections) ||
                    !connections.TryGetProperty("RTProDatabase", out JsonElement conn) ||
                    conn.ValueKind != JsonValueKind.String)
                {
                    throw new InvalidOperationException("ConnectionStrings:RTProDatabase is missing from appsettings.Development.json.");
                }

                connectionString = conn.GetString()!;
            }

            var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string segment in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = segment.IndexOf('=');
                if (equals > 0)
                    parts[segment.Substring(0, equals).Trim()] = segment.Substring(equals + 1).Trim();
            }

            string Pick(params string[] keys) =>
                keys.Select(k => parts.TryGetValue(k, out string? v) ? v : null).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;

            string server = Pick("Server", "Data Source", "server");
            string database = Pick("Database", "Initial Catalog");
            string uid = Pick("uid", "User ID", "user");
            string password = Pick("password", "Pwd");

            if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(database) || string.IsNullOrWhiteSpace(uid))
                throw new InvalidOperationException("The RTProDatabase connection string is missing Server, Database or uid.");

            return (server, database, uid, password);
        }

        // --- receive files ---

        /// <summary>Runs the developer's configured Receive-Handover.ps1 for the ticket (manual button or the automatic run after a new handover).</summary>
        public Task RunReceiveAsync(string rawTicket)
        {
            string ticket = NormalizeTicket(rawTicket);
            return RunAsync(ticket, async () =>
            {
                HandoverHost host = GetHostOrThrow(ticket);
                ValidateReceivePrerequisites(host);
                await ReceiveCoreAsync(host);
                _store.SaveHosts(Snapshot());
                RaiseStateChanged();
            });
        }

        /// <summary>
        /// Passes the developer's Yes/No answer to the running script's stdin. Never called with a default
        /// and never on a timeout — the script waits as long as the developer takes.
        /// </summary>
        public void AnswerReceiveAsync(string rawTicket, string rawAnswer)
        {
            string ticket = NormalizeTicket(rawTicket);
            string answer = (rawAnswer ?? string.Empty).Trim().ToLowerInvariant();
            if (answer is not ("y" or "yes" or "n" or "no"))
                throw new InvalidOperationException("Answer the question with yes or no.");

            if (!_pendingReceiveQuestions.ContainsKey(ticket))
                throw new InvalidOperationException($"No question is waiting for {ticket}.");
            if (!_receiveProcesses.TryGetValue(ticket, out Process? process) || process.HasExited)
                throw new InvalidOperationException($"The receive run for {ticket} is no longer running.");

            process.StandardInput.WriteLine(answer[0] == 'y' ? "y" : "n");
            process.StandardInput.Flush();
            _pendingReceiveQuestions.TryRemove(ticket, out _);
            RaiseStateChanged();
        }

        /// <summary>
        /// Kills the ticket's running Receive-Handover.ps1. This is an abort, not an answer: the run
        /// reports failure and nothing is recorded as received. Deliberately outside the per-ticket
        /// gate, which the receive run itself holds.
        /// </summary>
        public void CancelReceive(string rawTicket)
        {
            string ticket = NormalizeTicket(rawTicket);
            if (!_receiveProcesses.TryGetValue(ticket, out Process? process) || process.HasExited)
                throw new InvalidOperationException($"No receive run is active for {ticket}.");
            TryKill(process);
        }

        /// <summary>
        /// The gates before a receive run: the host must be stopped (the script can reset its worktrees),
        /// the configured path must point at a real file, none of the five variables may still hold its
        /// placeholder (each offender is named), and the script must ask with Write-Host + bare Read-Host
        /// — a Read-Host prompt argument never reaches Smoke's output capture.
        /// </summary>
        private void ValidateReceivePrerequisites(HandoverHost host)
        {
            if (IsRunning(host, BackendPart) || IsRunning(host, FrontendPart))
                throw new InvalidOperationException($"Stop {host.Ticket} first: Receive-Handover.ps1 can reset the ticket's worktrees while it runs.");

            string scriptPath = _settings.ReceiveScriptPath.Trim();
            if (scriptPath.Length == 0)
                throw new InvalidOperationException("Receive files is disabled: set the path of your configured Receive-Handover.ps1 copy in the Handover settings.");
            if (!File.Exists(scriptPath))
                throw new InvalidOperationException($"Receive-Handover.ps1 not found: {scriptPath}");

            string scriptText = File.ReadAllText(scriptPath);

            List<string> placeholders = ReceiveScriptRules.FindPlaceholderSettings(scriptText);
            if (placeholders.Count > 0)
                throw new InvalidOperationException($"Receive-Handover.ps1 still holds placeholder value(s): {string.Join(", ", placeholders)}. Fill them in your own copy first.");

            if (ReceiveScriptRules.HasReadHostPrompts(scriptText))
                throw new InvalidOperationException(
                    "Receive-Handover.ps1 asks with a Read-Host prompt argument: that prompt is written to the console screen and never reaches Smoke's output capture, so the question would be invisible. Write the question with Write-Host and call Read-Host with no prompt argument (the Confirm-Continue contract), then run Receive files again.");
        }

        /// <summary>
        /// Runs the configured Receive-Handover.ps1 once, interactively: output streams live, each "[y/N]"
        /// question is passed to the developer with Yes/No buttons, and nothing is ever answered on their
        /// behalf. Exit 0 records the run; anything else fails with the log tail.
        /// </summary>
        private async Task ReceiveCoreAsync(HandoverHost host)
        {
            string ticket = host.Ticket;
            string scriptPath = _settings.ReceiveScriptPath.Trim();
            Directory.CreateDirectory(HostDir(ticket));
            string logPath = Path.Combine(HostDir(ticket), ReceivePart + ".log");

            StreamWriter logWriter = new(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
            var process = new Process
            {
                StartInfo = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\" -Ticket {ticket}")
                {
                    WorkingDirectory = Path.GetDirectoryName(scriptPath) ?? string.Empty,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
            };

            _receiveRunning.TryAdd(ticket, 0);
            _receiveProcesses[ticket] = process;
            RaiseStateChanged();

            var output = new StringBuilder();
            var outputLock = new object();
            string? copiedLine = null;

            void RaiseQuestion(string text)
            {
                if (text.Length == 0) return;
                if (_pendingReceiveQuestions.ContainsKey(ticket)) return;
                if (!ReceiveScriptRules.IsPromptTail(text)) return;
                // The pump flushes its leftover tail as a line at EOF: a prompt from an ended run is not a question.
                if (!_receiveProcesses.TryGetValue(ticket, out Process? running) || running.HasExited) return;
                _pendingReceiveQuestions[ticket] = text;
                RaiseStateChanged();
            }

            void OnTail(string tail) => RaiseQuestion(tail.Trim());

            void Emit(string line)
            {
                HandleLine(ticket, ReceivePart, line);
                RaiseQuestion(line.Trim());
                lock (outputLock)
                {
                    output.AppendLine(line);
                    if (copiedLine == null && ReceiveScriptRules.TryGetCopiedLine(line, out string? candidate))
                        copiedLine = candidate;
                    try { logWriter.WriteLine(line); } catch (IOException) { }
                }
            }

            try
            {
                if (!process.Start())
                    throw new InvalidOperationException("Could not start Receive-Handover.ps1: the run must be interactive (its questions are passed to you), and it refused to start.");

                Task stdoutTask = ReceiveScriptRules.PumpAsync(process.StandardOutput, Emit, OnTail);
                Task stderrTask = ReceiveScriptRules.PumpAsync(process.StandardError, Emit, OnTail);
                await process.WaitForExitAsync();
                await Task.WhenAll(stdoutTask, stderrTask);

                _pendingReceiveQuestions.TryRemove(ticket, out _);

                if (process.ExitCode != 0)
                    throw new InvalidOperationException($"Receive-Handover.ps1 failed (exit {process.ExitCode}). {TrimTail(output.ToString())}");

                host.LastReceiveUtc = DateTime.UtcNow;
                var (tipExit, tip, _) = await RunGitAsync(_settings.MainBackendRepo, $"rev-parse --verify \"origin/{_settings.HandoverBranch}\"", 15_000);
                host.LastReceiveCommit = tipExit == 0 ? tip : null;
                host.LastReceiveSummary = copiedLine;
            }
            finally
            {
                _receiveRunning.TryRemove(ticket, out _);
                _receiveProcesses.TryRemove(ticket, out _);
                _pendingReceiveQuestions.TryRemove(ticket, out _);
                logWriter.Dispose();
                process.Dispose();
                RaiseStateChanged();
            }
        }

        /// <summary>
        /// The optional automatic receive: after a resolve lands a new handover commit, run the script
        /// when the host is stopped and a configured copy exists. A failure becomes a warning, never a
        /// blocker for the run.
        /// </summary>
        private async Task MaybeAutoReceiveAsync(HandoverHost host, string? previousBackend, string? previousFrontend, List<string> warnings)
        {
            if (!_settings.AutoReceiveAfterResolve) return;

            bool changed = !string.Equals(host.ManifestBackendCommit ?? string.Empty, previousBackend ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(host.ManifestFrontendCommit ?? string.Empty, previousFrontend ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            if (!changed) return;
            if (IsRunning(host, BackendPart) || IsRunning(host, FrontendPart)) return;

            string scriptPath = _settings.ReceiveScriptPath.Trim();
            if (scriptPath.Length == 0 || !File.Exists(scriptPath)) return;

            try
            {
                await ReceiveCoreAsync(host);
            }
            catch (Exception ex)
            {
                warnings.Add($"Auto receive failed: {ex.Message}");
            }
        }

        // --- processes ---

        private void StartBackend(HandoverHost host)
        {
            string csproj = Path.Combine(host.BackendDirectory!, "RTProSL.Presentation", "RTProSL.Presentation.csproj");
            if (!File.Exists(csproj))
                throw new InvalidOperationException($"Backend project not found: {csproj}");

            var env = new Dictionary<string, string>
            {
                ["ASPNETCORE_URLS"] = $"http://localhost:{host.BackendPort}",
                ["ASPNETCORE_ENVIRONMENT"] = "Development",
            };

            StartProcess(host, BackendPart, "dotnet", $"run --project \"{csproj}\" --no-launch-profile", host.BackendDirectory!, env);
        }

        private async Task StartFrontendAsync(HandoverHost host)
        {
            string tree = host.FrontendDirectory!;
            string npmCmd = await ResolveNpmCmdAsync();

            // Dependencies are installed per worktree and reinstalled whenever package.json changes:
            // the frontend repo commits no lockfile, so a rebased handover can bring new dependencies.
            string packageHash = HashFile(Path.Combine(tree, "package.json"));
            bool depsMissing = !Directory.Exists(Path.Combine(tree, "node_modules"));
            bool depsChanged = packageHash.Length > 0 && packageHash != host.FrontendDepsHash;
            if (depsMissing || depsChanged)
            {
                HandleLine(host.Ticket, FrontendPart, depsChanged
                    ? "package.json changed since the last install; running npm install..."
                    : "node_modules is missing; running npm install...");
                int exit = await RunStreamingAsync(npmCmd, "install", tree, host.Ticket, FrontendPart, TimeSpan.FromMinutes(10));
                if (exit != 0)
                    throw new InvalidOperationException($"npm install failed in '{tree}' (exit {exit}). See the frontend log.");
                host.FrontendDepsHash = packageHash;
            }

            StartProcess(host, FrontendPart, npmCmd, $"start -- --port {host.FrontendPort}", tree, null);
        }

        /// <summary>Hex digest of a file's bytes, empty when the file is absent.</summary>
        private static string HashFile(string path)
        {
            if (!File.Exists(path)) return string.Empty;
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
        }

        /// <summary>
        /// Full path to npm.cmd, resolved once. Launching the bare name through Process.Start makes the npm
        /// shim resolve %~dp0 against the working directory, so npm looks for itself inside the worktree and
        /// dies with MODULE_NOT_FOUND; an absolute path avoids that.
        /// </summary>
        private async Task<string> ResolveNpmCmdAsync()
        {
            if (_npmCmdPath != null)
                return _npmCmdPath;

            var psi = new ProcessStartInfo("where.exe", "npm.cmd")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = new Process { StartInfo = psi };
            try
            {
                process.Start();
                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                using var cts = new CancellationTokenSource(15_000);
                await process.WaitForExitAsync(cts.Token);
                string? first = (await stdoutTask).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                if (process.ExitCode == 0 && first != null && File.Exists(first))
                    _npmCmdPath = first;
            }
            catch
            {
                // Fall through to the bare-name default.
            }

            return _npmCmdPath ?? "npm.cmd";
        }

        private void StartProcess(HandoverHost host, string part, string fileName, string arguments, string workingDirectory,
            Dictionary<string, string>? env)
        {
            Owned owned = _owned.GetOrAdd(host.Ticket, _ => new Owned());
            string logPath = Path.Combine(HostDir(host.Ticket), part + ".log");
            Directory.CreateDirectory(HostDir(host.Ticket));

            var psi = new ProcessStartInfo(fileName, arguments)
            {
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            if (env != null)
                foreach ((string key, string value) in env)
                    psi.EnvironmentVariables[key] = value;

            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var ownedPart = new OwnedPart
            {
                Process = process,
                Log = new StreamWriter(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true },
            };

            process.OutputDataReceived += (_, e) => { if (e.Data != null) HandleLine(host.Ticket, part, e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) HandleLine(host.Ticket, part, e.Data); };

            EventHandler exitedHandler = (_, _) => OnPartExited(ownedPart);
            ownedPart.ExitedHandler = exitedHandler;
            process.Exited += exitedHandler;

            try
            {
                if (!process.Start())
                    throw new InvalidOperationException($"Failed to start the {part} process.");
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch
            {
                process.Exited -= exitedHandler;
                ownedPart.Closed = true;
                ownedPart.Log.Dispose();
                process.Dispose();
                throw;
            }

            if (part == BackendPart)
            {
                owned.Backend = ownedPart;
                host.BackendPid = process.Id;
                host.BackendStartedUtc = process.StartTime.ToUniversalTime();
            }
            else
            {
                owned.Frontend = ownedPart;
                host.FrontendPid = process.Id;
                host.FrontendStartedUtc = process.StartTime.ToUniversalTime();
            }
        }

        private void OnPartExited(OwnedPart ownedPart)
        {
            lock (ownedPart.LogLock)
            {
                ownedPart.Closed = true;
                ownedPart.Log.Dispose();
            }
            ownedPart.Process.Dispose();
            RaiseStateChanged();
        }

        private void StopProcesses(HandoverHost host)
        {
            if (_owned.TryRemove(host.Ticket, out Owned? owned))
            {
                foreach (OwnedPart? part in new[] { owned?.Backend, owned?.Frontend })
                {
                    if (part is null) continue;
                    if (part.ExitedHandler != null) part.Process.Exited -= part.ExitedHandler;
                    TryKill(part.Process);
                    lock (part.LogLock)
                    {
                        part.Closed = true;
                        part.Log.Dispose();
                    }
                    part.Process.Dispose();
                }
            }

            // Also kill processes adopted from a previous Smoke run (recorded pid still alive).
            foreach ((int pid, DateTime startedUtc, string[] names) in new[]
            {
                (host.BackendPid, host.BackendStartedUtc, BackendProcessNames),
                (host.FrontendPid, host.FrontendStartedUtc, FrontendProcessNames),
            })
            {
                if (pid <= 0 || !MatchesAdopted(pid, startedUtc, names)) continue;
                try
                {
                    using var process = Process.GetProcessById(pid);
                    TryKill(process);
                }
                catch { }
            }

            host.BackendPid = 0;
            host.FrontendPid = 0;
        }

        private bool IsRunning(HandoverHost host, string part)
        {
            if (_owned.TryGetValue(host.Ticket, out Owned? owned))
            {
                OwnedPart? ownedPart = part == BackendPart ? owned?.Backend : owned?.Frontend;
                if (ownedPart != null)
                    return !ownedPart.Process.HasExited;
            }

            return part == BackendPart
                ? MatchesAdopted(host.BackendPid, host.BackendStartedUtc, BackendProcessNames)
                : MatchesAdopted(host.FrontendPid, host.FrontendStartedUtc, FrontendProcessNames);
        }

        private static bool MatchesAdopted(int pid, DateTime startedUtc, string[] allowedNames)
        {
            if (pid <= 0) return false;
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited) return false;
                if (!allowedNames.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)) return false;
                return (process.StartTime.ToUniversalTime() - startedUtc).Duration() < TimeSpan.FromSeconds(5);
            }
            catch { return false; }
        }

        /// <summary>Runs a command, streaming its output into the ticket's log; returns the exit code.</summary>
        private async Task<int> RunStreamingAsync(string fileName, string arguments, string workingDirectory, string ticket, string part, TimeSpan timeout)
        {
            var psi = new ProcessStartInfo(fileName, arguments)
            {
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = new Process { StartInfo = psi };

            // Also keep a file copy: the in-memory buffer dies with the Smoke session, and the
            // install-step failure tells the user to see the log.
            Directory.CreateDirectory(HostDir(ticket));
            var logLock = new object();
            using var logWriter = new StreamWriter(new FileStream(Path.Combine(HostDir(ticket), part + ".log"),
                FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };

            void Emit(string line)
            {
                HandleLine(ticket, part, line);
                try
                {
                    lock (logLock)
                    {
                        logWriter.WriteLine(line);
                    }
                }
                catch (ObjectDisposedException)
                {
                    // The process outlived the log writer (kill/timeout path); the buffer copy remains.
                }
            }

            process.OutputDataReceived += (_, e) => { if (e.Data != null) Emit(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) Emit(e.Data); };

            try
            {
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                using var cts = new CancellationTokenSource(timeout);
                await process.WaitForExitAsync(cts.Token);
                return process.ExitCode;
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                return -1;
            }
            catch
            {
                return -1;
            }
        }

        private void HandleLine(string ticket, string part, string line)
        {
            string key = $"{ticket}/{part}";
            lock (_lock)
            {
                if (!_logs.TryGetValue(key, out StringBuilder? log))
                {
                    log = new StringBuilder();
                    _logs[key] = log;
                }
                log.AppendLine(line);
                if (log.Length > MaxLogLength)
                    log.Remove(0, log.Length - LogTrimLength);
            }

            if (_owned.TryGetValue(ticket, out Owned? owned))
            {
                OwnedPart? ownedPart = part == BackendPart ? owned?.Backend : owned?.Frontend;
                if (ownedPart != null)
                {
                    lock (ownedPart.LogLock)
                    {
                        if (!ownedPart.Closed)
                        {
                            // Stop writing to the file once it is large; the in-memory buffer keeps the tail.
                            if (ownedPart.Log.BaseStream.Position < MaxLogFileBytes)
                                ownedPart.Log.WriteLine(line);
                            else
                            {
                                ownedPart.Closed = true;
                                ownedPart.Log.Dispose();
                            }
                        }
                    }
                }
            }

            if (MessageReceived != null)
                MessageReceived.Invoke(System.Text.Json.JsonSerializer.Serialize(new { type = "output", ticket, part, line }));
        }

        private static string ReadLogTail(string logPath)
        {
            try
            {
                if (File.Exists(logPath))
                {
                    using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    const long tailBytes = 256 * 1024;
                    bool truncated = fs.Length > tailBytes;
                    if (truncated)
                        fs.Seek(fs.Length - tailBytes, SeekOrigin.Begin);

                    using var reader = new StreamReader(fs);
                    string text = reader.ReadToEnd();
                    if (truncated)
                    {
                        int newline = text.IndexOf('\n');
                        if (newline >= 0)
                            text = text.Substring(newline + 1);
                    }
                    return text;
                }
            }
            catch { }
            return string.Empty;
        }

        // --- helpers ---

        private Task RunAsync(string ticket, Func<Task> work) =>
            RunAsync<object>(ticket, async () => { await work(); return null!; });

        private async Task<T> RunAsync<T>(string ticket, Func<Task<T>> work)
        {
            SemaphoreSlim gate = _gates.GetOrAdd(ticket, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try { return await work(); }
            finally { gate.Release(); }
        }

        private static string NormalizeTicket(string ticket)
        {
            string normalized = (ticket ?? string.Empty).Trim().ToUpperInvariant();
            if (!TicketRegex.IsMatch(normalized))
                throw new InvalidOperationException("Enter a Jira ticket key like SLWEB-13111.");
            return normalized;
        }

        private HandoverHost GetHostOrThrow(string ticket)
        {
            lock (_lock)
            {
                HandoverHost? host = _hosts.FirstOrDefault(h => h.Ticket == ticket);
                if (host == null)
                    throw new InvalidOperationException($"No host for {ticket}.");
                return host;
            }
        }

        private List<HandoverHost> Snapshot()
        {
            lock (_lock) return _hosts.ToList();
        }

        private List<int> TakenPorts(string exceptTicket)
        {
            lock (_lock)
            {
                return _hosts
                    .Where(h => h.Ticket != exceptTicket)
                    .SelectMany(h => new[] { h.BackendPort, h.FrontendPort })
                    .ToList();
            }
        }

        private static int AssignPort(int basePort, IEnumerable<int> taken)
        {
            HashSet<int> takenSet = new(taken);
            for (int port = basePort; port < basePort + 200; port++)
            {
                if (takenSet.Contains(port)) continue;
                if (IsFree(port)) return port;
            }
            throw new InvalidOperationException($"No free port in {basePort}-{basePort + 199}.");
        }

        private static bool IsFree(int port)
        {
            try
            {
                var listener = new TcpListener(IPAddress.Any, port);
                listener.Start();
                listener.Stop();
                return true;
            }
            catch (SocketException) { return false; }
            catch (ArgumentException) { return false; }
        }

        /// <summary>Points the frontend tree at this host's backend (gitignored file, regenerated by startup.js when absent).</summary>
        private static void WriteDevBaseUrl(HandoverHost host)
        {
            string dir = Path.Combine(host.FrontendDirectory!, "src", "store", "constants");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "devBaseUrl.js"), $"export const baseUrl = \"http://localhost:{host.BackendPort}/\";\n");
        }

        private static string HostDir(string ticket) => Path.Combine(Smoke.Data.DataWorkspaces.RoamingRoot, "Handover", ticket);

        /// <summary>True for trunk paths that must never be resolved: rooted, drive-lettered or containing '..'.</summary>
        private static bool IsUnsafeTrunkPath(string path) =>
            path.StartsWith('/') || path.StartsWith('\\') || path.Contains("..") || DriveRootRegex.IsMatch(path);

        /// <summary>Normalizes a path for comparison: full path, no trailing separator.</summary>
        private static string NormalizePath(string path) =>
            Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        /// <summary>True when both strings name the same commit in the repo.</summary>
        private static async Task<bool> SameCommitAsync(string repo, string left, string right)
        {
            var (exitA, hashA, _) = await RunGitAsync(repo, $"rev-parse --verify \"{left}^{{commit}}\"", 10_000);
            var (exitB, hashB, _) = await RunGitAsync(repo, $"rev-parse --verify \"{right}^{{commit}}\"", 10_000);
            return exitA == 0 && exitB == 0 && string.Equals(hashA, hashB, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Every commit the remote-tracking ref of a branch ever pointed at. The handover contract
        /// rebases and force-pushes the feature branch each time, so a worktree sitting on one of
        /// those commits is on the handover lineage: resetting it cannot orphan user work.
        /// </summary>
        private static async Task<HashSet<string>> RemoteReflogHashesAsync(string mainRepo, string branch)
        {
            var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var (exit, stdout, _) = await RunGitAsync(mainRepo, $"reflog show --format=%H \"refs/remotes/origin/{branch}\"", 15_000);
            if (exit != 0) return hashes;
            foreach (string raw in stdout.Split('\n'))
            {
                string hash = raw.Trim();
                if (hash.Length >= 7 && hash.All(char.IsAsciiHexDigit)) hashes.Add(hash);
            }
            return hashes;
        }

        /// <summary>One registered worktree: its folder and the branch checked out in it (null when detached).</summary>
        private sealed record WorktreeEntry(string Path, string? Branch);

        /// <summary>
        /// All worktrees registered in a repo. Lookup goes through this list rather than folder
        /// names: Receive-Handover.ps1 worktrees carry descriptive folder-name suffixes.
        /// </summary>
        private static async Task<List<WorktreeEntry>> ListWorktreesAsync(string mainRepo)
        {
            var (exit, stdout, _) = await RunGitAsync(mainRepo, "worktree list --porcelain", 15_000);
            var result = new List<WorktreeEntry>();
            if (exit != 0) return result;

            string? path = null;
            string? branch = null;
            void Flush()
            {
                if (path != null) result.Add(new WorktreeEntry(path, branch));
                path = null;
                branch = null;
            }

            foreach (string raw in stdout.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0) { Flush(); continue; }
                if (line.StartsWith("worktree ", StringComparison.Ordinal)) path = line.Substring("worktree ".Length);
                else if (line.StartsWith("branch ", StringComparison.Ordinal)) branch = line.Substring("branch ".Length);
            }
            Flush();
            return result;
        }

        private static async Task<bool> IsGitCleanAsync(string dir)
        {
            var (exit, stdout, _) = await RunGitAsync(dir, "status --porcelain", 15_000);
            return exit == 0 && string.IsNullOrWhiteSpace(stdout);
        }

        private static async Task<string> GitBranchAsync(string dir)
        {
            var (_, stdout, _) = await RunGitAsync(dir, "rev-parse --abbrev-ref HEAD", 10_000);
            return stdout;
        }

        private static async Task<string> GitCommitAsync(string dir)
        {
            var (_, stdout, _) = await RunGitAsync(dir, "rev-parse --short HEAD", 10_000);
            return stdout;
        }

        private static string Short(string commit) =>
            commit.Length > 10 ? commit.Substring(0, 10) : commit;

        private static async Task RunGitOrThrowAsync(string repo, string arguments, int timeoutMs, string what)
        {
            var (exit, stdout, stderr) = await RunGitAsync(repo, arguments, timeoutMs);
            if (exit != 0)
                throw new InvalidOperationException($"{what} failed: git {arguments} (exit {exit}) {TrimTail(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr)}");
        }

        private static async Task<(int ExitCode, string StdOut, string StdErr)> RunGitAsync(string repo, string arguments, int timeoutMs)
        {
            var psi = new ProcessStartInfo("git", $"-C \"{repo}\" {arguments}")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = new Process { StartInfo = psi };
            try
            {
                process.Start();
                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                var stderrTask = process.StandardError.ReadToEndAsync();

                using var cts = new CancellationTokenSource(timeoutMs);
                await process.WaitForExitAsync(cts.Token);
                return (process.ExitCode, (await stdoutTask).Trim(), (await stderrTask).Trim());
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                return (-1, string.Empty, "timed out");
            }
            catch (Exception ex)
            {
                return (-1, string.Empty, ex.Message);
            }
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch { }
        }

        private static string? JoinWarnings(List<string> warnings) =>
            warnings.Count == 0 ? null : string.Join(" ", warnings);

        private static string? TrimOrNull(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string TrimTail(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            text = text.Trim();
            return text.Length <= 300 ? text : text.Substring(text.Length - 300);
        }

        private void RaiseStateChanged()
        {
            StateChanged?.Invoke();
            if (MessageReceived != null)
                MessageReceived.Invoke(System.Text.Json.JsonSerializer.Serialize(new { type = "state" }));
        }

        private sealed class Owned
        {
            public OwnedPart? Backend;
            public OwnedPart? Frontend;
        }

        private sealed class OwnedPart
        {
            public Process Process = null!;
            public StreamWriter Log = null!;
            public readonly object LogLock = new();
            public bool Closed;
            public EventHandler? ExitedHandler;
        }
    }
}