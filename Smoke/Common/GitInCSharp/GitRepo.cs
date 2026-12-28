using Smoke.Common;
using Smoke.Common.WinCmd;
using System.IO;
using System.Text.RegularExpressions;

namespace Smoke.Common.GitInCSharp;

public class GitRepo
{
    public string Directory { get; }
    public bool IsValid { get; }

    public const string GIT = "git";

    public GitRepo(string repoDirectory)
    {
        Directory = repoDirectory;
        IsValid = Directory.DirectoryExist() && IsGitRepo();
    }

    /// <summary>Linked worktrees from `git worktree list --porcelain`; Branch is null for a detached one.</summary>
    public List<(string Path, string? Branch)> GetWorktrees()
    {
        var list = new List<(string Path, string? Branch)>();
        var result = Cmd.Run(GIT, "worktree list --porcelain", Directory);
        if (!result.Succeeded) return list;
        string? path = null;
        string? branch = null;
        foreach (var raw in (result.Output ?? "").Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("worktree ", StringComparison.Ordinal)) path = line["worktree ".Length..];
            else if (line.StartsWith("branch ", StringComparison.Ordinal)) branch = line["branch ".Length..].Replace("refs/heads/", "");
            else if (line.Length == 0 && path is not null) { list.Add((path, branch)); path = null; branch = null; }
        }
        if (path is not null) list.Add((path, branch));
        return list;
    }

    /// <summary>Checks out existing <paramref name="branch"/> in a new worktree folder.</summary>
    public CommandResult AddWorktree(string path, string branch)
    {
        if (!IsValidRefName(branch)) return CommandResult.Failure($"Invalid branch '{branch}'.");
        if (path.Any(c => char.IsControl(c) || c == '"')) return CommandResult.Failure($"Invalid path '{path}'.");
        return Cmd.Run(GIT, $"worktree add -- \"{path}\" {branch}", Directory);
    }

    public CommandResult RemoveWorktree(string path)
    {
        if (path.Any(c => char.IsControl(c) || c == '"')) return CommandResult.Failure($"Invalid path '{path}'.");
        return Cmd.Run(GIT, $"worktree remove -- \"{path}\"", Directory);
    }

    /// <summary>Submodules from `git submodule status`; State is "uninitialized", "modified" (checked out at a
    /// different commit), "conflict" or "ok".</summary>
    public List<(string Path, string CommitId, string State)> GetSubmodules()
    {
        var list = new List<(string Path, string CommitId, string State)>();
        var result = Cmd.Run(GIT, "submodule status", Directory);
        if (!result.Succeeded) return list;
        foreach (var raw in (result.Output ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.TrimEnd('\r');
            var state = line[0] switch { '-' => "uninitialized", '+' => "modified", 'U' => "conflict", _ => "ok" };
            var parts = line[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2) list.Add((parts[1], parts[0], state));
        }
        return list;
    }

    public CommandResult UpdateSubmodules() => Cmd.Run(GIT, "submodule update --init --recursive", Directory, Cmd.LongTimeoutMs);

    /// <summary>Paths with unresolved merge conflicts.</summary>
    public List<string> GetConflictedFiles()
    {
        var result = Cmd.Run(GIT, "diff --name-only --diff-filter=U -z", Directory);
        if (!result.Succeeded) return new List<string>();
        // Cmd.Run can append a newline to the output, so an empty result is "\n", not "".
        return (result.Output ?? "").Split('\0').Select(p => p.TrimEnd('\r', '\n')).Where(p => p.Length > 0).ToList();
    }

    /// <summary>Resolves a conflicted path by taking one side ("ours" or "theirs") and staging it, or, when
    /// <paramref name="side"/> is null, by staging the file as it is (the caller edited the markers out).</summary>
    public CommandResult ResolveConflict(string path, string? side)
    {
        if (side is not (null or "ours" or "theirs")) return CommandResult.Failure($"Invalid side '{side}'.");
        if (side is not null)
        {
            var checkout = Cmd.Run(GIT, $"checkout --{side} -- {LiteralPathspec(path)}", Directory);
            if (!checkout.Succeeded) return checkout;
        }
        return Cmd.Run(GIT, $"add -- {LiteralPathspec(path)}", Directory);
    }

    /// <summary>`git init` in <paramref name="directory"/>, which must already exist.</summary>
    public static CommandResult Init(string directory) => Cmd.Run(GIT, "init", directory);

    /// <summary>Clones <paramref name="url"/> into a new folder <paramref name="name"/> under
    /// <paramref name="parentDirectory"/>. Long-running; a remote that needs credentials relies on the
    /// machine's credential helper.</summary>
    public static CommandResult Clone(string url, string parentDirectory, string name)
    {
        if (url.StartsWith('-') || url.Any(c => char.IsControl(c) || c == '"'))
            return CommandResult.Failure($"Invalid URL '{url}'.");
        if (name.Length == 0 || name.StartsWith('-') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return CommandResult.Failure($"Invalid folder name '{name}'.");
        return Cmd.Run(GIT, $"clone -- \"{url}\" \"{name}\"", parentDirectory, Cmd.LongTimeoutMs);
    }

    /// <summary>
    /// Detects a paused rebase/merge/cherry-pick/revert/bisect purely from files under .git --
    /// no git subprocess, so it's cheap enough to check on every branch-list refresh. A rebase
    /// started with `--onto`/interactive uses "rebase-merge"; the older apply-based path uses
    /// "rebase-apply", which "git am" also uses -- the "applying" marker file is what tells them
    /// apart, since `git am --abort` is a different command from `git rebase --abort`.
    /// </summary>
    public GitOperationState GetOperationState()
    {
        var gitDir = Path.Combine(Directory, ".git");

        if (Path.Combine(gitDir, "rebase-merge").DirectoryExist()) return GitOperationState.Rebasing;
        if (Path.Combine(gitDir, "rebase-apply").DirectoryExist() &&
            !Path.Combine(gitDir, "rebase-apply", "applying").FileExist()) return GitOperationState.Rebasing;
        if (Path.Combine(gitDir, "MERGE_HEAD").FileExist()) return GitOperationState.Merging;
        if (Path.Combine(gitDir, "CHERRY_PICK_HEAD").FileExist()) return GitOperationState.CherryPicking;
        if (Path.Combine(gitDir, "REVERT_HEAD").FileExist()) return GitOperationState.Reverting;
        if (Path.Combine(gitDir, "BISECT_LOG").FileExist()) return GitOperationState.Bisecting;
        return GitOperationState.None;
    }

    /// <summary>Creates and checks out a branch, optionally from a start point other than HEAD.</summary>
    public CommandResult CreateBranch(string branchName, string? startPoint = null)
    {
        var from = string.IsNullOrWhiteSpace(startPoint) ? "" : $" {startPoint}";
        return Cmd.Run(GIT, $"checkout -b {branchName}{from}", Directory);
    }

    public CommandResult RenameBranch(string oldName, string newName)
    {
        return Cmd.Run(GIT, $"branch -m {oldName} {newName}", Directory);
    }

    /// <summary>
    /// Stages everything and commits in one step -- used to "park" uncommitted work before a
    /// rebase (see GitRepoVm.Commands.PullRebase), not by the user-facing Commit dialog, which
    /// commits exactly the files the user checked via <see cref="Commit"/>'s pathspec.
    /// </summary>
    public CommandResult CommitAll(string message)
    {
        var add = Cmd.Run(GIT, "add .", Directory);
        if (!add.Succeeded) return add;
        return Cmd.Run(GIT, $"commit -m {Quoted(message)}", Directory);
    }

    /// <summary>
    /// Stages exactly the given paths -- needed before <see cref="Commit"/> can pick up a brand
    /// new untracked file at all, since git won't accept an untracked path as a commit pathspec
    /// ("pathspec '...' did not match any files known to git") until it's been added at least once.
    /// Harmless-but-redundant for an already-tracked path, since Commit's own pathspec covers it.
    /// </summary>
    public CommandResult Stage(IEnumerable<string> paths)
    {
        var pathList = paths.ToList();
        if (pathList.Count == 0) return CommandResult.Failure("No files to stage.");
        return RunWithPaths("add", pathList);
    }

    /// <summary>
    /// Commits exactly <paramref name="paths"/> (already staged or not, modified/deleted alike),
    /// leaving any other staged changes untouched. A plain `git commit -m` with no pathspec would
    /// instead commit the *entire* index -- including anything staged before the Commit dialog was
    /// even opened -- which would silently pull in a file the user had deliberately unchecked.
    /// With <paramref name="amend"/>, folds the result into the previous commit instead of making a new one.
    /// Null/empty <paramref name="paths"/> commits what is staged, or with <paramref name="amend"/> changes the message only.
    /// </summary>
    public CommandResult Commit(string message, IEnumerable<string>? paths = null, bool amend = false)
    {
        var pathList = paths?.ToList() ?? [];
        // --only keeps an amend without files to the message; without it git would take in whatever is staged.
        var command = $"commit{(amend ? pathList.Count > 0 ? " --amend" : " --amend --only" : "")} -m {Quoted(message)}";
        return pathList.Count > 0 ? RunWithPaths(command, pathList) : Cmd.Run(GIT, command, Directory);
    }

    /// <summary>Commits the picked files, new and deleted ones included. Git refuses a commit of some files while a
    /// merge or a cherry-pick is open; there the files are staged and the whole index is committed.</summary>
    public CommandResult CommitFiles(string message, IReadOnlyCollection<string> paths, bool amend = false)
    {
        if (paths.Count == 0) return Commit(message, null, amend);
        var whole = GetOperationState() is GitOperationState.Merging or GitOperationState.CherryPicking;
        if (whole && Cmd.Run(GIT, "ls-files --unmerged", Directory) is var unmerged && (!unmerged.Succeeded || !string.IsNullOrWhiteSpace(unmerged.Output)))
            return CommandResult.Failure("Resolve the conflicts first.");

        // `git add` fails for a path that is gone from the disk and the index; the commit itself knows it from HEAD.
        var gone = paths.Where(p => !Path.Exists(Path.Combine(Directory, p))).ToList();
        var present = paths.Except(gone).ToList();
        if (present.Count > 0 && Stage(present) is { Succeeded: false } failed) return failed;
        if (!whole) return Commit(message, paths, amend);
        if (gone.Count > 0 && RunWithPaths("rm --cached --quiet --ignore-unmatch", gone) is { Succeeded: false } notRemoved) return notRemoved;
        return Cmd.Run(GIT, $"commit{(amend ? " --amend" : "")} -m {Quoted(message)}", Directory);
    }

    /// <summary>Runs a git command on exactly these paths. They go through a file, so their number is not limited by the
    /// length of a command line, and they are taken literally.</summary>
    private CommandResult RunWithPaths(string command, IEnumerable<string> paths)
    {
        var file = Path.Combine(Path.GetTempPath(), "smoke-paths-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(file, string.Join('\0', paths));
            return Cmd.Run(GIT, $"--literal-pathspecs {command} --pathspec-from-file={Quoted(file)} --pathspec-file-nul", Directory);
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { /* a scanner holds it; the temp folder is cleaned by Windows */ }
        }
    }

    /// <summary>One argument of a command line, whatever it contains: quotes and the backslashes before them are escaped.</summary>
    private static string Quoted(string value) =>
        "\"" + Regex.Replace(value, @"(\\*)(""|\z)", m => m.Groups[1].Value + m.Groups[1].Value + (m.Groups[2].Length > 0 ? "\\\"" : "")) + "\"";

    /// <summary>Full message (subject + body) of the branch's most recent commit, or "" if it
    /// has none yet -- used to pre-fill the Commit dialog's message box when amending.</summary>
    public string GetLastCommitMessage(string branchName)
    {
        var result = Cmd.Run(GIT, $"log {branchName} -1 --format=%B", Directory);
        return result.Succeeded ? result.Output?.Trim() ?? "" : "";
    }

    public CommandResult RebaseOnto(string branchName)
    {
        return Cmd.Run(GIT, $"rebase {branchName}", Directory, Cmd.LongTimeoutMs);
    }


    public record RebaseStep(string Action, string CommitId, string? Message);

    private static readonly string[] RebaseActions = { "pick", "reword", "squash", "fixup", "drop" };

    /// <summary>Rebases the commits after <paramref name="baseId"/> following <paramref name="steps"/> (oldest
    /// first). No editor can open here, so the todo list is supplied through sequence.editor as a file copy,
    /// a reword becomes a pick plus an `exec git commit --amend -F`, and core.editor=true accepts the
    /// combined message of a squash.</summary>
    public CommandResult InteractiveRebase(string baseId, IReadOnlyList<RebaseStep> steps)
    {
        if (!IsValidCommitId(baseId)) return CommandResult.Failure($"Invalid commit id '{baseId}'.");
        if (steps.Count == 0) return CommandResult.Failure("No commits to rebase.");
        var temp = Path.Combine(Path.GetTempPath(), "smoke-rebase-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(temp);
        try
        {
            var todo = new List<string>();
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (!RebaseActions.Contains(step.Action)) return CommandResult.Failure($"Invalid action '{step.Action}'.");
                if (!IsValidCommitId(step.CommitId)) return CommandResult.Failure($"Invalid commit id '{step.CommitId}'.");
                if (step.Action != "reword") { todo.Add($"{step.Action} {step.CommitId}"); continue; }
                if (string.IsNullOrWhiteSpace(step.Message)) return CommandResult.Failure("A reworded commit needs a message.");
                var messageFile = Path.Combine(temp, $"msg{i}.txt");
                File.WriteAllText(messageFile, step.Message);
                todo.Add($"pick {step.CommitId}");
                todo.Add($"exec git commit --amend -F '{messageFile.Replace('\\', '/')}'");
            }
            var todoFile = Path.Combine(temp, "todo.txt");
            File.WriteAllLines(todoFile, todo);
            var editor = $"cp '{todoFile.Replace('\\', '/')}'";
            return Cmd.Run(GIT, $"-c \"sequence.editor={editor}\" -c core.editor=true rebase -i {baseId}", Directory, Cmd.LongTimeoutMs);
        }
        finally
        {
            try { System.IO.Directory.Delete(temp, true); } catch { /* temp cleanup only */ }
        }
    }

    /// <summary>Merges <paramref name="branchName"/> into the currently checked-out branch.</summary>
    public CommandResult Merge(string branchName, bool noFastForward = false)
    {
        var ff = noFastForward ? "--no-ff " : "";
        return Cmd.Run(GIT, $"merge {ff}{branchName}", Directory, Cmd.LongTimeoutMs);

    }

    /// <summary>Stages branchName's combined changes as one diff, without merging its individual
    /// commit history or creating a merge commit -- only ever stages; the caller must commit
    /// separately to finish. Unlike a plain Merge, this never leaves `.git/MERGE_HEAD` behind even
    /// on conflict (confirmed empirically), so GetOperationState can't see a squash in progress --
    /// a conflicting squash just leaves ordinary conflict markers in the working tree for the
    /// caller to resolve and commit normally, with no dedicated abort path of its own.</summary>
    public CommandResult SquashMerge(string branchName)
    {
        return Cmd.Run(GIT, $"merge --squash {branchName}", Directory, Cmd.LongTimeoutMs);

    }

    /// <summary>Applies a single existing commit's changes onto the checked-out branch. A
    /// conflict leaves the repo mid-cherry-pick -- see GetOperationState/CherryPickAbort/
    /// CherryPickContinue below.</summary>
    public CommandResult CherryPick(string commitId)
    {
        return Cmd.Run(GIT, $"cherry-pick {commitId}", Directory);
    }

    /// <summary>Creates a new commit that undoes <paramref name="commitId"/>'s changes on the
    /// checked-out branch. `--no-edit` is required, not optional -- unlike cherry-pick, plain
    /// `git revert` opens an editor for the revert commit's message, and there's no terminal for
    /// it to write to here (same class of gap as RebaseContinue's own doc comment below). A
    /// conflict leaves the repo mid-revert -- see GetOperationState/RevertAbort/RevertContinue.</summary>
    public CommandResult Revert(string commitId)
    {
        return Cmd.Run(GIT, $"revert --no-edit {commitId}", Directory);
    }

    // ---------------------------------------------------------------------
    // Escape hatches for a paused rebase/merge/cherry-pick/revert/bisect (see GetOperationState).
    // ---------------------------------------------------------------------

    public CommandResult RebaseAbort() => Cmd.Run(GIT, "rebase --abort", Directory);

    /// <summary>
    /// Can invoke an editor if the paused step is a reword/squash/edit rather than a plain pick --
    /// there's no terminal for it to write to, so that specific case hangs rather than failing
    /// cleanly. Not handled; plain conflict-and-continue (the common case) does not touch an editor.
    /// </summary>
    public CommandResult RebaseContinue() => Cmd.Run(GIT, "rebase --continue", Directory);

    public CommandResult RebaseSkip() => Cmd.Run(GIT, "rebase --skip", Directory);

    public CommandResult MergeAbort() => Cmd.Run(GIT, "merge --abort", Directory);

    public CommandResult CherryPickAbort() => Cmd.Run(GIT, "cherry-pick --abort", Directory);

    public CommandResult CherryPickContinue() => Cmd.Run(GIT, "cherry-pick --continue", Directory);

    public CommandResult RevertAbort() => Cmd.Run(GIT, "revert --abort", Directory);

    public CommandResult RevertContinue() => Cmd.Run(GIT, "revert --continue", Directory);

    /// <summary>Bisect has no "abort" verb of its own -- resetting is how you leave it.</summary>
    public CommandResult BisectReset() => Cmd.Run(GIT, "bisect reset", Directory);

    /// <summary>Refreshes remote-tracking information. Prune also drops branches deleted on the remote.</summary>
    public CommandResult Fetch(bool prune = true, string remoteName = "origin")
    {
        if (!IsValidRefName(remoteName)) return CommandResult.Failure($"Invalid remote '{remoteName}'.");
        var p = prune ? " --prune" : "";
        return Cmd.Run(GIT, $"fetch {remoteName}{p}", Directory, Cmd.LongTimeoutMs);
    }

    /// <summary>Configured remotes with their fetch URLs, from `git remote -v`.</summary>
    public List<(string Name, string Url)> GetRemotes()
    {
        var result = Cmd.Run(GIT, "remote -v", Directory);
        var remotes = new List<(string Name, string Url)>();
        if (!result.Succeeded) return remotes;
        foreach (var line in (result.Output ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3 && parts[2] == "(fetch)") remotes.Add((parts[0], parts[1]));
        }
        return remotes;
    }

    public CommandResult AddRemote(string name, string url)
    {
        if (!IsValidRefName(name)) return CommandResult.Failure($"Invalid remote name '{name}'.");
        if (!IsValidRefName(url)) return CommandResult.Failure($"Invalid URL '{url}'.");
        return Cmd.Run(GIT, $"remote add {name} \"{url}\"", Directory);
    }

    public CommandResult RemoveRemote(string name)
    {
        if (!IsValidRefName(name)) return CommandResult.Failure($"Invalid remote name '{name}'.");
        return Cmd.Run(GIT, $"remote remove {name}", Directory);
    }

    public CommandResult RenameRemote(string oldName, string newName)
    {
        if (!IsValidRefName(oldName) || !IsValidRefName(newName)) return CommandResult.Failure("Invalid remote name.");
        return Cmd.Run(GIT, $"remote rename {oldName} {newName}", Directory);
    }


    /// <summary>Null if the remote isn't configured (a bare local mirror, for instance) or the command fails.</summary>
    public string? GetRemoteUrl(string remoteName = "origin")
    {
        var result = Cmd.Run(GIT, $"remote get-url {remoteName}", Directory);
        return result.Succeeded ? result.Output?.Trim() : null;
    }

    /// <summary>
    /// True if refs/remotes/{remoteName}/{branchName} exists. Call this after <see cref="Fetch"/>
    /// -- a local branch's own tracking ref is only as fresh as the last fetch, so checking it
    /// beforehand can miss a branch that only just appeared (or disappeared) on the remote.
    /// </summary>
    public bool RemoteTrackingBranchExists(string branchName, string remoteName = "origin")
    {
        var result = Cmd.Run(GIT, $"rev-parse --verify --quiet refs/remotes/{remoteName}/{branchName}", Directory);
        return result.Succeeded;
    }

    /// <summary>
    /// Number of commits on <paramref name="branchName"/> that are not on its remote-tracking ref.
    /// Returns -1 when the count can't be determined (no remote-tracking ref, or git failed).
    /// Positional, so it is correct for any page of `git log --skip` -- unlike reading the
    /// `%D` decoration, which only marks the boundary on the page that contains it.
    /// </summary>
    public int GetUnpushedCount(string branchName, string remoteName = "origin")
    {
        var result = Cmd.Run(GIT, $"rev-list --count refs/remotes/{remoteName}/{branchName}..{branchName}", Directory);
        return result.Succeeded && int.TryParse(result.Output?.Trim(), out var n) ? n : -1;
    }

    public CommandResult Reset(string commitId)
    {
        return Cmd.Run(GIT, $"reset {commitId}", Directory);
    }

    /// <summary>Moves the checked-out branch to commitId. <paramref name="mode"/> is soft (keep index and
    /// working tree), mixed (keep working tree) or hard (discard both).</summary>
    public CommandResult Reset(string commitId, string mode)
    {
        if (mode is not ("soft" or "mixed" or "hard"))
            return CommandResult.Failure($"Invalid reset mode '{mode}'.");
        if (!IsValidCommitId(commitId))
            return CommandResult.Failure($"Invalid commit id '{commitId}'.");
        return Cmd.Run(GIT, $"reset --{mode} {commitId}", Directory);
    }

    /// <summary>Moves the checked-out branch to commitId and updates the working tree to match --
    /// unlike the plain (mixed) Reset above, this also discards uncommitted changes. The actual
    /// "recover" action once the right GetReflog entry has been identified; whatever commits this
    /// moves away from remain visible in the reflog itself afterward, same as before this ran.</summary>
    public CommandResult ResetHard(string commitId)
    {
        return Cmd.Run(GIT, $"reset --hard {commitId}", Directory);
    }

    public CommandResult Pull(bool rebase, string remoteName = "origin")
    {
        if (!IsValidRefName(remoteName)) return CommandResult.Failure($"Invalid remote '{remoteName}'.");
        // Fetch + Merge
        var rebase1 = rebase ? " --rebase" : "";
        return Cmd.Run(GIT, $"pull {remoteName}{rebase1}", Directory, Cmd.LongTimeoutMs);

    }

    public CommandResult Checkout(string branchName)
    {
        return Cmd.Run(GIT, $"checkout {branchName}", Directory);
    }

    /// <summary>Restores a path that already exists in HEAD back to HEAD's content, discarding
    /// both staged and unstaged edits in one step -- `git checkout &lt;tree-ish&gt; -- &lt;path&gt;`
    /// updates the index and the working tree together, unlike a plain working-tree-only checkout.</summary>
    public CommandResult DiscardTrackedPath(string path)
    {
        return Cmd.Run(GIT, $@"checkout HEAD -- ""{path}""", Directory);
    }

    /// <summary>Unstages a path with no HEAD version yet (added but never committed) -- there is
    /// nothing to restore it to, so the caller deletes the file from disk afterward.</summary>
    public CommandResult UnstagePath(string path)
    {
        return Cmd.Run(GIT, $@"reset -- ""{path}""", Directory);
    }

    /// <summary>
    /// Returns the full <see cref="CommandResult"/>, not just its output, so a caller can tell a
    /// timeout/failure apart from a repo that genuinely has no branches -- GitRepoVm.GetBranches()
    /// relies on this to leave the branch tree alone rather than making it look like every branch
    /// just vanished.
    /// </summary>
    public CommandResult GetBranches(bool all = true, bool doubleVerbose = false)
    {
        var a = all ? "-a" : "";
        var vv = doubleVerbose ? "-vv" : "";
        return Cmd.RunWithRetry(GIT, $"--no-pager branch {a} {vv}", Directory, 2, false);
    }

    /// <summary>Folders git itself has already accepted as a repository in this run.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Accepted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A folder is a repo when rev-parse finds a git dir. Git is asked once per folder: after it said yes, the
    /// folder stays a repo for as long as its own .git is there, so a refresh does not start a process to hear the same
    /// answer. A folder below the top of a repo has no .git of its own and is asked about every time. A timeout is
    /// not evidence that the folder is not a repo, so it is treated as "still a repo", as before.</summary>
    private bool IsGitRepo()
    {
        var gitDir = Path.Combine(Directory, ".git");
        // A linked worktree or a submodule has a .git file naming the real folder.
        var present = Path.Combine(gitDir, "HEAD").FileExist() || gitDir.FileExist();
        if (present && Accepted.ContainsKey(Directory)) return true;

        var result = Cmd.Run(GIT, "rev-parse --git-dir", Directory);
        if (present && result.Succeeded) Accepted[Directory] = true;
        return result.Succeeded || result.TimedOut;
    }

    /// <summary>Every local and remote-tracking ref, tag and stash with its tip. Used as the cheap change
    /// signature for the periodic refresh; a failure simply means "unknown, do a full refresh".</summary>
    public CommandResult GetRefSnapshot() =>
        Cmd.Run(GIT, "for-each-ref --format=\"%(refname) %(objectname)\" refs/heads refs/remotes refs/tags refs/stash", Directory);

    /// <summary>Branch header and working-tree state in one process (`status --porcelain=v2 --branch`).</summary>
    public CommandResult GetStatusSnapshot() => Cmd.Run(GIT, "status --porcelain=v2 --branch", Directory);

    public CommandResult DeleteBranch(string name, bool force = false)
    {
        var d = force ? "-D" : "-d";
        return Cmd.Run(GIT, $"branch {d} {name}", Directory);
    }

    public CommandResult DeleteRemoteBranch(string remoteName)
    {
        return Cmd.Run(GIT, $"push origin --delete {remoteName}", Directory, Cmd.LongTimeoutMs);
    }


    /// <summary>
    /// One record per commit, fields separated by 0x1F and records by 0x1E -- control characters
    /// that can't appear in real commit metadata, unlike plain `git log` text (which GitCommitLog
    /// used to parse by splitting on the literal word "commit"; a message that happened to contain
    /// that word, e.g. "initial commit", silently truncated itself at parse time).
    /// </summary>
    public string GetLog(string name, int howMany = 10, int skip = 0)
    {
        var skipArg = skip > 0 ? $" --skip={skip}" : string.Empty;
        var result = Cmd.Run(GIT, $"log {name} -{howMany}{skipArg} {LogFormat}", Directory);
        return result.Output;
    }

    /// <summary>Commits that touched <paramref name="path"/>, following renames, same records as <see cref="GetLog"/>.</summary>
    public string GetFileHistory(string path, int howMany)
    {
        return Cmd.Run(GIT, $"log --follow -{howMany} {LogFormat} -- {LiteralPathspec(path)}", Directory, Cmd.LongTimeoutMs).Output;
    }

    /// <summary>`git blame --porcelain` for the working-tree version of <paramref name="path"/>.</summary>
    public CommandResult GetBlame(string path)
    {
        return Cmd.Run(GIT, $"blame --porcelain -- {LiteralPathspec(path)}", Directory, Cmd.LongTimeoutMs);
    }

    private const string LogFormat = @"--pretty=format:""%H%x1f%an%x1f%ae%x1f%aI%x1f%D%x1f%s%x1f%P%x1e""";

    /// <summary>Same records as <see cref="GetLog"/>, filtered by <paramref name="query"/>: a hex string
    /// of 7+ characters is a commit-id prefix, "author:name" matches the author, anything else the message
    /// (all case-insensitive). <paramref name="branch"/> null searches every ref.</summary>
    public string SearchLog(string query, string? branch, int howMany, int skip)
    {
        query = query.Trim();
        if (query.Length >= 7 && IsValidCommitId(query))
            return Cmd.Run(GIT, $"log -1 {query} {LogFormat}", Directory).Output;

        const string authorPrefix = "author:";
        var isAuthor = query.StartsWith(authorPrefix, StringComparison.OrdinalIgnoreCase);
        var pattern = (isAuthor ? query[authorPrefix.Length..].Trim() : query).Replace("\"", "\\\"");
        if (pattern.Length == 0) return string.Empty;
        var filter = isAuthor ? "--author" : "--grep";
        var scope = branch is null ? "--all" : branch;
        var skipArg = skip > 0 ? $" --skip={skip}" : string.Empty;
        return Cmd.Run(GIT, $"log {scope} -{howMany}{skipArg} -i {filter}=\"{pattern}\" {LogFormat}", Directory).Output;
    }

    /// <summary>One record per HEAD reflog entry, newest first, same 0x1F/0x1E delimiter
    /// convention as GetLog -- `git reflog`'s `--pretty=format` is the same commit-log engine
    /// `log`/`stash list` use (confirmed empirically the %x1f/%x1e text escape works here, unlike
    /// GetTags' different ref-format engine, which does not). Surfaces commits no branch can reach
    /// anymore (after a hard reset, a rebase, an amend) as long as they're still within reflog's
    /// retention window -- GetLog alone can never show these, since it only ever walks history
    /// reachable from a real ref.</summary>
    public string GetReflog(int howMany = 30)
    {
        var result = Cmd.Run(GIT, $@"reflog -{howMany} --pretty=format:""%H%x1f%gd%x1f%aI%x1f%gs%x1e""", Directory);
        return result.Output;
    }

    // ---------------------------------------------------------------------
    // View diffs in VS Code
    // ---------------------------------------------------------------------

    // `-y` (--no-prompt) skips difftool's per-file "Launch 'code'?" confirmation, which this app
    // has no way to answer since it isn't running interactively. Deliberately no `--wait` on the
    // `code` side: each file's diff opens and `code --diff` returns immediately, so difftool races
    // through every changed file in quick succession, leaving every tab open simultaneously for
    // review, rather than gating one file's tab behind closing the previous one.
    private const string VsCodeDiffTool = "code --diff";

    /// <summary>Opens every currently changed file (working tree vs. HEAD) as its own VS Code
    /// diff tab.</summary>
    public CommandResult DiffWorkingTree()
    {
        return Cmd.Run(GIT, $@"difftool -y -x ""{VsCodeDiffTool}""", Directory);
    }

    /// <summary>Opens commitId's changes against its parent, one VS Code tab per changed file.
    /// Fails cleanly (confirmed empirically) for a root commit, which has no parent to diff
    /// against -- git itself reports "unknown revision", surfaced through the ordinary failure
    /// path rather than needing special-case handling here.</summary>
    public CommandResult DiffCommit(string commitId)
    {
        return Cmd.Run(GIT, $@"difftool -y -x ""{VsCodeDiffTool}"" {commitId}~1 {commitId}", Directory);
    }

    /// <summary>
    /// A commit id is about to be interpolated into a git command line, so it must not be able to
    /// masquerade as an option (`--output=C:\x` would otherwise be a write primitive). Only hex
    /// object names are accepted; anything else is rejected before it reaches the shell.
    /// </summary>
    private static bool IsValidCommitId(string commitId) =>
        commitId.Length is >= 4 and <= 40 && commitId.All(Uri.IsHexDigit);

    /// <summary>A user-supplied path as a git pathspec that can never be a glob or an option.</summary>
    private static string LiteralPathspec(string path) =>
        $"\":(literal){path.Replace("\"", "\\\"")}\"";

    /// <summary>Name-status of every file changed by the diff spec, NUL-separated (`-z`) so
    /// paths with spaces/quotes survive. <paramref name="commitId"/> is a commit, or empty for
    /// the working tree. `--first-parent` makes merge commits show their first-parent diff
    /// instead of git's default of no file list at all.</summary>
    public CommandResult GetDiffNameStatus(string? commitId)
    {
        if (!string.IsNullOrWhiteSpace(commitId) && !IsValidCommitId(commitId))
            return CommandResult.Failure($"Invalid commit id '{commitId}'.");
        var args = string.IsNullOrWhiteSpace(commitId)
            ? "diff --name-status -z -M HEAD"
            : $"show --first-parent --name-status -z -M --format= {commitId}";
        return Cmd.Run(GIT, args, Directory, Cmd.LongTimeoutMs);
    }

    /// <summary>Per-file added/deleted line counts for the diff spec, NUL-separated. Binary
    /// files report `-`/`-`; renames emit the old path then the new one.</summary>
    public CommandResult GetDiffNumStat(string? commitId)
    {
        if (!string.IsNullOrWhiteSpace(commitId) && !IsValidCommitId(commitId))
            return CommandResult.Failure($"Invalid commit id '{commitId}'.");
        var args = string.IsNullOrWhiteSpace(commitId)
            ? "diff --numstat -z -M HEAD"
            : $"show --first-parent --numstat -z -M --format= {commitId}";
        return Cmd.Run(GIT, args, Directory, Cmd.LongTimeoutMs);
    }

    /// <summary>A branch, tag or commit name headed for a git command line: no leading '-', no
    /// whitespace, control or shell-significant characters.</summary>
    private static bool IsValidRefName(string refName) =>
        refName.Length > 0 && refName[0] != '-' && !refName.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || "\"\\`&|<>;".Contains(c));

    /// <summary>Changed files between two refs (base to target), same shape as <see cref="GetDiffNameStatus"/>.</summary>
    public CommandResult GetCompareNameStatus(string baseRef, string targetRef) =>
        RunCompare("--name-status -z -M", baseRef, targetRef, null);

    /// <summary>Per-file line counts between two refs, same shape as <see cref="GetDiffNumStat"/>.</summary>
    public CommandResult GetCompareNumStat(string baseRef, string targetRef) =>
        RunCompare("--numstat -z -M", baseRef, targetRef, null);

    /// <summary>One file's patch between two refs, same shape as <see cref="GetDiffPatch"/>.</summary>
    public CommandResult GetComparePatch(string baseRef, string targetRef, string path, string? oldPath = null)
    {
        var paths = string.IsNullOrWhiteSpace(oldPath) || oldPath == path
            ? LiteralPathspec(path)
            : $"{LiteralPathspec(oldPath!)} {LiteralPathspec(path)}";
        return RunCompare("-U3 -M", baseRef, targetRef, paths);
    }

    private CommandResult RunCompare(string options, string baseRef, string targetRef, string? pathspecs)
    {
        if (!IsValidRefName(baseRef)) return CommandResult.Failure($"Invalid ref '{baseRef}'.");
        if (!IsValidRefName(targetRef)) return CommandResult.Failure($"Invalid ref '{targetRef}'.");
        var tail = pathspecs is null ? string.Empty : $" -- {pathspecs}";
        return Cmd.Run(GIT, $"diff {options} {baseRef} {targetRef}{tail}", Directory, Cmd.LongTimeoutMs);
    }

    /// <summary>Untracked files (not ignored), NUL-separated. `git diff HEAD` cannot see these,
    /// so the working-tree file list has to add them separately.</summary>
    public CommandResult GetUntrackedFiles()
    {
        return Cmd.Run(GIT, "ls-files --others --exclude-standard -z", Directory, Cmd.LongTimeoutMs);
    }

    /// <summary>True when <paramref name="path"/> is untracked (`git status` reports `??`).
    /// Uses the long timeout: on a large repo plain `git status` routinely exceeds 5 s, and a
    /// timeout here would silently report "tracked" and yield an empty patch.</summary>
    public bool IsUntracked(string path)
    {
        var result = Cmd.Run(GIT, $"status --porcelain -z -- {LiteralPathspec(path)}", Directory, Cmd.LongTimeoutMs);
        return result.Succeeded && (result.Output ?? string.Empty).StartsWith("??");
    }

    /// <summary>Patch for a file git does not track yet: diff it against the null device so it
    /// renders as one all-added file. `--no-index` exits 1 when there are differences, so
    /// success is judged by having output rather than by the exit code.</summary>
    public CommandResult GetUntrackedPatch(string path)
    {
        // An empty temp file is used instead of /dev/null: Git for Windows rewrites that path into
        // a `a/dev/null` header the diff viewer does not recognise as a normal patch.
        var empty = Path.Combine(Path.GetTempPath(), $"smoke-empty-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(empty, string.Empty);
            // --no-index takes plain file arguments, not pathspecs: `:(literal)` would be read
            // as a literal file name and fail with "Could not access".
            var quotedPath = $"\"{path.Replace("\"", "\\\"")}\"";
            var args = $"diff --no-index -- \"{empty}\" {quotedPath}";
            var result = Cmd.Run(GIT, args, Directory, Cmd.LongTimeoutMs);
            if (string.IsNullOrWhiteSpace(result.Output)) return result;
            // --no-index reports "differences found" as exit 1; the output is what matters here.
            return new CommandResult { ExitCode = 0, Output = result.Output, Error = string.Empty };
        }
        catch (Exception ex)
        {
            return CommandResult.Failure($"Read untracked file: {ex.Message}");
        }
        finally
        {
            try { File.Delete(empty); } catch { }
        }
    }

    /// <summary>Unified patch for one file. A commit uses `git show` so root commits (which have
    /// no parent to diff against) still render, and so the commit's own message isn't mixed in.</summary>
    public CommandResult GetDiffPatch(string? commitId, string path, string? oldPath = null)
    {
        if (!string.IsNullOrWhiteSpace(commitId) && !IsValidCommitId(commitId))
            return CommandResult.Failure($"Invalid commit id '{commitId}'.");

        // A rename must be diffed from its old path, or it reads as an add. `-M` matches the file
        // list, and both sides are passed as literal pathspecs so neither can be a glob.
        var paths = string.IsNullOrWhiteSpace(oldPath) || oldPath == path
            ? LiteralPathspec(path)
            : $"{LiteralPathspec(oldPath!)} {LiteralPathspec(path)}";
        var args = string.IsNullOrWhiteSpace(commitId)
            ? $"diff -U3 -M HEAD -- {paths}"
            : $"show --first-parent --format= -M {commitId} -- {paths}";
        return Cmd.Run(GIT, args, Directory, Cmd.LongTimeoutMs);
    }

    /// <summary>Full text of one file at a revision, or at HEAD when commitId is empty.
    /// Returns empty output when the path does not exist on that side (added/deleted file).</summary>
    public CommandResult GetFileContent(string commitId, string path)
    {
        // The commit id is validated before it becomes part of the argument; the internal
        // "HEAD" default is trusted and must not be run through the hex check.
        if (!string.IsNullOrWhiteSpace(commitId) && !IsValidCommitId(commitId))
            return new CommandResult { ExitCode = 0, Output = string.Empty, Error = string.Empty };
        return GetFileContentByRev(string.IsNullOrWhiteSpace(commitId) ? "HEAD" : commitId, path);
    }

    /// <summary>Same as <see cref="GetFileContent"/>, but for a revision expression the caller has
    /// already built and validated (e.g. `&lt;sha&gt;~1` for a commit's parent).</summary>
    public CommandResult GetFileContentByRev(string rev, string path)
    {
        // The whole `rev:path` token must be quoted, not just the path: `HEAD:"x"` is read
        // by git as a literal quoted path and never matches anything.
        var quoted = $"\"{rev}:{path.Replace("\"", "\\\"")}\"";
        var result = Cmd.Run(GIT, $"show {quoted}", Directory, Cmd.LongTimeoutMs);
        // A path absent from that revision is normal (added/deleted file), not a failure.
        if (!result.Succeeded) return new CommandResult { ExitCode = 0, Output = string.Empty, Error = string.Empty };
        return result;
    }

    /// <summary>Text of several `rev:path` blobs through one `git cat-file --batch` process. Missing
    /// paths and failures give empty text, as <see cref="GetFileContentByRev"/> does. The text is
    /// built the way <see cref="Cmd.Run"/> builds its output (line by line, plus the trailing line it
    /// adds at end of stream), so each entry matches what GetFileContentByRev would return.</summary>
    public string[] GetFileContentsByRev(IReadOnlyList<(string Rev, string Path)> requests, int timeoutMs = Cmd.LongTimeoutMs)
    {
        var contents = new string[requests.Count];
        Array.Fill(contents, string.Empty);

        // A newline inside a rev or path would inject extra batch requests, so such entries stay empty.
        var sent = new List<int>();
        for (var i = 0; i < requests.Count; i++)
        {
            var (rev, path) = requests[i];
            if (rev.IndexOfAny(['\r', '\n']) < 0 && path.IndexOfAny(['\r', '\n']) < 0) sent.Add(i);
        }
        if (sent.Count == 0) return contents;

        using var process = new System.Diagnostics.Process();
        process.StartInfo.FileName = GIT;
        process.StartInfo.Arguments = "cat-file --batch";
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardInput = true;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.StartInfo.StandardInputEncoding = new System.Text.UTF8Encoding(false);
        process.StartInfo.CreateNoWindow = true;
        process.StartInfo.WorkingDirectory = Directory;
        process.ErrorDataReceived += (_, _) => { };

        process.Start();
        process.BeginErrorReadLine();

        var stdout = process.StandardOutput.BaseStream;
        var blobs = new byte[sent.Count][];
        var reader = Task.Run(() =>
        {
            try
            {
                for (var k = 0; k < sent.Count; k++) blobs[k] = ReadBatchBlob(stdout)!;
            }
            catch (Exception) { /* a broken stream leaves the remaining entries empty */ }
        });

        try
        {
            foreach (var i in sent) process.StandardInput.WriteLine($"{requests[i].Rev}:{requests[i].Path}");
            process.StandardInput.Close();
        }
        catch (System.IO.IOException) { /* git exited early; the reader sees end of stream */ }

        if (!reader.Wait(timeoutMs))
        {
            try { process.Kill(); } catch { /* already exited */ }
            return contents;
        }

        for (var k = 0; k < sent.Count; k++)
        {
            if (blobs[k] is null) continue;
            contents[sent[k]] = BatchTextLikeCmdRun(System.Text.Encoding.UTF8.GetString(blobs[k]));
        }
        return contents;
    }

    /// <summary>Reads one `cat-file --batch` answer. Returns the blob bytes, or null for a missing or
    /// ambiguous object (those have no body) and for any non-blob object.</summary>
    private static byte[]? ReadBatchBlob(Stream stdout)
    {
        var header = ReadBatchHeader(stdout);
        if (header is null) return null;
        var parts = header.Split(' ');
        // "<name> missing" and "<name> ambiguous" have two fields and no body.
        if (parts.Length != 3 || !int.TryParse(parts[2], out var size)) return null;

        var body = new byte[size];
        stdout.ReadExactly(body);
        stdout.ReadByte(); // the newline that ends every body
        return parts[1] == "blob" ? body : null;
    }

    private static string? ReadBatchHeader(Stream stdout)
    {
        var bytes = new List<byte>();
        int b;
        while ((b = stdout.ReadByte()) >= 0 && b != '\n') bytes.Add((byte)b);
        if (b < 0 && bytes.Count == 0) return null;
        return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
    }

    /// <summary>Same line handling as Cmd.Run: each line is re-joined with Environment.NewLine, and
    /// the end-of-stream line Cmd.Run appends is added too.</summary>
    private static string BatchTextLikeCmdRun(string text)
    {
        var sb = new System.Text.StringBuilder();
        using (var lines = new StringReader(text))
        {
            for (var line = lines.ReadLine(); line is not null; line = lines.ReadLine()) sb.AppendLine(line);
        }
        sb.AppendLine();
        return sb.ToString();
    }

    public CommandResult Push(string branchName, bool forceWithLease = false, string remoteName = "origin")
    {
        if (!IsValidRefName(remoteName)) return CommandResult.Failure($"Invalid remote '{remoteName}'.");
        var force = forceWithLease ? " --force-with-lease" : "";
        return Cmd.Run(GIT, $"push -u{force} {remoteName} {branchName}", Directory, Cmd.LongTimeoutMs);
    }


    /// <summary>Links branchName to an existing remote-tracking ref (e.g. "origin/other-name")
    /// without pushing anything -- the only other way a branch gets tracking info is Push's own
    /// `-u`, which doesn't help when the remote branch already exists under a different name or
    /// was created by someone else.</summary>
    public CommandResult SetUpstream(string branchName, string upstreamRef)
    {
        return Cmd.Run(GIT, $"branch -u {upstreamRef} {branchName}", Directory);
    }

    /// <summary>Lists untracked files and directories `Clean` would remove, without removing
    /// anything (`-n`, dry run) -- `-d` so an untracked directory shows up as one entry rather
    /// than not at all (git's default omits untracked directories entirely). Deliberately doesn't
    /// pass `-x` (ignored files too): sweeping build output/scratch dirs by accident is a much
    /// larger blast radius than a stray untracked source file, so this only ever surfaces what a
    /// plain `git status` would already have flagged as untracked.</summary>
    public List<string> CleanDryRun()
    {
        var result = Cmd.Run(GIT, "clean -nd", Directory);
        if (!result.Succeeded) return [];

        const string prefix = "Would remove ";
        return result.Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.StartsWith(prefix))
            .Select(line => line[prefix.Length..].Trim())
            .ToList();
    }

    /// <summary>Removes exactly the given untracked paths (files or whole directories) -- a
    /// trailing pathspec restricts `git clean` to only these, the same reasoning as Commit's own
    /// pathspec: a plain `git clean -fd` with no pathspec would sweep every untracked path in the
    /// repo, not just the ones the user selected in the dialog.</summary>
    public CommandResult Clean(IEnumerable<string> paths)
    {
        var pathList = paths.ToList();
        if (pathList.Count == 0) return CommandResult.Failure("No files to clean.");
        var quoted = string.Join(" ", pathList.Select(p => $"\"{p}\""));
        return Cmd.Run(GIT, $"clean -fd -- {quoted}", Directory);
    }

    /// <summary>Full <see cref="CommandResult"/> for the same reason as <see cref="GetBranches"/> --
    /// a failed status check should leave the checked-out branch's known changes alone, not read
    /// as "nothing is changed".</summary>
    public CommandResult Status(bool @short = false)
    {
        var sh = @short ? "-s" : "";
        // A clean working tree legitimately prints nothing, so empty output is success here.
        return Cmd.RunWithRetry(GIT, $"status {sh}", Directory, 2, outputCouldBeEmpty: true);
    }

    // ---------------------------------------------------------------------
    // Stash
    // ---------------------------------------------------------------------

    /// <summary>Stashes everything on the checked-out branch, staged/unstaged/untracked alike
    /// (`-u`) -- a partial, file-picked stash isn't offered, same reasoning as FastCommit: if the
    /// user wants only some files stashed away, Commit or Discard specific files first.</summary>
    public CommandResult StashSave(string message)
    {
        var m = string.IsNullOrWhiteSpace(message) ? "" : $" -m {Quoted(message)}";
        return Cmd.Run(GIT, $"stash push -u{m}", Directory);
    }

    /// <summary>One record per stash, in the same 0x1F/0x1E-delimited shape as <see cref="GetLog"/>
    /// -- a stash's reflog subject is user-authored text just like a commit message, so it needs
    /// the same protection against corrupting the parse.</summary>
    public string GetStashList()
    {
        var result = Cmd.Run(GIT, @"stash list --pretty=format:""%gd%x1f%H%x1f%aI%x1f%gs%x1e""", Directory);
        return result.Output;
    }

    /// <summary>Applies a stash's changes without removing it from the list.</summary>
    public CommandResult StashApply(string stashRef)
    {
        return Cmd.Run(GIT, $@"stash apply ""{stashRef}""", Directory);
    }

    /// <summary>Applies a stash's changes and removes it from the list -- left in the list if the
    /// apply half fails or conflicts, same as a plain `git stash pop` would.</summary>
    public CommandResult StashPop(string stashRef)
    {
        return Cmd.Run(GIT, $@"stash pop ""{stashRef}""", Directory);
    }

    public CommandResult StashDrop(string stashRef)
    {
        return Cmd.Run(GIT, $@"stash drop ""{stashRef}""", Directory);
    }

    // ---------------------------------------------------------------------
    // Tags
    // ---------------------------------------------------------------------

    /// <summary>Creates a tag at commitId (HEAD if null/empty). A blank message makes a
    /// lightweight tag; a non-blank one makes a proper annotated tag -- same optional-message
    /// convention as StashSave, since most users only bother typing one when they actually want
    /// it recorded.</summary>
    public CommandResult CreateTag(string name, string message, string? commitId = null)
    {
        var target = string.IsNullOrWhiteSpace(commitId) ? "" : $" {commitId}";
        return string.IsNullOrWhiteSpace(message)
            ? Cmd.Run(GIT, $"tag {name}{target}", Directory)
            : Cmd.Run(GIT, $"tag -a {name} -m {Quoted(message)}{target}", Directory);
    }

    /// <summary>
    /// One record per tag, newest first, same 0x1F/0x1E delimiter convention as GetLog and
    /// GetStashList -- but unlike --pretty=format (the commit-log engine those two use), the
    /// ref-format engine behind `for-each-ref --format` does not interpret the textual "%x1f" escape:
    /// confirmed empirically against this git version, it comes back as the four literal
    /// characters, unprocessed. So the actual control-character bytes are embedded directly in the
    /// format string here instead of relying on git to convert a text escape.
    ///
    /// %(objectname) is the tag *object's own* hash for an annotated tag, not the commit it points
    /// to -- %(*objectname) is the peeled/dereferenced commit hash, empty for a lightweight tag
    /// (which has no separate tag object to peel), so GitTag.Parse prefers it when present and
    /// falls back to %(objectname) otherwise, giving a consistent "commit this tag points to"
    /// regardless of which kind it is.
    /// The same read also covers refs/stash, so the second value says whether there is any stash: only then does the
    /// caller need a `git stash list`. When the read fails it is true, because nothing is known.
    /// </summary>
    public (string Tags, bool HasStashes) GetTagsAndStashPresence()
    {
        const string stashRef = "refs/stash";
        var fs = (char)0x1F;
        var rs = (char)0x1E;
        var result = Cmd.Run(GIT,
            $@"for-each-ref --sort=-creatordate --format=""%(refname:short){fs}%(objectname){fs}%(*objectname){fs}%(creatordate:iso-strict){fs}%(contents:subject){fs}%(refname){rs}"" refs/tags {stashRef}",
            Directory);
        if (!result.Succeeded) return (string.Empty, true);

        var records = (result.Output ?? string.Empty).Split(rs);
        var tags = records.Where(r => !r.EndsWith(fs + stashRef, StringComparison.Ordinal)).ToList();
        return (string.Join(rs, tags), tags.Count < records.Length);
    }

    public CommandResult DeleteTag(string name) => Cmd.Run(GIT, $"tag -d {name}", Directory);

    /// <summary>The explicit refs/tags/ prefix disambiguates from a branch of the same name --
    /// a plain `push origin --delete {name}` can otherwise match either.</summary>
    public CommandResult DeleteRemoteTag(string name) => Cmd.Run(GIT, $"push origin --delete refs/tags/{name}", Directory, Cmd.LongTimeoutMs);


    public CommandResult PushTag(string name, string remoteName = "origin") =>
        IsValidRefName(remoteName)
            ? Cmd.Run(GIT, $"push {remoteName} {name}", Directory, Cmd.LongTimeoutMs)
            : CommandResult.Failure($"Invalid remote '{remoteName}'.");

}
