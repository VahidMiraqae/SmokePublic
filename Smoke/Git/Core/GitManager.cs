using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Smoke.Git.Models;
using Smoke.Git.Services;
using Smoke.Common.GitInCSharp;
using Smoke.Common.WinCmd;

namespace Smoke.Git.Core;

/// <summary>
/// Headless port of GitMyWay's git section (GitRepoVm + GitRepoVm.Commands + GitRepoCollectionVm).
/// Owns one state entry per open repository tab, runs git through Smoke.Common's GitRepo, and
/// exposes everything as plain data for the web UI. Free of any UI dependency.
/// </summary>
public class GitManager
{
    private readonly object _lock = new object();
    private readonly GitSettingsStore _store = new();
    private readonly GitSettings _settings;
    private readonly Dictionary<string, RepoState> _repos = new();
    private readonly List<string> _order = new();
    // Linked worktrees opened as states (not tabs, not persisted): worktree id -> parent repo id.
    private readonly Dictionary<string, string> _worktreeParent = new();

    public GitManager()
    {
        _settings = _store.Load();
        foreach (var cfg in _settings.Repos)
        {
            if (string.IsNullOrWhiteSpace(cfg.Id)) cfg.Id = Guid.NewGuid().ToString("N");
            var state = new RepoState(cfg);
            _repos[cfg.Id] = state;
            _order.Add(cfg.Id);
        }

        // Each repo runs its own `git` processes; refresh them concurrently.
        Parallel.ForEach(_repos.Values, state =>
        {
            try { state.Refresh(); }
            catch { /* a broken repo must not stop startup; it shows its error when opened */ }
        });
    }

    // ---------------------------------------------------------------------
    // Repo tabs
    // ---------------------------------------------------------------------

    public string AddRepo(string directory)
    {
        var cfg = new GitRepoConfig { Id = Guid.NewGuid().ToString("N"), RepositoryDir = directory ?? string.Empty };
        var state = new RepoState(cfg);
        // Refresh before publishing, so no reader can see a state that has not run git yet. Git runs outside the lock.
        state.Refresh();
        lock (_lock)
        {
            _repos[cfg.Id] = state;
            _order.Add(cfg.Id);
            Persist();
        }
        return cfg.Id;
    }

    /// <summary>Runs git init in an existing folder, then adds it. Failures come back in the result, not as exceptions.</summary>
    public object InitRepo(string directory)
    {
        if (!Directory.Exists(directory)) return new { failures = new[] { $"Folder '{directory}' does not exist." } };
        var result = GitRepo.Init(directory);
        if (!result.Succeeded) return new { failures = new[] { $"Init: {result.Message}" } };
        return new { failures = Array.Empty<string>(), id = AddRepo(directory), state = GetState() };
    }

    /// <summary>Clones url into parentDirectory/name, then adds it.</summary>
    public object CloneRepo(string url, string parentDirectory, string name)
    {
        if (!Directory.Exists(parentDirectory)) return new { failures = new[] { $"Folder '{parentDirectory}' does not exist." } };
        var result = GitRepo.Clone(url, parentDirectory, name);
        if (!result.Succeeded) return new { failures = new[] { $"Clone: {result.Message}" } };
        return new { failures = Array.Empty<string>(), id = AddRepo(Path.Combine(parentDirectory, name)), state = GetState() };
    }

    public void CloseRepo(string id)
    {
        lock (_lock)
        {
            foreach (var child in _worktreeParent.Where(p => p.Value == id).Select(p => p.Key).ToList())
            {
                _repos.Remove(child);
                _worktreeParent.Remove(child);
            }
            _repos.Remove(id);
            _order.Remove(id);
            Persist();
        }
    }

    /// <summary>Moves a repo tab to <paramref name="index"/> in the tab strip and keeps that order after restart.</summary>
    public void MoveRepo(string id, int index)
    {
        lock (_lock)
        {
            var from = _order.IndexOf(id);
            if (from < 0) return;
            _order.RemoveAt(from);
            _order.Insert(Math.Clamp(index, 0, _order.Count), id);
            Persist();
        }
    }

    /// <summary>Opens a linked worktree of repo <paramref name="parentId"/> as a state without a tab.
    /// The main worktree maps to the parent itself. Reuses the state on later calls.</summary>
    public object OpenWorktree(string parentId, string path)
    {
        var target = string.Empty;
        lock (_lock)
        {
            if (!_repos.TryGetValue(parentId, out var parent)) return RepoNotFound();
            target = NormalizePath(path);
            if (NormalizePath(parent.Config.RepositoryDir) == target) return new { failures = Array.Empty<string>(), id = parentId };

            var existing = FindWorktreeState(parentId, target);
            if (existing is not null) return new { failures = Array.Empty<string>(), id = existing };
        }

        // Refresh outside the lock; the state is published only after it has run git.
        var cfg = new GitRepoConfig { Id = Guid.NewGuid().ToString("N"), RepositoryDir = path };
        var state = new RepoState(cfg);
        state.Refresh();
        lock (_lock)
        {
            // Another request may have opened the same worktree while this one was refreshing.
            var raced = FindWorktreeState(parentId, target);
            if (raced is not null) return new { failures = Array.Empty<string>(), id = raced };
            _repos[cfg.Id] = state;
            _worktreeParent[cfg.Id] = parentId;
        }
        return new { failures = Array.Empty<string>(), id = cfg.Id };
    }

    /// <summary>Id of an open worktree state of <paramref name="parentId"/> at the normalized path, or null. Caller holds _lock.</summary>
    private string? FindWorktreeState(string parentId, string normalizedTarget) =>
        _worktreeParent.Where(p => p.Value == parentId && NormalizePath(_repos[p.Key].Config.RepositoryDir) == normalizedTarget)
            .Select(p => p.Key).FirstOrDefault();

    private static string NormalizePath(string path) => Path.GetFullPath(path).TrimEnd('\\', '/').ToLowerInvariant();

    /// <summary>Short form of a commit id: its first seven characters, or the whole id when shorter.</summary>
    private static string ShortId(string commitId) => commitId[..Math.Min(7, commitId.Length)];

    /// <summary>Joins a repo-relative path (forward slashes) onto a root directory.</summary>
    private static string CombineRepoPath(string root, string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

    public void SetRepoDirectory(string id, string directory)
    {
        var state = Get(id);
        if (state is null) return;
        state.Config.RepositoryDir = directory ?? string.Empty;
        Persist();
        state.InvalidateRemotes();
        state.Refresh();
    }

    public void RenameRepoTab(string id, string name)
    {
        var state = Get(id);
        if (state is null) return;
        state.Config.DisplayName = name;
        state.InvalidateDto();
        Persist();
    }

    // ---------------------------------------------------------------------
    // State
    // ---------------------------------------------------------------------

    /// <summary>Lightweight repo list for the tab strip: id and display name only.
    /// Callers fetch one repo's full detail through <see cref="GetRepoState"/>,
    /// so opening the page no longer builds every repo's tree and shells out to
    /// git log for each of them.</summary>
    public object GetState()
    {
        lock (_lock)
        {
            return new
            {
                repos = _order.Where(_repos.ContainsKey).Select(id => _repos[id].TabDto()).ToList()
            };
        }
    }

    public object? GetRepoState(string id) => Get(id)?.ToDtoOrBusy();

    /// <summary>One page of commits for the selected branch, used by infinite scroll.</summary>
    public object? GetCommitPage(string id, int skip, int count, string? query, bool allRefs) => Get(id)?.GetCommitPage(skip, count, query, allRefs);

    private RepoState? Get(string id)
    {
        lock (_lock)
        {
            return _repos.TryGetValue(id, out var s) ? s : null;
        }
    }

    private void Persist()
    {
        lock (_lock)
        {
            _settings.Repos = _order.Where(_repos.ContainsKey).Select(id => _repos[id].Config).ToList();
        }
        _store.Save(_settings);
    }

    // ---------------------------------------------------------------------
    // Command entry points. Each returns the repo's refreshed state plus any failures.
    // ---------------------------------------------------------------------

    /// <param name="snapshotBefore">Set by the periodic refresh: the DTO built here is cached under this signature.</param>
    private object Run(string id, Action<RepoState, List<string>> work, string? snapshotBefore = null)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();

        var failures = new List<string>();
        try
        {
            state.RunGuarded(() => work(state, failures));
        }
        catch (Exception ex)
        {
            failures.Add(ex.Message);
        }

        state.Refresh();
        var dto = state.ToDto();
        if (snapshotBefore is not null && failures.Count == 0) state.CacheDto(snapshotBefore, dto);
        return new { failures, state = dto };
    }

    /// <summary>The 5 s poll. One for-each-ref and one status read form the signature; when it matches the
    /// last built state, the cached DTO is returned without a refresh or a DTO build.</summary>
    public object Refresh(string id)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();
        // Zero-wait read: while a fetch, pull or push holds the repo lock, answer with the last snapshot marked busy.
        if (!Monitor.TryEnter(state))
        {
            var busy = state.BusyDto();
            if (busy is not null) return new { failures = new List<string>(), state = busy };
            Monitor.Enter(state); // nothing built yet to show: wait as before
        }
        try
        {
            var before = state.ReadSnapshot();
            if (before is not null && state.TryGetCachedDto(before, out var cached))
                return new { failures = new List<string>(), state = cached };
            return Run(id, (_, _) => { }, before);
        }
        finally
        {
            Monitor.Exit(state);
        }
    }

    public object SetFilter(string id, string filter)
    {
        var state = Get(id);
        if (state is null) return new { failures = Array.Empty<string>() };
        state.Filter = filter ?? string.Empty;
        state.InvalidateDto();
        return new { failures = Array.Empty<string>(), state = state.ToDto() };
    }

    public object SetExpanded(string id, string path, bool expanded)
    {
        var state = Get(id);
        if (state is null) return new { failures = Array.Empty<string>() };
        state.SetExpanded(path, expanded);
        state.InvalidateDto();
        // Return the rebuilt state so the tree reflects the new expansion immediately.
        return new { failures = Array.Empty<string>(), state = state.ToDto() };
    }

    /// <summary>Picks which branch the commits column shows. Null/empty falls back to the
    /// checked-out branch.</summary>
    public object SetSelectedBranch(string id, string branch)
    {
        var state = Get(id);
        if (state is null) return new { failures = Array.Empty<string>() };
        state.SelectedBranch = string.IsNullOrWhiteSpace(branch) ? null : branch;
        state.InvalidateDto();
        return new { failures = Array.Empty<string>(), state = state.ToDto() };
    }

    public object SetAllExpanded(string id, bool expanded)
    {
        var state = Get(id);
        if (state is null) return new { failures = Array.Empty<string>() };
        state.SetAllExpanded(expanded);
        state.InvalidateDto();
        return new { failures = Array.Empty<string>(), state = state.ToDto() };
    }

    public object OpenRepoDirectory(string id)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(state.Config.RepositoryDir)
            {
                UseShellExecute = true
            });
            return new { failures = Array.Empty<string>() };
        }
        catch (Exception ex)
        {
            return new { failures = new[] { ex.Message } };
        }
    }


    // Branch lifecycle
    /// <summary>A ref name starting with '-' would be read by git as an option.</summary>
    private static void RejectOptionLike(params string?[] refs)
    {
        foreach (var r in refs)
            if (r is not null && r.TrimStart().StartsWith('-'))
                throw new ArgumentException($"Invalid name '{r}'.");
    }

    public object Checkout(string id, string branch) => Run(id, (s, f) =>
    {
        RejectOptionLike(branch);
        if (!s.Ok(s.Repo.Checkout(branch), $"Checkout '{branch}'", f)) return;
        // Selection follows the checkout, so the commits column shows what's now current.
        s.SelectedBranch = null;
    });

    public object CreateBranch(string id, string name, string? startPoint) =>
        Run(id, (s, f) =>
        {
            RejectOptionLike(name, startPoint);
            s.Ok(s.Repo.CreateBranch(name, startPoint ?? string.Empty), $"Create branch '{name}'", f);
        });


    public object RenameBranch(string id, string oldName, string newName, bool renameRemote) =>
        Run(id, (s, f) =>
        {
            var remoteName = s.Branches.FirstOrDefault(b => b.Name == oldName)?.RemoteName;
            if (!s.Ok(s.Repo.RenameBranch(oldName, newName), $"Rename '{oldName}'", f)) return;

            // Same follow-up the desktop app offers: push the new name, then drop the old one.
            if (renameRemote && !string.IsNullOrWhiteSpace(remoteName))
            {
                if (s.Ok(s.Repo.Push(newName), $"Push '{newName}'", f))
                    s.Ok(s.Repo.DeleteRemoteBranch(remoteName!), $"Delete remote '{remoteName}'", f);
            }
        });

    public object PinBranch(string id, string branch, bool pinned) =>
        Run(id, (s, _) =>
        {
            if (pinned) { if (!s.Config.PinnedBranches.Contains(branch)) s.Config.PinnedBranches.Add(branch); }
            else s.Config.PinnedBranches.Remove(branch);
            Persist();
        });

    public object ResolveConflict(string id, string path, string? side) => Run(id, (s, f) => s.Ok(s.Repo.ResolveConflict(path, side), $"Resolve '{path}'", f));

    public object GetWorktrees(string id)
    {
        var state = Get(id);
        if (state is null) return new { worktrees = (object?)null };
        var listed = state.Repo.GetWorktrees();
        PruneWorktreeStates(id, listed);
        return new { worktrees = listed.Select(w => new { path = w.Path, branch = w.Branch }).ToList() };
    }

    /// <summary>Drops worktree states of <paramref name="parentId"/> whose folder is no longer listed by
    /// `git worktree list`. Tabs are not worktree states, so open tabs are untouched. An empty list means
    /// the listing failed (the main worktree is always listed), so nothing is pruned then.</summary>
    private void PruneWorktreeStates(string parentId, List<(string Path, string? Branch)> listed)
    {
        if (listed.Count == 0) return;
        lock (_lock)
        {
            var keep = listed.Select(w => NormalizePath(w.Path)).ToHashSet();
            foreach (var child in _worktreeParent.Where(p => p.Value == parentId).Select(p => p.Key).ToList())
            {
                if (keep.Contains(NormalizePath(_repos[child].Config.RepositoryDir))) continue;
                _repos.Remove(child);
                _worktreeParent.Remove(child);
            }
        }
    }

    public object GetSubmodules(string id) => new { submodules = Get(id)?.Repo.GetSubmodules().Select(m => new { path = m.Path, commitId = m.CommitId, state = m.State }).ToList() };

    public object AddWorktree(string id, string path, string branch) => Run(id, (s, f) => s.Ok(s.Repo.AddWorktree(path, branch), $"Add worktree '{path}'", f));

    public object RemoveWorktree(string id, string path) => Run(id, (s, f) => s.Ok(s.Repo.RemoveWorktree(path), $"Remove worktree '{path}'", f));

    public object UpdateSubmodules(string id) => Run(id, (s, f) => s.Ok(s.Repo.UpdateSubmodules(), "Update submodules", f));

    // Remote management
    public object AddRemote(string id, string name, string url) => Run(id, (s, f) => s.Ok(s.Repo.AddRemote(name, url), $"Add remote '{name}'", f));

    public object RemoveRemote(string id, string name) => Run(id, (s, f) => s.Ok(s.Repo.RemoveRemote(name), $"Remove remote '{name}'", f));

    public object RenameRemote(string id, string oldName, string newName) => Run(id, (s, f) => s.Ok(s.Repo.RenameRemote(oldName, newName), $"Rename remote '{oldName}'", f));

    // Sync with a remote (origin unless the caller picks another)
    public object Fetch(string id, string remote = "origin") => Run(id, (s, f) => s.Ok(s.Repo.Fetch(true, remote), $"Fetch {remote}", f));

    public object Pull(string id, string remote = "origin") => Run(id, (s, f) => s.Ok(s.Repo.Pull(false, remote), "Pull (merge)", f));

    public object PullRebase(string id, string remote = "origin") => Run(id, (s, f) =>
    {
        var branch = s.CheckedOut();
        if (branch is null) return;

        if (branch.HasChanges)
        {
            if (!s.Ok(s.Repo.CommitAll(DateTimeOffset.Now + " " + branch.ChangesDescription), "Commit working changes", f)) return;
            // On a failed pull (e.g. rebase conflict) keep the work-in-progress commit; resetting
            // on top of a paused rebase would corrupt it.
            if (!s.Ok(s.Repo.Pull(true, remote), "Pull (rebase)", f)) return;
            s.FastUnCommit(branch, f);
        }
        else
        {
            s.Ok(s.Repo.Pull(true, remote), "Pull (rebase)", f);
        }
    });

    public object Push(string id, string branch, bool forceWithLease, string remote = "origin") => Run(id, (s, f) =>
    {
        RejectOptionLike(branch);
        s.Ok(s.Repo.Push(branch, forceWithLease, remote), forceWithLease ? $"Force-push '{branch}'" : $"Push '{branch}'", f);
    });

    public object SetUpstream(string id, string branch, string upstreamRef) =>
        Run(id, (s, f) =>
        {
            RejectOptionLike(branch, upstreamRef);
            s.Ok(s.Repo.SetUpstream(branch, upstreamRef), $"Set upstream for '{branch}'", f);
        });

    // Integrate
    public object MergeIntoCurrent(string id, string branch) => Run(id, (s, f) =>
    {
        RejectOptionLike(branch);
        s.Ok(s.Repo.Merge(branch), $"Merge '{branch}'", f);
    });

    public object SquashMerge(string id, string branch, string message, bool amend, string[] paths) => Run(id, (s, f) =>
    {
        if (!s.Ok(s.Repo.SquashMerge(branch), $"Squash merge '{branch}'", f)) return;
        if (paths.Length > 0) s.Ok(s.Repo.Stage(paths), "Stage", f);
        s.Ok(s.Repo.Commit(message, paths.Length > 0 ? paths : null, amend), "Commit", f);
    });

    public object RebaseOnto(string id, string branch) => Run(id, (s, f) =>
    {
        if (!s.Ok(s.Repo.Fetch(true), "Fetch", f)) return;
        var target = s.Repo.RemoteTrackingBranchExists(branch) ? $"origin/{branch}" : branch;
        s.Ok(s.Repo.RebaseOnto(target), $"Rebase onto '{target}'", f);
    });

    public object InteractiveRebase(string id, string baseId, GitRepo.RebaseStep[] steps) => Run(id, (s, f) =>
        s.Ok(s.Repo.InteractiveRebase(baseId, steps), "Interactive rebase", f));

    // Paused-operation escape hatches
    public object AbortOperation(string id) => Run(id, (s, f) =>
    {
        var result = s.OperationState switch
        {
            GitOperationState.Rebasing => s.Repo.RebaseAbort(),
            GitOperationState.Merging => s.Repo.MergeAbort(),
            GitOperationState.CherryPicking => s.Repo.CherryPickAbort(),
            GitOperationState.Reverting => s.Repo.RevertAbort(),
            GitOperationState.Bisecting => s.Repo.BisectReset(),
            _ => CommandResult.Failure("Nothing to abort."),
        };
        s.Ok(result, "Abort", f);
    });

    public object ContinueOperation(string id) => Run(id, (s, f) =>
    {
        var result = s.OperationState switch
        {
            GitOperationState.Rebasing => s.Repo.RebaseContinue(),
            GitOperationState.CherryPicking => s.Repo.CherryPickContinue(),
            GitOperationState.Reverting => s.Repo.RevertContinue(),
            _ => CommandResult.Failure("Nothing to continue."),
        };
        s.Ok(result, "Continue", f);
    });

    public object SkipOperation(string id) => Run(id, (s, f) => s.Ok(s.Repo.RebaseSkip(), "Skip", f));

    // Browser diff viewer. Read-only, so deliberately NOT via Run() -- that would re-refresh
    // the whole repo on every call, which is wasteful for a file list that never changes the repo.
    public object GetDiffFiles(string id, string mode, string? commit, string? baseRef = null)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();
        var isCompare = string.Equals(mode, "compare", StringComparison.OrdinalIgnoreCase);
        if (isCompare && (string.IsNullOrWhiteSpace(baseRef) || string.IsNullOrWhiteSpace(commit)))
            return new { failures = new[] { "Compare mode needs a base and a target ref." } };
        var isCommitMode = string.Equals(mode, "commit", StringComparison.OrdinalIgnoreCase);
        if (isCommitMode && string.IsNullOrWhiteSpace(commit))
            return new { failures = new[] { "A commit id is required for commit mode." } };
        var commitId = isCommitMode ? commit : null;
        var failures = new List<string>();
        var files = new List<DiffFileDto>();
        try
        {
            state.RunGuarded(() =>
            {
                // A repo with no commits yet makes `git diff HEAD` fail. That must not hide the
                // untracked list below, which does not depend on HEAD at all.
                var ns = isCompare ? state.Repo.GetCompareNameStatus(baseRef!, commit!) : state.Repo.GetDiffNameStatus(commitId);
                if (ns.Succeeded)
                {
                    var num = isCompare ? state.Repo.GetCompareNumStat(baseRef!, commit!) : state.Repo.GetDiffNumStat(commitId);
                    files = ParseDiffFiles(ns.Output ?? "", num.Succeeded ? num.Output ?? "" : "");
                }
                else
                {
                    failures.Add($"Read diff: {ns.Message}");
                }

                // `git diff HEAD` never reports untracked files, so add them separately -- but
                // only for the working tree, where they are actually part of "what changed".
                if (commitId is null)
                {
                    var untracked = state.Repo.GetUntrackedFiles();
                    if (untracked.Succeeded)
                        foreach (var path in SplitZ(untracked.Output ?? ""))
                            files.Add(DescribeUntracked(state.Repo.Directory, path));
                }
            });
        }
        catch (Exception ex) { failures.Add(ex.Message); }
        return new { failures, files };
    }

    public object GetDiffPatch(string id, string mode, string? commit, string path, string? oldPathFromClient = null, string? baseRef = null)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();
        var isCompare = string.Equals(mode, "compare", StringComparison.OrdinalIgnoreCase);
        if (isCompare && (string.IsNullOrWhiteSpace(baseRef) || string.IsNullOrWhiteSpace(commit)))
            return new { failures = new[] { "Compare mode needs a base and a target ref." } };
        if (string.IsNullOrWhiteSpace(path)) return new { failures = new[] { "A file path is required." } };

        // The path is user-supplied, so reject anything that resolves outside the repo directory.
        // GetFullPath alone is lexical, so reparse points are resolved before the string compare --
        // otherwise a junction inside the repo could point the untracked `--no-index` read at
        // any file on the machine.
        var root = Path.GetFullPath(state.Repo.Directory);
        if (!TryResolveInsideRepo(root, path)) return new { failures = new[] { "Invalid path." } };

        var isCommitMode = string.Equals(mode, "commit", StringComparison.OrdinalIgnoreCase);
        if (isCommitMode && string.IsNullOrWhiteSpace(commit))
            return new { failures = new[] { "A commit id is required for commit mode." } };
        var commitId = isCommitMode ? commit : null;
        var oldPath = string.IsNullOrWhiteSpace(oldPathFromClient) ? null : oldPathFromClient;
        var failures = new List<string>();
        var patch = string.Empty;
        var tooLarge = false;
        // The React library builds its split view from the two full file contents, not from the
        // hunks alone -- without them the panel renders empty. The old side is always the parent
        // (or HEAD) revision; the new side is the commit itself, or the working tree on disk.
        var oldContent = string.Empty;
        var newContent = string.Empty;
        try
        {
            state.RunGuarded(() =>
            {
                var result = isCompare
                    ? state.Repo.GetComparePatch(baseRef!, commit!, path, oldPath)
                    : commitId is null && state.Repo.IsUntracked(path)
                        ? state.Repo.GetUntrackedPatch(path)
                        : state.Repo.GetDiffPatch(commitId, path, oldPath);
                if (!result.Succeeded) { failures.Add($"Read diff: {result.Message}"); return; }

                // A very large patch would be megabytes of JSON handed to a renderer that cannot
                // usefully display it; refuse instead of freezing the page.
                if (result.Output.Length > MaxPatchChars)
                {
                    tooLarge = true;
                    return;
                }
                patch = result.Output;

                // The old side is read from the old path so a rename shows its real previous text
                // rather than an empty file.
                var oldRev = isCompare ? baseRef! : commitId is null ? "HEAD" : $"{commitId}~1";
                // Working tree = whatever is on disk right now (this is what shows unstaged edits).
                // Commit = the file as of that commit.
                if (isCompare || commitId is not null)
                {
                    // Both sides are git revisions: one cat-file process fetches them together.
                    var newRev = isCompare ? commit! : commitId!;
                    var contents = state.Repo.GetFileContentsByRev(new[] { (oldRev, oldPath ?? path), (newRev, path) });
                    oldContent = contents[0];
                    newContent = contents[1];
                }
                else
                {
                    oldContent = state.Repo.GetFileContentByRev(oldRev, oldPath ?? path).Output ?? string.Empty;
                    newContent = ReadWorkingFile(state.Repo.Directory, path);
                }
            });
        }
        catch (Exception ex) { failures.Add(ex.Message); }
        return new { failures, patch, oldContent, newContent, tooLarge };
    }

    private static object RepoNotFound() => new { failures = new[] { "Repository not found." } };

    private const int FileHistoryCount = 100;

    /// <summary>Read-only, like the diff reads: who last changed each line of a file, or its commit history.</summary>
    public object GetFileBlame(string id, string path)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();
        if (string.IsNullOrWhiteSpace(path) || !TryResolveInsideRepo(Path.GetFullPath(state.Repo.Directory), path))
            return new { failures = new[] { "Invalid path." } };
        var failures = new List<string>();
        var lines = new List<object>();
        try
        {
            state.RunGuarded(() =>
            {
                var result = state.Repo.GetBlame(path);
                if (!result.Succeeded) { failures.Add($"Blame: {result.Message}"); return; }
                lines = GitBlameLine.Parse(result.Output ?? "").Select(l => (object)new
                {
                    line = l.LineNumber, shortId = l.ShortId, id = l.CommitId, author = l.Author, date = l.Date, summary = l.Summary, content = l.Content,
                }).ToList();
            });
        }
        catch (Exception ex) { failures.Add(ex.Message); }
        return new { failures, lines };
    }

    public object GetFileHistory(string id, string path)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();
        if (string.IsNullOrWhiteSpace(path) || !TryResolveInsideRepo(Path.GetFullPath(state.Repo.Directory), path))
            return new { failures = new[] { "Invalid path." } };
        var failures = new List<string>();
        var commits = new List<object>();
        try
        {
            state.RunGuarded(() =>
            {
                commits = GitCommitLog.Parse(state.Repo.GetFileHistory(path, FileHistoryCount)).Select(c => (object)new
                {
                    id = c.Id, shortId = c.ShortId, authorName = c.AuthorName, date = c.Date, message = c.Message,
                }).ToList();
            });
        }
        catch (Exception ex) { failures.Add(ex.Message); }
        return new { failures, commits };
    }

    /// <summary>Patches larger than this are refused: they would be megabytes of JSON sent to a
    /// renderer that cannot usefully show them.</summary>
    private const int MaxPatchChars = 2_000_000;

    /// <summary>Rejects a user-supplied path that is absolute, escapes the repo root, or reaches
    /// outside it through a symlink or junction. GetFullPath is purely lexical, so the final
    /// target has to be resolved before it can be compared.</summary>
    private static bool TryResolveInsideRepo(string root, string path)
    {
        try
        {
            var resolved = Path.GetFullPath(CombineRepoPath(root, path));
            if (!IsUnder(resolved, root)) return false;

            var info = new FileInfo(resolved);
            if (!info.Exists) return true;
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            return target is null || IsUnder(Path.GetFullPath(target.FullName), root);
        }
        catch { return false; }

        static bool IsUnder(string candidate, string root) =>
            candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || string.Equals(candidate, root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>An untracked file as a list entry: status `?`, plus whatever the working copy
    /// itself reveals about size and binary-ness (git has no stat for a file it does not track).</summary>
    private static DiffFileDto DescribeUntracked(string root, string path)
    {
        var dto = new DiffFileDto { Path = path, Status = "?" };
        try
        {
            var full = CombineRepoPath(root, path);
            if (!File.Exists(full)) return dto;
            // One streamed pass: a NUL byte anywhere means binary, and newlines are counted per chunk,
            // so the file is never held in memory whole.
            using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 81920, FileOptions.SequentialScan);
            var buffer = new byte[81920];
            long newlines = 0;
            long total = 0;
            byte last = 0;
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (var i = 0; i < read; i++)
                {
                    var b = buffer[i];
                    if (b == 0)
                    {
                        dto.Binary = true;
                        return dto;
                    }
                    if (b == (byte)'\n') newlines++;
                }
                total += read;
                last = buffer[read - 1];
            }
            dto.Additions = total == 0 ? 0 : (int)(newlines + (last == (byte)'\n' ? 0 : 1));
        }
        catch { dto.Binary = true; }
        return dto;
    }

    /// <summary>Reads a file from the working tree; returns empty text when it is missing or
    /// unreadable, since a binary or removed file should not fail the whole diff request.</summary>
    private static string ReadWorkingFile(string root, string path)
    {
        try
        {
            var full = CombineRepoPath(root, path);
            return File.Exists(full) ? File.ReadAllText(full) : string.Empty;
        }
        catch { return string.Empty; }
    }

    private static List<DiffFileDto> ParseDiffFiles(string nameStatusZ, string numStatZ)
    {
        var statusTokens = SplitZ(nameStatusZ);
        var entries = new List<(string Status, string Path, string? OldPath)>();
        for (var i = 0; i < statusTokens.Count; i++)
        {
            var code = statusTokens[i];
            if (code.Length == 0) continue;
            var letter = code[0].ToString();
            if (letter == "R" || letter == "C")
            {
                if (i + 2 >= statusTokens.Count) break;
                entries.Add((letter, statusTokens[i + 2], statusTokens[i + 1]));
                i += 2;
            }
            else
            {
                if (i + 1 >= statusTokens.Count) break;
                entries.Add((letter, statusTokens[i + 1], null));
                i += 1;
            }
        }

        var stats = new Dictionary<string, (int Add, int Del, bool Binary)>(StringComparer.Ordinal);
        var statTokens = SplitZ(numStatZ);
        for (var i = 0; i < statTokens.Count; i++)
        {
            var parts = statTokens[i].Split('\t');
            if (parts.Length < 3) continue;
            var binary = parts[0] == "-" && parts[1] == "-";
            var add = !binary && int.TryParse(parts[0], out var a) ? a : 0;
            var del = !binary && int.TryParse(parts[1], out var d) ? d : 0;
            string path;
            if (parts[2].Length == 0)
            {
                if (i + 2 >= statTokens.Count) break;
                path = statTokens[i + 2];
                i += 2;
            }
            else
            {
                path = parts[2];
            }
            stats[path] = (add, del, binary);
        }

        var files = new List<DiffFileDto>(entries.Count);
        foreach (var (status, p, oldPath) in entries)
        {
            stats.TryGetValue(p, out var st);
            files.Add(new DiffFileDto
            {
                Path = p,
                OldPath = oldPath,
                Status = status,
                Additions = st.Add,
                Deletions = st.Del,
                Binary = st.Binary,
            });
        }
        return files;
    }

    private static List<string> SplitZ(string s)
    {
        var result = new List<string>();
        foreach (var part in s.Split('\0'))
        {
            var cleaned = part.TrimEnd('\r', '\n');
            if (cleaned.Length > 0) result.Add(cleaned);
        }
        return result;
    }

    public object Commit(string id, string message, bool amend, string[] paths) => Run(id, (s, f) =>
    {
        s.Ok(s.Repo.CommitFiles(message, paths, amend), "Commit", f);
    });

    public object Uncommit(string id) => Run(id, (s, f) =>
    {
        var branch = s.CheckedOut();
        if (branch is null) return;
        s.FastUnCommit(branch, f);
    });

    public object StagePaths(string id, string[] paths) => Run(id, (s, f) =>
    {
        if (paths.Length > 0) s.Ok(s.Repo.Stage(paths), "Stage", f);
    });

    public object UnstagePaths(string id, string[] paths) => Run(id, (s, f) =>
    {
        foreach (var path in paths)
            s.Ok(s.Repo.UnstagePath(path), $"Unstage '{path}'", f);
    });

    public object Discard(string id, string[] paths) => Run(id, (s, f) =>
    {
        var branch = s.CheckedOut();
        if (branch is null) return;
        foreach (var path in paths)
        {
            var isNew = branch.Changes.Any(c => c.Path == path &&
                c.Status is GitChangeType.Untracked or GitChangeType.AddedStaged);
            if (isNew)
            {
                // Only added-but-committed paths have an index entry to reset; a purely
                // untracked path has none, so reset must not gate the deletion.
                var wasStaged = branch.Changes.Any(c => c.Path == path && c.Status is GitChangeType.AddedStaged);
                if (wasStaged && !s.Ok(s.Repo.UnstagePath(path), $"Unstage '{path}'", f)) continue;
                // An untracked "path" may be a directory; File.Delete only handles files.
                var full = Path.Combine(s.Repo.Directory, path);
                try
                {
                    if (Directory.Exists(full)) Directory.Delete(full, recursive: true);
                    else if (File.Exists(full)) File.Delete(full);
                    else f.Add($"Delete '{path}': path not found under '{s.Repo.Directory}'.");
                }
                catch (Exception ex) { f.Add($"Delete '{path}':\n{ex.Message}"); }
            }
            else
            {
                s.Ok(s.Repo.DiscardTrackedPath(path), $"Discard '{path}'", f);
            }
        }
    });

    public object Clean(string id, string[] paths) => Run(id, (s, f) => s.Ok(s.Repo.Clean(paths), "Clean", f));

    public List<string> CleanDryRun(string id) => Get(id)?.Repo.CleanDryRun() ?? new List<string>();

    // Stash
    public object StashSave(string id, string message) => Run(id, (s, f) => s.Ok(s.Repo.StashSave(message), "Stash", f));
    public object StashApply(string id, string stashRef) => Run(id, (s, f) => s.Ok(s.Repo.StashApply(stashRef), $"Apply {stashRef}", f));
    public object StashPop(string id, string stashRef) => Run(id, (s, f) => s.Ok(s.Repo.StashPop(stashRef), $"Pop {stashRef}", f));
    public object StashDrop(string id, string stashRef) => Run(id, (s, f) => s.Ok(s.Repo.StashDrop(stashRef), $"Drop {stashRef}", f));

    // Tags
    public object CreateTag(string id, string name, string message, string commitId) =>
        Run(id, (s, f) =>
        {
            RejectOptionLike(name, commitId);
            s.Ok(s.Repo.CreateTag(name, message, commitId), $"Create tag '{name}'", f);
        });
    public object PushTag(string id, string name) => Run(id, (s, f) => s.Ok(s.Repo.PushTag(name), $"Push tag '{name}'", f));
    public object DeleteTag(string id, string name, bool local, bool remote) => Run(id, (s, f) =>
    {
        if (local) s.Ok(s.Repo.DeleteTag(name), $"Delete tag '{name}'", f);
        if (remote) s.Ok(s.Repo.DeleteRemoteTag(name), $"Delete remote tag '{name}'", f);
    });

    // Commit history
    public object CherryPick(string id, string commitId) => Run(id, (s, f) => s.Ok(s.Repo.CherryPick(commitId), $"Cherry-pick {ShortId(commitId)}", f));
    public object Revert(string id, string commitId) => Run(id, (s, f) => s.Ok(s.Repo.Revert(commitId), $"Revert {ShortId(commitId)}", f));
    public object Reflog(string id) => new { entries = GetReflog(id) };

    public List<GitReflogEntry> GetReflog(string id)
    {
        var s = Get(id);
        return s is null ? new List<GitReflogEntry>() : GitReflogEntry.Parse(s.Repo.GetReflog());
    }

    public object ResetHard(string id, string commitId) => Run(id, (s, f) => s.Ok(s.Repo.ResetHard(commitId), $"Reset to {ShortId(commitId)}", f));

    public object Reset(string id, string commitId, string mode) => Run(id, (s, f) => s.Ok(s.Repo.Reset(commitId, mode), $"Reset ({mode}) to {ShortId(commitId)}", f));

    // Delete
    public object DeleteBranch(string id, string branch, bool force, bool local, bool remote, string? remoteName) => Run(id, (s, f) =>
    {
        RejectOptionLike(branch, remoteName);
        if (local) s.Ok(s.Repo.DeleteBranch(branch, force), $"Delete local '{branch}'", f);
        if (remote && !string.IsNullOrWhiteSpace(remoteName))
            s.Ok(s.Repo.DeleteRemoteBranch(remoteName!), $"Delete remote '{remoteName}'", f);
    });

    public object DeleteRemoteOnlyBranch(string id, string name) =>
        Run(id, (s, f) => s.Ok(s.Repo.DeleteRemoteBranch(name), $"Delete remote branch '{name}'", f));

    /// <summary>Deletes several branches in one guarded pass -- the web UI resolves a folder
    /// right-click to the branch names underneath it and posts them here, so no tree-walking
    /// logic needs duplicating between the backend and the client.</summary>
    public object DeleteBranches(string id, string[] branches, bool force, bool local, bool remote) => Run(id, (s, f) =>
    {
        foreach (var name in branches)
        {
            var remoteName = s.Branches.FirstOrDefault(b => b.Name == name)?.RemoteName;
            if (local) s.Ok(s.Repo.DeleteBranch(name, force), $"Delete local '{name}'", f);
            if (remote && !string.IsNullOrWhiteSpace(remoteName))
                s.Ok(s.Repo.DeleteRemoteBranch(remoteName!), $"Delete remote '{remoteName}'", f);
        }
    });

    public object CheckoutRemoteBranch(string id, string name) =>
        Run(id, (s, f) =>
        {
            RejectOptionLike(name);
            s.Ok(s.Repo.CreateBranch(name, $"origin/{name}"), $"Checkout '{name}'", f);
        });

    // ---------------------------------------------------------------------
    // Merge / pull request link
    // ---------------------------------------------------------------------

    /// <summary>Pushes the branch (the host's create-MR page needs it to exist on the remote),
    /// builds the provider's pre-filled URL, remembers the target for next time, and opens it.</summary>
    public object CreateMergeRequest(string id, string branch, string target)
    {
        var state = Get(id);
        if (state is null) return RepoNotFound();
        if (state.RemoteInfo is null) return new { failures = new[] { "This repository has no remote." } };
        if (string.IsNullOrWhiteSpace(target)) return new { failures = new[] { "Target branch is required." } };
        if (target == branch) return new { failures = new[] { "Source and target branch are the same." } };

        var failures = new List<string>();
        try
        {
            state.RunGuarded(() =>
            {
                if (!state.Ok(state.Repo.Push(branch), $"Push '{branch}'", failures)) return;

                var url = state.RemoteInfo!.BuildCreateMergeRequestUrl(branch, target);
                if (url is null)
                {
                    failures.Add("Could not build a merge request URL for this remote.");
                    return;
                }

                state.Config.LastMergeRequestTargetBranch = target;
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            });
        }
        catch (Exception ex)
        {
            failures.Add(ex.Message);
        }

        Persist();
        state.Refresh();
        return new { failures, state = state.ToDto() };
    }

    public string GetLastCommitMessage(string id, string branch) =>
        Get(id)?.Repo.GetLastCommitMessage(branch) ?? string.Empty;

    // Export
    public object SaveAsZip(string id) => Run(id, (s, f) =>
    {
        var branch = s.CheckedOut();
        if (branch is null) return;

        var zipPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), s.ExportName() + ".zip");
        var staging = Path.Combine(Path.GetTempPath(), "Smoke-Git", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            CopyChanges(s, branch, staging, keepDirectory: true);
            ZipFile.CreateFromDirectory(staging, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
        }
        finally
        {
            try { Directory.Delete(staging, true); } catch { }
        }
    });

    public object SaveAsFiles(string id, bool keepDirectory) => Run(id, (s, f) =>
    {
        var branch = s.CheckedOut();
        if (branch is null) return;

        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), s.ExportName());
        Directory.CreateDirectory(dir);
        CopyChanges(s, branch, dir, keepDirectory);
    });

    private static void CopyChanges(RepoState s, GitBranch branch, string targetDir, bool keepDirectory)
    {
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var relativePath in branch.Changes.Select(a => a.Path).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var source = Path.Combine(s.Repo.Directory, relativePath);
            if (!File.Exists(source)) continue;

            string destination;
            if (keepDirectory)
            {
                destination = Path.Combine(targetDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            }
            else
            {
                destination = Path.Combine(targetDir, UniqueFileName(usedNames, Path.GetFileName(relativePath)));
            }

            File.Copy(source, destination, true);
        }
    }

    private static string UniqueFileName(HashSet<string> usedNames, string fileName)
    {
        if (usedNames.Add(fileName)) return fileName;

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var i = 2; ; i++)
        {
            var candidate = $"{stem} ({i}){extension}";
            if (usedNames.Add(candidate)) return candidate;
        }
    }

    // ---------------------------------------------------------------------
    // Per-repo state
    // ---------------------------------------------------------------------

    private sealed class RepoState
    {
        private const int CommitCount = 50;

        public GitRepoConfig Config { get; }

        /// <summary>Assigned by <see cref="Refresh"/>. Both creation paths (the manager's
        /// constructor and <see cref="AddRepo"/>) run Refresh before any request can observe
        /// the state, so this is always a live GitRepo by the time it is read.</summary>
        public GitRepo Repo { get; private set; } = null!;
        public List<GitBranch> Branches { get; private set; } = new();
        public List<string> RemoteOnlyBranches { get; private set; } = new();
        public List<GitStash> Stashes { get; private set; } = new();
        public List<GitTag> Tags { get; private set; } = new();
        // Read once per Refresh with the other ref reads, so ToDto does not start a git process per build.
        private List<string> _conflictedFiles = new();
        public GitOperationState OperationState { get; private set; } = GitOperationState.None;
        public bool IsDetached { get; private set; }
        public GitRemoteInfo? RemoteInfo { get; private set; }
        /// <summary>Configured remotes (name, fetch URL), read once per Refresh.</summary>
        public List<(string Name, string Url)> Remotes { get; private set; } = new();
        public string Filter { get; set; } = string.Empty;

        // Last DTO built by the periodic refresh, and the snapshot signature it was built under.
        private string? _cachedSignature;
        private object? _cachedDto;
        // Last DTO built by ToDto, kept across InvalidateDto so a busy read can return it.
        private volatile Dictionary<string, object?>? _lastDto;
        // Remote list from `git remote -v`; cleared by any action (RunGuarded) and by InvalidateRemotes.
        private List<(string Name, string Url)>? _remotesCache;

        // Commit pages are cached per ref snapshot. The page polls every 5 s; while no branch or
        // remote ref moves, the same log is served from here instead of spawning git again.
        private string _refsSignature = string.Empty;
        private readonly Dictionary<string, List<object>> _commitPageCache = new();
        public string? SelectedKey { get; set; }

        /// <summary>Branch (or remote ref like "origin/x") whose commits the UI is showing.
        /// Null means "whichever branch is checked out".</summary>
        public string? SelectedBranch { get; set; }

        private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);

        public RepoState(GitRepoConfig config)
        {
            // No GitRepo here: the one built immediately before would be thrown away by the
            // Refresh() every creation path runs, and constructing it shells out to `git status`.
            Config = config;
        }

        /// <summary>Runs one command with a per-repo lock so concurrent UI actions can't interleave.</summary>
        public void RunGuarded(Action work)
        {
            lock (this)
            {
                // Any action may change remotes (add, remove, rename, fetch, ...); the next Refresh re-reads them.
                _remotesCache = null;
                work();
            }
        }

        public void InvalidateRemotes()
        {
            lock (this) _remotesCache = null;
        }

        /// <summary>The last built DTO marked busy: true, or null when none has been built yet.</summary>
        public Dictionary<string, object?>? BusyDto()
        {
            var last = _lastDto;
            return last is null ? null : new Dictionary<string, object?>(last) { ["busy"] = true };
        }

        public GitBranch? CheckedOut() => Branches.FirstOrDefault(b => b.IsCheckedout);

        /// <summary>Cheap change signature: every ref tip, the branch header, working-tree state and the paused operation.
        /// Null when git could not be read, which means the caller must do a full refresh.</summary>
        public string? ReadSnapshot()
        {
            var refs = Repo.GetRefSnapshot();
            var status = Repo.GetStatusSnapshot();
            if (!refs.Succeeded || !status.Succeeded) return null;
            return $"{Repo.GetOperationState()}\n{refs.Output}\n{status.Output}";
        }

        public bool TryGetCachedDto(string signature, out object? dto)
        {
            lock (this)
            {
                dto = _cachedDto;
                return _cachedDto is not null && _cachedSignature == signature;
            }
        }

        public void CacheDto(string signature, object dto)
        {
            lock (this)
            {
                _cachedSignature = signature;
                _cachedDto = dto;
            }
        }

        /// <summary>Drops the cached DTO; called wherever a field the DTO shows changes without a git refresh.</summary>
        public void InvalidateDto()
        {
            lock (this)
            {
                _cachedSignature = null;
                _cachedDto = null;
            }
        }

        public bool Ok(CommandResult result, string what, List<string> failures)
        {
            if (result.Succeeded) return true;
            failures.Add($"{what}:\n{result.Message}");
            return false;
        }

        public void FastUnCommit(GitBranch branch, List<string> failures)
        {
            var log = GitCommitLog.Parse(Repo.GetLog(branch.Name, 2));
            var parent = log.Skip(1).FirstOrDefault();
            if (parent is null)
            {
                failures.Add($"'{branch.Name}' has only one commit, so there is nothing to uncommit.");
                return;
            }
            Ok(Repo.Reset(parent.Id), "Uncommit", failures);
        }

        public void SetExpanded(string path, bool expanded)
        {
            if (expanded) _expanded.Add(path);
            else _expanded.Remove(path);
        }

        public void SetAllExpanded(bool expanded)
        {
            if (!expanded)
            {
                _expanded.Clear();
                return;
            }

            // Expand All must reach every folder the tree can produce -- including the
            // Stashes/Tags/Remote containers and their nested "/" folders, which only exist
            // after a tree build. Collect from a throwaway build rather than guessing keys.
            CollectFolders(BuildTree());

            void CollectFolders(IEnumerable<BranchTreeNodeDto> nodes)
            {
                foreach (var node in nodes)
                {
                    if (node.Kind != "folder") continue;
                    if (!string.IsNullOrEmpty(node.FullPath)) _expanded.Add(node.FullPath!);
                    CollectFolders(node.Children);
                }
            }
        }

        public void Refresh()
        {
            lock (this)
            {
                Repo = new GitRepo(Config.RepositoryDir ?? string.Empty);
                InvalidateDto();
                // One `git remote -v` serves both the origin parse and the DTO's remote list, and is cached until the next action.
                _remotesCache = Repo.IsValid ? _remotesCache ?? Repo.GetRemotes() : null;
                Remotes = _remotesCache ?? new List<(string Name, string Url)>();
                RemoteInfo = Repo.IsValid ? GitRemoteParser.Parse(Remotes.FirstOrDefault(r => r.Name == "origin").Url) : null;

                if (!Repo.IsValid)
                {
                    _commitPageCache.Clear();
                    _refsSignature = string.Empty;
                    Branches = new List<GitBranch>();
                    RemoteOnlyBranches = new List<string>();
                    Stashes = new List<GitStash>();
                    Tags = new List<GitTag>();
                    _conflictedFiles = new List<string>();
                    OperationState = GitOperationState.None;
                    IsDetached = false;
                    return;
                }

                LoadBranches();
                OperationState = Repo.GetOperationState();
                var (tags, hasStashes) = Repo.GetTagsAndStashPresence();
                Tags = GitTag.Parse(tags);
                Stashes = hasStashes ? GitStash.Parse(Repo.GetStashList()) : new List<GitStash>();
                _conflictedFiles = Repo.GetConflictedFiles();
            }
        }

        private void LoadBranches()
        {
            var previousChanges = Branches.GroupBy(b => b.Name).ToDictionary(g => g.Key, g => g.First().Changes);

            var result = Repo.GetBranches(doubleVerbose: true, all: true);
            if (!result.Succeeded) return; // keep what we had rather than blank the tree

            var parsed = GitBranchDoubleVerbose.ParseSimple(result.Output);
            // Every ref's name and tip. When any of them moves, the cached commit pages are stale.
            var signature = string.Join("\n", parsed.Select(a => a.Name + " " + a.CommitHash));
            if (signature != _refsSignature)
            {
                _refsSignature = signature;
                _commitPageCache.Clear();
            }
            // git prints a detached HEAD as "* (HEAD detached at <sha>)", which parses to a branch named
            // "(HEAD". Name that row "HEAD": it is the ref git itself uses, so selecting it, the commit
            // log and the working-tree actions all resolve against the detached commit.
            var detached = parsed.FirstOrDefault(a => a.IsCurrent && a.Name.StartsWith("(HEAD", StringComparison.Ordinal));
            IsDetached = detached is not null;
            if (detached is not null) detached.Name = "HEAD";
            var localEntries = parsed.Where(a => !a.Name.StartsWith("remotes/", StringComparison.Ordinal)).ToList();
            var remoteEntries = parsed.Where(a => a.Name.StartsWith("remotes/", StringComparison.Ordinal)).ToList();

            var pinned = new HashSet<string>(Config.PinnedBranches, StringComparer.OrdinalIgnoreCase);

            Branches = localEntries.ConvertAll(a =>
            {
                List<GitStatusShort> changes = new();
                if (a.IsCurrent)
                {
                    var status = Repo.Status(true);
                    changes = status.Succeeded ? GitStatusShort.Make(status.Output) : previousChanges.GetValueOrDefault(a.Name, new());
                }
                return new GitBranch
                {
                    Name = a.Name,
                    RemoteName = a.UpstreamBranch?.Replace("origin/", ""),
                    IsCheckedout = a.IsCurrent,
                    IsPinned = pinned.Contains(a.Name),
                    AheadCount = a.AheadCount,
                    BehindCount = a.BehindCount,
                    Changes = changes
                };
            });

            const string originPrefix = "remotes/origin/";
            var localNames = Branches.ConvertAll(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            RemoteOnlyBranches = remoteEntries
                .Where(a => a.Name.StartsWith(originPrefix, StringComparison.Ordinal))
                .Select(a => a.Name[originPrefix.Length..])
                .Where(name => name != "HEAD" && !localNames.Contains(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private List<GitBranch> Filtered()
        {
            if (string.IsNullOrWhiteSpace(Filter)) return Branches;
            return Branches.Where(b => b.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private List<string> FilteredRemote()
        {
            if (string.IsNullOrWhiteSpace(Filter)) return RemoteOnlyBranches;
            return RemoteOnlyBranches.Where(n => n.Contains(Filter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // --- Tree building ---

        private List<BranchTreeNodeDto> BuildTree()
        {
            var tree = new List<BranchTreeNodeDto>();

            if (Stashes.Count > 0)
            {
                var node = Container("Stashes", "\u0001Stashes");
                foreach (var stash in Stashes)
                    node.Children.Add(new BranchTreeNodeDto { Kind = "stash", Name = stash.Message, Stash = stash, Key = $"stash:{stash.Ref}" });
                tree.Add(node);
            }

            if (Tags.Count > 0)
            {
                var node = Container("Tags", "\u0001Tags");
                foreach (var tag in Tags)
                    node.Children.Add(new BranchTreeNodeDto { Kind = "tag", Name = tag.Name, Tag = tag, Key = $"tag:{tag.Name}" });
                tree.Add(node);
            }

            if (RemoteOnlyBranches.Count > 0)
            {
                var node = Container("Remote", "Remote");
                foreach (var child in BuildFolderTree(FilteredRemote(), n => n,
                    (n, leafName) => new BranchTreeNodeDto { Kind = "remote", Name = leafName, RemoteBranchName = n, Key = $"remote:{n}" },
                    keyPrefix: "remote/"))
                    node.Children.Add(child);
                tree.Add(node);
            }

            foreach (var node in BuildFolderTree(Filtered(), b => b.Name,
                (b, leafName) => new BranchTreeNodeDto { Kind = "branch", Name = leafName, Branch = b, Key = $"branch:{b.Name}" }))
                tree.Add(node);

            return tree;
        }

        private BranchTreeNodeDto Container(string name, string persistenceKey) => new()
        {
            Kind = "folder",
            Name = name,
            FullPath = persistenceKey,
            IsExpanded = _expanded.Contains(persistenceKey),
        };

        private List<BranchTreeNodeDto> BuildFolderTree<T>(
            IEnumerable<T> items, Func<T, string> getName, Func<T, string, BranchTreeNodeDto> makeLeaf, string keyPrefix = "")
        {
            var root = new List<BranchTreeNodeDto>();
            foreach (var item in items)
            {
                var segments = getName(item).Split('/');
                var siblings = root;
                var pathSoFar = "";
                for (var i = 0; i < segments.Length - 1; i++)
                {
                    pathSoFar = pathSoFar.Length == 0 ? segments[i] : $"{pathSoFar}/{segments[i]}";
                    var key = keyPrefix + pathSoFar;
                    var folder = siblings.FirstOrDefault(f => f.Kind == "folder" && f.FullPath == key);
                    if (folder is null)
                    {
                        folder = new BranchTreeNodeDto
                        {
                            Kind = "folder",
                            Name = segments[i],
                            FullPath = key,
                            IsExpanded = _expanded.Contains(key),
                        };
                        siblings.Add(folder);
                    }
                    siblings = folder.Children;
                }
                siblings.Add(makeLeaf(item, segments[^1]));
            }
            SortTree(root);
            return root;
        }

        private static void SortTree(List<BranchTreeNodeDto> nodes)
        {
            var sorted = nodes
                .OrderBy(n => n.Kind == "folder" ? 0 : 1)
                .ThenBy(n => n.Kind == "branch" && n.Branch?.HasRemote != true ? 1 : 0)
                .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            nodes.Clear();
            nodes.AddRange(sorted);

            foreach (var folder in sorted.Where(n => n.Kind == "folder"))
                SortTree(folder.Children);
        }

        public string ExportName() =>
            Path.GetFileName(Config.RepositoryDir) + " - " + DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");

        /// <summary>Cheap projection for the repo tab strip: no tree, no commits,
        /// no branch changes. <see cref="ToDto"/> builds the full detail.</summary>
        public object TabDto() => new
        {
            id = Config.Id,
            name = string.IsNullOrWhiteSpace(Config.DisplayName) ? Path.GetFileName(Config.RepositoryDir) : Config.DisplayName,
        };

        /// <summary>Full detail. <c>busy</c> is false here; a busy read returns <see cref="BusyDto"/> instead.</summary>
        public Dictionary<string, object?> ToDto()
        {
            lock (this)
            {
                var filtered = Filtered();
                var pinned = filtered.Where(b => b.IsPinned).Select(BranchDto).ToList();

                var dto = new Dictionary<string, object?>
                {
                    ["id"] = Config.Id,
                    ["name"] = string.IsNullOrWhiteSpace(Config.DisplayName) ? Path.GetFileName(Config.RepositoryDir) : Config.DisplayName,
                    ["repositoryDir"] = Config.RepositoryDir,
                    ["developerName"] = Config.DeveloperName,
                    ["isValid"] = Repo.IsValid,
                    ["filter"] = Filter,
                    ["canCreateMergeRequest"] = RemoteInfo is not null && RemoteInfo.Provider != GitHostProvider.Unknown,
                    ["isInOperation"] = OperationState != GitOperationState.None,
                    ["operationLabel"] = OperationLabel(),
                    ["showContinueButton"] = OperationState is GitOperationState.Rebasing or GitOperationState.CherryPicking or GitOperationState.Reverting,
                    ["showSkipButton"] = OperationState == GitOperationState.Rebasing,
                    ["selectedBranch"] = SelectedBranch ?? CheckedOut()?.Name,
                    ["checkedOutBranch"] = CheckedOut()?.Name,
                    ["isDetached"] = IsDetached,
                    // Its details also when the filter leaves it out of the tree.
                    ["current"] = CheckedOut() is { } checkedOut ? BranchDto(checkedOut) : null,
                    ["conflictedFiles"] = _conflictedFiles,
                    // During a rebase "ours" is the branch being rebased onto, "theirs" the commit being replayed.
                    ["oursLabel"] = OperationState == GitOperationState.Rebasing ? "Keep base branch" : "Keep current",
                    ["theirsLabel"] = OperationState == GitOperationState.Rebasing ? "Keep replayed commit" : "Keep incoming",
                    ["remotes"] = Remotes.Select(r => new { name = r.Name, url = r.Url }).ToList(),
                    ["pinned"] = pinned,
                    ["tree"] = BuildTree(),
                    ["commits"] = Commits(),
                    ["lastMergeRequestTargetBranch"] = Config.LastMergeRequestTargetBranch,
                    ["busy"] = false,
                };
                _lastDto = dto;
                return dto;
            }
        }

        /// <summary>Read path that never waits behind a write: when the repo lock is held, returns the last DTO marked busy.</summary>
        public object ToDtoOrBusy()
        {
            if (!Monitor.TryEnter(this))
            {
                var busy = BusyDto();
                if (busy is not null) return busy;
                Monitor.Enter(this); // nothing built yet to show: wait as before
            }
            try
            {
                return ToDto();
            }
            finally
            {
                Monitor.Exit(this);
            }
        }

        private List<object> Commits(int skip = 0, int count = CommitCount, string? query = null, bool allRefs = false)
        {
            var branch = SelectedBranch ?? CheckedOut()?.Name;
            if (branch is null) return new List<object>();
            var searching = !string.IsNullOrWhiteSpace(query);
            RejectOptionLike(branch);
            var cacheKey = $"{_refsSignature}\n{branch}\n{skip}\n{count}";
            if (!searching && _commitPageCache.TryGetValue(cacheKey, out var cached)) return cached;
            var parsed = GitCommitLog.Parse(searching
                ? Repo.SearchLog(query!, allRefs ? null : branch, count, skip)
                : Repo.GetLog(branch, count, skip));
            // IsLocal is positional: everything above the remote-tracking ref's tip is
            // unpushed. GitCommitLog.Parse can only mark that boundary on the page that
            // actually contains the origin/ decoration, so a paged log would flag every
            // appended commit as unpushed. Override with the global index when known.
            var unpushed = searching ? -1 : Repo.GetUnpushedCount(branch);
            if (unpushed >= 0)
                for (var i = 0; i < parsed.Count; i++) parsed[i].IsLocal = skip + i < unpushed;
            var page = parsed.Select(c => (object)new
            {
                id = c.Id,
                shortId = c.ShortId,
                authorName = c.AuthorName,
                authorEmail = c.AuthorEmail,
                date = c.Date,
                message = c.Message,
                isLocal = c.IsLocal,
                parents = c.ParentIds,
            }).ToList();
            if (!searching) CacheCommitPage(cacheKey, page);
            return page;
        }

        private void CacheCommitPage(string key, List<object> page)
        {
            // The cap bounds memory across long scrolls and searches; a ref move clears the cache anyway.
            if (_commitPageCache.Count >= 20) _commitPageCache.Clear();
            _commitPageCache[key] = page;
        }

        /// <summary>One page of the selected branch's commits for infinite scroll.</summary>
        public object GetCommitPage(int skip, int count, string? query = null, bool allRefs = false)
        {
            // Commits() reads and writes the page cache, so it shares the lock that ToDto and Refresh use.
            lock (this)
            {
                if (count <= 0) count = CommitCount;
                // Ask for one extra to know whether another page exists.
                var commits = Commits(skip, count + 1, query, allRefs);
                var hasMore = commits.Count > count;
                if (hasMore) commits = commits.Take(count).ToList();
                return new { commits, hasMore };
            }
        }

        private object BranchDto(GitBranch b) => new
        {
            name = b.Name,
            isCheckedout = b.IsCheckedout,
            isSelected = b.Name == SelectedBranch,
            isPinned = b.IsPinned,
            remoteName = b.RemoteName,
            hasRemote = b.HasRemote,
            aheadCount = b.AheadCount ?? 0,
            behindCount = b.BehindCount ?? 0,
            hasChanges = b.HasChanges,
            changesDescription = b.ChangesDescription,
            changes = b.Changes.Select(c => new { path = c.Path, status = c.Status.ToString(), isStaged = c.IsStaged, isUnstaged = c.IsUnstaged }).ToList(),
        };

        private string OperationLabel() => OperationState switch
        {
            GitOperationState.Rebasing => "Rebase",
            GitOperationState.Merging => "Merge",
            GitOperationState.CherryPicking => "Cherry-pick",
            GitOperationState.Reverting => "Revert",
            GitOperationState.Bisecting => "Bisect",
            _ => "",
        };
    }
}
