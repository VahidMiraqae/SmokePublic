using CommunityToolkit.Mvvm.Input;
using GitMyWay.Views;
using Svm.Common;
using Svm.Common.GitInCSharp;
using Svm.Common.WinCmd;
using System.IO;
using System.IO.Compression;
using System.Windows;

namespace GitMyWay.ViewModels;

public partial class GitRepoVm
{
    private enum DeleteScope { Local, Remote, Both }

    // ---------------------------------------------------------------------
    // Selection helpers
    // ---------------------------------------------------------------------

    /// <summary>
    /// Context-menu items pass the branch list's SelectedItems; keyboard shortcuts pass nothing,
    /// so fall back to the view model's own selection.
    /// </summary>
    private List<GitBranch> Selected(object parameter)
    {
        var branches = parameter.AsList<GitBranch>();
        if (branches.Count == 0 && SelectedBranch is not null)
        {
            branches.Add(SelectedBranch);
        }
        return branches;
    }

    /// <summary>Null unless exactly one branch is selected. Never throws, unlike SingleOrDefault.</summary>
    private GitBranch? SingleSelected(object parameter)
    {
        var branches = Selected(parameter);
        return branches.Count == 1 ? branches[0] : null;
    }

    // ---------------------------------------------------------------------
    // Failure reporting -- git results used to be discarded, so every failure was silent
    // ---------------------------------------------------------------------

    private static bool Ok(CommandResult result, string what, List<string> failures)
    {
        if (result.Succeeded) return true;
        failures.Add($"{what}:\n{result.Message}");
        return false;
    }

    private static void ShowFailures(List<string> failures)
    {
        if (failures.Count == 0) return;
        RunByUI(() => MessageBox.Show(
            string.Join("\n\n", failures), "Git My Way", MessageBoxButton.OK, MessageBoxImage.Warning));
    }

    private static bool Confirm(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) is MessageBoxResult.Yes;

    private static string Describe(IReadOnlyList<GitBranch> branches) =>
        branches.Count == 1 ? $"'{branches[0].Name}'" : $"{branches.Count} branches";

    // ---------------------------------------------------------------------
    // Branch lifecycle
    // ---------------------------------------------------------------------

    private bool CanCheckoutBranch(object obj) => SingleSelected(obj) is not null;

    [RelayCommand(CanExecute = nameof(CanCheckoutBranch))]
    private async Task CheckoutBranch(object arg1, CancellationToken token)
    {
        var branch = SingleSelected(arg1);
        if (branch is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.Checkout(branch.Name), $"Checkout '{branch.Name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanNewBranch(object obj) => _repo?.IsValid == true;

    [RelayCommand(CanExecute = nameof(CanNewBranch))]
    private async Task NewBranch(object arg1, CancellationToken token)
    {
        // Branch from whatever is selected, matching every other item in this menu.
        var startPoint = SingleSelected(arg1);
        var caption = startPoint is null ? "Branch name (from current HEAD)" : $"Branch name (from '{startPoint.Name}')";

        var name = TextPromptWindow.Ask("New branch", caption);
        if (string.IsNullOrWhiteSpace(name)) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.CreateBranch(name, startPoint?.Name), $"Create branch '{name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanRenameBranch(object obj) => _repo?.IsValid == true && SingleSelected(obj) is not null;

    [RelayCommand(CanExecute = nameof(CanRenameBranch))]
    private async Task RenameBranch(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        var newName = TextPromptWindow.Ask("Rename branch", $"New name for '{b.Name}'", b.Name);
        if (string.IsNullOrWhiteSpace(newName) || newName == b.Name) return;

        var oldRemoteName = b.RemoteName;
        var failures = new List<string>();

        if (!await Task.Run(() => Ok(_repo.RenameBranch(b.Name, newName), $"Rename '{b.Name}'", failures), token))
        {
            ShowFailures(failures);
            return;
        }

        if (b.HasRemote && Confirm($"Rename the remote branch '{oldRemoteName}' as well?", "Rename branch"))
        {
            await Task.Run(() =>
            {
                if (Ok(_repo.Push(newName), $"Push '{newName}'", failures))
                {
                    Ok(_repo.DeleteRemoteBranch(oldRemoteName!), $"Delete remote '{oldRemoteName}'", failures);
                }
            }, token);
        }

        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanCreateMergeRequest(object obj) =>
        _remoteInfo is not null && _remoteInfo.Provider != GitHostProvider.Unknown && SingleSelected(obj) is not null;

    [RelayCommand(CanExecute = nameof(CanCreateMergeRequest))]
    private async Task CreateMergeRequest(object arg1, CancellationToken token)
    {
        var branch = SingleSelected(arg1);
        if (branch is null || _remoteInfo is null) return;

        // Prefill with whatever was used last for this repo; failing that, guess from the
        // branches that already exist rather than leave the box empty.
        var defaultTarget = LastMergeRequestTargetBranch
            ?? OriginalBranches.Select(a => a.Name).FirstOrDefault(n => n is "main" or "master" or "develop" or "dev")
            ?? "";

        var target = TextPromptWindow.Ask("Create merge request", $"Target branch for '{branch.Name}'", defaultTarget);
        if (string.IsNullOrWhiteSpace(target)) return;

        if (target == branch.Name)
        {
            MessageBox.Show("Source and target branch are the same.", "Create merge request", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // The host's create-MR page needs the branch to already exist on the remote.
        var failures = new List<string>();
        var pushed = await Task.Run(() => Ok(_repo.Push(branch.Name), $"Push '{branch.Name}'", failures), token);
        if (!pushed)
        {
            ShowFailures(failures);
            return;
        }

        var url = _remoteInfo.BuildCreateMergeRequestUrl(branch.Name, target);
        if (url is null)
        {
            MessageBox.Show("Could not build a merge request URL for this remote.", "Create merge request", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        LastMergeRequestTargetBranch = target;
        mainVm.SaveConfig();

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        RefreshBranches();
    }

    // ---------------------------------------------------------------------
    // Ordering
    // ---------------------------------------------------------------------

    private bool CanPinBranch(object obj)
    {
        var b = SingleSelected(obj);
        PinCommandHeader = b?.IsPinned == true ? "Unp_in" : "P_in";
        return b is not null;
    }

    [RelayCommand(CanExecute = nameof(CanPinBranch))]
    private async Task PinBranch(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;
        if (b.IsPinned)
        {
            PinnedBranches.Remove(b.Name);
        }
        else
        {
            PinnedBranches.Add(b.Name);
        }
        mainVm.SaveConfig();
        RefreshBranches();
    }

    // ---------------------------------------------------------------------
    // Tree display
    // ---------------------------------------------------------------------

    // No CanExecute -- unlike every other command here, this should stay clickable even against
    // a currently-invalid repo dir (e.g. the folder didn't exist yet but does now).
    [RelayCommand]
    private void Refresh() => RefreshRepository();

    [RelayCommand]
    private void ExpandAllBranches() => SetAllFoldersExpanded(BranchTree, true);

    [RelayCommand]
    private void CollapseAllBranches() => SetAllFoldersExpanded(BranchTree, false);

    private static void SetAllFoldersExpanded(IEnumerable<BranchTreeNode> nodes, bool expanded)
    {
        foreach (var node in nodes)
        {
            // StashesRootNode/TagsRootNode are containers too (just not BranchTreeFolder, so they
            // don't inherit its "Delete All Branches" context menu) -- Expand/Collapse All should
            // still reach them and their children like any other folder-shaped node.
            var children = node switch
            {
                BranchTreeFolder folder => folder.Children,
                StashesRootNode stashes => stashes.Children,
                TagsRootNode tags => tags.Children,
                RemoteBranchesRootNode remote => remote.Children,
                _ => null,
            };
            if (children is null) continue;

            node.IsExpanded = expanded;
            SetAllFoldersExpanded(children, expanded);
        }
    }

    // ---------------------------------------------------------------------
    // Sync with origin
    // ---------------------------------------------------------------------

    private bool CanFetch(object obj) => _repo?.IsValid == true;

    [RelayCommand(CanExecute = nameof(CanFetch))]
    private async Task Fetch(object arg1, CancellationToken token)
    {
        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.Fetch(prune: true), "Fetch", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanPullBranch(object obj) => IfBranchIsCheckedout(obj);

    [RelayCommand(CanExecute = nameof(CanPullBranch))]
    private async Task PullBranch(object arg1, CancellationToken token)
    {
        if (_repo is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.Pull(false), "Pull (merge)", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanPullRebase(object obj) => IfBranchIsCheckedout(obj);

    [RelayCommand(CanExecute = nameof(CanPullRebase))]
    private async Task PullRebase(object arg1, CancellationToken token)
    {
        var s = Selected(arg1).FirstOrDefault();
        if (s is null || _repo is null) return;

        var failures = new List<string>();
        await Task.Run(async () =>
        {
            // Uncommitted work would block the rebase, so park it in a commit and undo that after.
            if (s.HasChanges)
            {
                if (!Ok(FastCommit(s), "Commit working changes", failures)) return;
                await Task.Delay(200);
                Ok(_repo.Pull(true), "Pull (rebase)", failures);
                await Task.Delay(200);
                Ok(FastUnCommit(s), "Restore working changes", failures);
            }
            else
            {
                Ok(_repo.Pull(true), "Pull (rebase)", failures);
            }
        }, token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanPushBranch(object obj) => Selected(obj).Count > 0;

    [RelayCommand(CanExecute = nameof(CanPushBranch))]
    private async Task PushBranch(object arg1, CancellationToken token)
    {
        var branches = Selected(arg1);
        var failures = new List<string>();
        await Task.Run(() =>
        {
            foreach (var item in branches)
            {
                Ok(_repo.Push(item.Name), $"Push '{item.Name}'", failures);
            }
        }, token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanSetUpstream(object obj) => SingleSelected(obj) is not null;

    [RelayCommand(CanExecute = nameof(CanSetUpstream))]
    private async Task SetUpstream(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        // Pre-filled with the branch's own name under origin -- right in most cases (the branch
        // was pushed under the same name from elsewhere), just needs confirming or editing when
        // the remote branch exists under a different name.
        var upstream = TextPromptWindow.Ask("Set Upstream", $"Upstream ref for '{b.Name}':", $"origin/{b.Name}");
        if (upstream is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.SetUpstream(b.Name, upstream), $"Set upstream for '{b.Name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // ---------------------------------------------------------------------
    // Integrate another branch into the current one
    // ---------------------------------------------------------------------

    /// <summary>Merge and Rebase Onto both act on a single branch other than the checked-out one.</summary>
    private bool CanIntegrate(object obj)
    {
        var b = SingleSelected(obj);
        return _repo?.IsValid == true && b is not null && !b.IsCheckedout;
    }

    [RelayCommand(CanExecute = nameof(CanIntegrate))]
    private async Task MergeIntoCurrent(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        var current = OriginalBranches.FirstOrDefault(a => a.IsCheckedout)?.Name ?? "the current branch";
        if (!Confirm($"Merge '{b.Name}' into {current}?", "Merge")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.Merge(b.Name), $"Merge '{b.Name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanIntegrate))]
    private async Task SquashMerge(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        var current = OriginalBranches.FirstOrDefault(a => a.IsCheckedout)?.Name ?? "the current branch";
        if (!Confirm($"Squash-merge '{b.Name}' into {current}? This stages the combined changes as " +
            "a single commit, without bringing over its individual commit history.", "Squash Merge")) return;

        var failures = new List<string>();
        var merged = false;
        await Task.Run(() => merged = Ok(_repo.SquashMerge(b.Name), $"Squash merge '{b.Name}'", failures), token);

        if (merged)
        {
            // SquashMerge only stages the combined diff -- it never commits, so the existing
            // Commit dialog finishes the job. A fresh status query is required (not the branch's
            // own Changes, which predates the squash and would be stale here).
            var freshChanges = await Task.Run(() => GitStatusShort.Make(_repo.Status(true).Output), token);
            var commitResult = CommitWindow.Ask(freshChanges, $"Squash merge '{b.Name}'");
            if (commitResult is not null)
            {
                await Task.Run(() =>
                {
                    if (commitResult.SelectedPaths.Count > 0 && !Ok(_repo.Stage(commitResult.SelectedPaths), "Stage", failures)) return;
                    Ok(_repo.Commit(commitResult.Message, commitResult.SelectedPaths, commitResult.Amend), "Commit", failures);
                }, token);
            }
        }
        // A conflicting squash leaves ordinary conflict markers but no GetOperationState-visible
        // paused state (see GitRepo.SquashMerge) -- RefreshBranches picks up the conflicted file
        // through the branch's own Changes (Unmerged), same as any other uncommitted change, and
        // the user resolves then commits manually via the ordinary Commit dialog.

        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanIntegrate))]
    private async Task RebaseOnto(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        var current = OriginalBranches.FirstOrDefault(a => a.IsCheckedout)?.Name ?? "the current branch";
        if (!Confirm($"Fetch and rebase {current} onto the latest '{b.Name}'?", "Rebase")) return;

        var failures = new List<string>();
        await Task.Run(() =>
        {
            if (!Ok(_repo.Fetch(prune: true), "Fetch", failures)) return;

            // b.Name is whatever was in the branch list as of the last refresh, which can be
            // stale in exactly the way this command exists to fix -- so re-check after fetching
            // rather than trusting b.HasRemote/b.RemoteName. Falls back to the local branch only
            // when the remote genuinely doesn't have one (a local-only base branch).
            var target = _repo.RemoteTrackingBranchExists(b.Name) ? $"origin/{b.Name}" : b.Name;
            Ok(_repo.RebaseOnto(target), $"Rebase onto '{target}'", failures);
        }, token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // ---------------------------------------------------------------------
    // In-progress operation -- rebase/merge/cherry-pick/revert/bisect leave the repo paused in a
    // state that plain checkout/branch commands can't get you out of. These are the escape
    // hatches for the banner in GitRepoBody; they act on the whole repo, not a selected branch.
    // ---------------------------------------------------------------------

    private bool CanAbortOperation() => OperationState != GitOperationState.None;

    [RelayCommand(CanExecute = nameof(CanAbortOperation))]
    private async Task AbortOperation(CancellationToken token)
    {
        var state = OperationState;
        if (state == GitOperationState.None) return;

        // Abort discards whatever conflict-resolution work is sitting unstaged/staged right now --
        // the one action here that can actually lose something, so it's the one that confirms.
        if (!Confirm($"Abort the {DescribeOperation(state)} and return to where you started?", "Abort")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(AbortOperationCommandFor(state), $"Abort {DescribeOperation(state)}", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanContinueOperation() =>
        OperationState is GitOperationState.Rebasing or GitOperationState.CherryPicking or GitOperationState.Reverting;

    [RelayCommand(CanExecute = nameof(CanContinueOperation))]
    private async Task ContinueOperation(CancellationToken token)
    {
        var state = OperationState;
        var failures = new List<string>();
        await Task.Run(() => Ok(ContinueOperationCommandFor(state), $"Continue {DescribeOperation(state)}", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanSkipOperation() => OperationState == GitOperationState.Rebasing;

    [RelayCommand(CanExecute = nameof(CanSkipOperation))]
    private async Task SkipOperation(CancellationToken token)
    {
        // Skip discards the current step's changes entirely, unlike Continue -- confirm rather
        // than let a misclick between the two silently drop a commit.
        if (!Confirm("Skip the current commit and continue the rebase?", "Skip")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.RebaseSkip(), "Skip", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private static string DescribeOperation(GitOperationState state) => state switch
    {
        GitOperationState.Rebasing => "rebase",
        GitOperationState.Merging => "merge",
        GitOperationState.CherryPicking => "cherry-pick",
        GitOperationState.Reverting => "revert",
        GitOperationState.Bisecting => "bisect",
        _ => "operation",
    };

    private CommandResult AbortOperationCommandFor(GitOperationState state) => state switch
    {
        GitOperationState.Rebasing => _repo.RebaseAbort(),
        GitOperationState.Merging => _repo.MergeAbort(),
        GitOperationState.CherryPicking => _repo.CherryPickAbort(),
        GitOperationState.Reverting => _repo.RevertAbort(),
        GitOperationState.Bisecting => _repo.BisectReset(),
        _ => CommandResult.Failure("Nothing to abort."),
    };

    private CommandResult ContinueOperationCommandFor(GitOperationState state) => state switch
    {
        GitOperationState.Rebasing => _repo.RebaseContinue(),
        GitOperationState.CherryPicking => _repo.CherryPickContinue(),
        GitOperationState.Reverting => _repo.RevertContinue(),
        _ => CommandResult.Failure("Nothing to continue."),
    };

    // ---------------------------------------------------------------------
    // Working tree
    // ---------------------------------------------------------------------

    private bool CanDiffWorkingTree(object obj) => CanCommitChanges(obj);

    [RelayCommand(CanExecute = nameof(CanDiffWorkingTree))]
    private async Task DiffWorkingTree(object arg1, CancellationToken token)
    {
        if (Selected(arg1).FirstOrDefault() is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.DiffWorkingTree(), "View diff", failures), token);
        ShowFailures(failures);
        // VS Code's diff view is editable on the working-tree side -- refresh in case the user
        // made and saved an edit there, same reasoning as every other command that touches files.
        RefreshBranches();
    }

    private bool CanCommitChanges(object obj) => Selected(obj).FirstOrDefault()?.HasChanges == true;

    [RelayCommand(CanExecute = nameof(CanCommitChanges))]
    private async Task CommitChanges(object arg1, CancellationToken token)
    {
        var s = Selected(arg1).FirstOrDefault();
        if (s is null) return;

        var previousMessage = await Task.Run(() => _repo.GetLastCommitMessage(s.Name), token);
        var result = CommitWindow.Ask(s.Changes, previousMessage);
        if (result is null) return;

        var failures = new List<string>();
        await Task.Run(() =>
        {
            // Stage first -- a brand new file isn't known to git at all until it's been added at
            // least once, so Commit's pathspec alone can't pick it up. Commit still restricts to
            // exactly these paths, so anything staged from outside this dialog is left alone.
            if (result.SelectedPaths.Count > 0 && !Ok(_repo.Stage(result.SelectedPaths), "Stage", failures)) return;
            Ok(_repo.Commit(result.Message, result.SelectedPaths, result.Amend), "Commit", failures);
        }, token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // Gate on checkout only. Working out whether a parent commit exists needs `git log`, and running
    // that from CanExecute froze the UI thread every time the menu opened.
    private bool CanUncommitChanges(object obj) => _repo?.IsValid == true && IfBranchIsCheckedout(obj);

    [RelayCommand(CanExecute = nameof(CanUncommitChanges))]
    private async Task UncommitChanges(object arg1, CancellationToken token)
    {
        var s = Selected(arg1).FirstOrDefault();
        if (s is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(FastUnCommit(s), "Uncommit", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // Same reasoning as CanUncommitChanges -- only meaningful for the checked-out branch, and no
    // extra live query needed to decide whether it's enabled.
    private bool CanRecoverLostCommits(object obj) => _repo?.IsValid == true && IfBranchIsCheckedout(obj);

    [RelayCommand(CanExecute = nameof(CanRecoverLostCommits))]
    private async Task RecoverLostCommits(object arg1, CancellationToken token)
    {
        if (Selected(arg1).FirstOrDefault() is null) return;

        var entries = await Task.Run(() => GitReflogEntry.Parse(_repo.GetReflog()), token);
        ReflogWindow.Open(_repo, entries);
        // Checkout/Reset inside the window act immediately against the real repo (there's no
        // single final "Result" the way Commit/Discard/Clean have) -- refresh unconditionally
        // afterward, since either action (or neither) may have changed HEAD/the branch tip.
        RefreshBranches();
    }

    // Same gate as Commit -- Changes is only ever non-empty for the checked-out branch anyway.
    private bool CanDiscardChanges(object obj) => CanCommitChanges(obj);

    [RelayCommand(CanExecute = nameof(CanDiscardChanges))]
    private async Task DiscardChanges(object arg1, CancellationToken token)
    {
        var s = Selected(arg1).FirstOrDefault();
        if (s is null) return;

        var result = DiscardWindow.Ask(s.Changes);
        if (result is null) return;

        var failures = new List<string>();
        await Task.Run(() =>
        {
            foreach (var path in result.SelectedPaths)
            {
                // A path with no HEAD version yet (untracked, or staged but never committed) has
                // nothing to restore to -- unstage it, then delete it from disk. Everything else
                // (modified/deleted/renamed/copied/type-changed, staged or not) already exists in
                // HEAD, so checking it out restores the index and the working tree together.
                var isNew = s.Changes.Any(c => c.Path == path &&
                    c.Status is GitChangeType.Untracked or GitChangeType.AddedStaged);
                if (isNew)
                {
                    if (!Ok(_repo.UnstagePath(path), $"Unstage '{path}'", failures)) continue;
                    try { File.Delete(Path.Combine(_repo.Directory, path)); }
                    catch (Exception ex) { failures.Add($"Delete '{path}':\n{ex.Message}"); }
                }
                else
                {
                    Ok(_repo.DiscardTrackedPath(path), $"Discard '{path}'", failures);
                }
            }
        }, token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // Same gate as Commit/Discard -- Changes (which HasChanges reads) already includes untracked
    // paths, so if there's nothing to clean this is already disabled without a separate check.
    private bool CanCleanUntracked(object obj) => CanCommitChanges(obj);

    [RelayCommand(CanExecute = nameof(CanCleanUntracked))]
    private async Task CleanUntracked(object arg1, CancellationToken token)
    {
        if (Selected(arg1).FirstOrDefault() is null) return;

        // A fresh dry run rather than reusing the branch's own Changes -- CleanDryRun surfaces
        // exactly what `git clean` itself would remove (e.g. a whole untracked directory as one
        // entry), which is the one thing this dialog needs to be accurate about.
        var paths = await Task.Run(() => _repo.CleanDryRun(), token);
        if (paths.Count == 0)
        {
            ShowFailures(["Nothing to clean -- no untracked files or directories."]);
            return;
        }

        var result = CleanWindow.Ask(paths);
        if (result is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.Clean(result.SelectedPaths), "Clean", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // ---------------------------------------------------------------------
    // Stash
    // ---------------------------------------------------------------------

    // Same gate as Commit/Discard -- Changes is only ever non-empty for the checked-out branch.
    private bool CanStashChanges(object obj) => CanCommitChanges(obj);

    [RelayCommand(CanExecute = nameof(CanStashChanges))]
    private async Task StashChanges(object arg1, CancellationToken token)
    {
        if (Selected(arg1).FirstOrDefault() is null) return;

        // allowEmpty: a stash message is optional -- git's own default reflog subject
        // ("On branch: ...") is a perfectly fine name for a stash nobody bothered to label.
        var message = TextPromptWindow.Ask("Stash Changes", "Message (optional):", allowEmpty: true);
        if (message is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.StashSave(message), "Stash", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanUseStash(object obj) => obj is GitStash && _repo?.IsValid == true;

    [RelayCommand(CanExecute = nameof(CanUseStash))]
    private async Task ApplyStash(object arg1, CancellationToken token)
    {
        if (arg1 is not GitStash stash) return;
        if (!Confirm($"Apply stash '{stash.Message}'?", "Apply Stash")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.StashApply(stash.Ref), $"Apply {stash.Ref}", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanUseStash))]
    private async Task PopStash(object arg1, CancellationToken token)
    {
        if (arg1 is not GitStash stash) return;
        if (!Confirm($"Apply and remove stash '{stash.Message}'?", "Pop Stash")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.StashPop(stash.Ref), $"Pop {stash.Ref}", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanUseStash))]
    private async Task DropStash(object arg1, CancellationToken token)
    {
        if (arg1 is not GitStash stash) return;
        if (!Confirm($"Permanently delete stash '{stash.Message}'? This cannot be undone.", "Drop Stash")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.StashDrop(stash.Ref), $"Drop {stash.Ref}", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // ---------------------------------------------------------------------
    // Tags
    // ---------------------------------------------------------------------

    // No OperationState gate needed, unlike Cherry-pick/Revert -- creating a tag never enters a
    // paused/conflict state of its own.
    private bool CanCreateTag(object obj) => obj is GitCommitLog && _repo?.IsValid == true;

    [RelayCommand(CanExecute = nameof(CanCreateTag))]
    private async Task CreateTag(object arg1, CancellationToken token)
    {
        if (arg1 is not GitCommitLog log) return;

        var name = TextPromptWindow.Ask("Create Tag", $"Tag name for {log.ShortId} ('{log.Message}'):");
        if (name is null) return;

        // allowEmpty: blank makes a lightweight tag, same optional-message convention as Stash.
        var message = TextPromptWindow.Ask("Create Tag", "Message (optional, blank for a lightweight tag):", allowEmpty: true);
        if (message is null) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.CreateTag(name, message, log.Id), $"Create tag '{name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    private bool CanDiffCommit(object obj) => obj is GitCommitLog && _repo?.IsValid == true;

    [RelayCommand(CanExecute = nameof(CanDiffCommit))]
    private async Task DiffCommit(object arg1, CancellationToken token)
    {
        if (arg1 is not GitCommitLog log) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.DiffCommit(log.Id), $"View diff for {log.ShortId}", failures), token);
        ShowFailures(failures);
        // No RefreshBranches here, unlike DiffWorkingTree -- this diffs temp blobs for a past
        // commit, not real working-tree files, so nothing the user does inside VS Code's diff view
        // can actually change anything in the repo.
    }

    private bool CanUseTag(object obj) => obj is GitTag && _repo?.IsValid == true;

    [RelayCommand(CanExecute = nameof(CanUseTag))]
    private async Task PushTag(object arg1, CancellationToken token)
    {
        if (arg1 is not GitTag tag) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.PushTag(tag.Name), $"Push tag '{tag.Name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanUseTag))]
    private async Task DeleteTagLocal(object arg1, CancellationToken token)
    {
        if (arg1 is not GitTag tag) return;
        if (!Confirm($"Delete local tag '{tag.Name}'?", "Delete Tag")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.DeleteTag(tag.Name), $"Delete tag '{tag.Name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanUseTag))]
    private async Task DeleteTagRemote(object arg1, CancellationToken token)
    {
        if (arg1 is not GitTag tag) return;
        if (!Confirm($"Delete tag '{tag.Name}' from origin?", "Delete Remote Tag")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.DeleteRemoteTag(tag.Name), $"Delete remote tag '{tag.Name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanUseTag))]
    private async Task DeleteTagBoth(object arg1, CancellationToken token)
    {
        if (arg1 is not GitTag tag) return;
        if (!Confirm($"Delete tag '{tag.Name}' locally and from origin?", "Delete Tag")) return;

        var failures = new List<string>();
        await Task.Run(() =>
        {
            Ok(_repo.DeleteTag(tag.Name), $"Delete tag '{tag.Name}'", failures);
            Ok(_repo.DeleteRemoteTag(tag.Name), $"Delete remote tag '{tag.Name}'", failures);
        }, token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // Used only to park uncommitted work before PullRebase's rebase, not by the Commit dialog --
    // that flow needs an auto-generated message and no user interaction, so it keeps CommitAll's
    // stage-everything behavior rather than the file-picking Commit dialog above.
    private CommandResult FastCommit(GitBranch s) =>
        _repo.CommitAll(DateTimeOffset.Now.ToString() + " " + s.ChangesDescription);

    private CommandResult FastUnCommit(GitBranch s)
    {
        var log = GitCommitLog.Parse(_repo.GetLog(s.Name, 2));
        var parent = log.Skip(1).FirstOrDefault();
        if (parent is null)
        {
            return CommandResult.Failure($"'{s.Name}' has only one commit, so there is nothing to uncommit.");
        }
        return _repo.Reset(parent.Id);
    }

    // ---------------------------------------------------------------------
    // Commit history
    // ---------------------------------------------------------------------

    // Blocked while another rebase/merge/cherry-pick is already paused -- starting a second one
    // on top would just confuse GetOperationState, which assumes at most one is ever in progress.
    private bool CanCherryPickCommit(object obj) =>
        obj is GitCommitLog && _repo?.IsValid == true && OperationState == GitOperationState.None;

    [RelayCommand(CanExecute = nameof(CanCherryPickCommit))]
    private async Task CherryPickCommit(object arg1, CancellationToken token)
    {
        if (arg1 is not GitCommitLog log) return;

        var current = OriginalBranches.FirstOrDefault(a => a.IsCheckedout)?.Name ?? "the current branch";
        if (!Confirm($"Cherry-pick commit {log.ShortId} ('{log.Message}') onto {current}?", "Cherry-pick")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.CherryPick(log.Id), $"Cherry-pick {log.ShortId}", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    // Same gating reasoning as CherryPick -- starting a second rebase/merge/cherry-pick/revert on
    // top of one already paused would just confuse GetOperationState.
    private bool CanRevertCommit(object obj) =>
        obj is GitCommitLog && _repo?.IsValid == true && OperationState == GitOperationState.None;

    [RelayCommand(CanExecute = nameof(CanRevertCommit))]
    private async Task RevertCommit(object arg1, CancellationToken token)
    {
        if (arg1 is not GitCommitLog log) return;

        var current = OriginalBranches.FirstOrDefault(a => a.IsCheckedout)?.Name ?? "the current branch";
        if (!Confirm($"Revert commit {log.ShortId} ('{log.Message}') on {current}?", "Revert")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.Revert(log.Id), $"Revert {log.ShortId}", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand]
    private async Task CopyCommitHash(object arg1, CancellationToken token)
    {
        if (arg1 is GitCommitLog log) Clipboard.SetText(log.Id);
    }

    [RelayCommand]
    private async Task CopyCommitMessage(object arg1, CancellationToken token)
    {
        if (arg1 is GitCommitLog log) Clipboard.SetText(log.Message);
    }

    // ---------------------------------------------------------------------
    // Export working-tree changes
    // ---------------------------------------------------------------------

    private bool CanSaveAsFiles(object obj) => SingleSelected(obj)?.HasChanges == true;

    [RelayCommand(CanExecute = nameof(CanSaveAsFiles))]
    private async Task SaveAsFiles(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        var dir = CreateExportDirectory();
        await Task.Run(() => CopyChanges(b, dir, keepDirectory: false), token);
    }

    private bool CanSaveAsFilesKeepDirectory(object obj) => CanSaveAsFiles(obj);

    [RelayCommand(CanExecute = nameof(CanSaveAsFilesKeepDirectory))]
    private async Task SaveAsFilesKeepDirectory(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        var dir = CreateExportDirectory();
        await Task.Run(() => CopyChanges(b, dir, keepDirectory: true), token);
    }

    private bool CanSaveAsZip(object obj) => CanSaveAsFiles(obj);

    [RelayCommand(CanExecute = nameof(CanSaveAsZip))]
    private async Task SaveAsZip(object arg1, CancellationToken token)
    {
        var b = SingleSelected(arg1);
        if (b is null) return;

        var zipPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            ExportName() + ".zip");

        await Task.Run(() =>
        {
            // Stage into a temp folder with the repository's own layout, then zip that.
            var staging = Path.Combine(Path.GetTempPath(), "GitMyWay", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                CopyChanges(b, staging, keepDirectory: true);
                ZipFile.CreateFromDirectory(staging, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
            }
            finally
            {
                try { Directory.Delete(staging, true); } catch { }
            }
        }, token);
    }

    private string ExportName() =>
        Path.GetFileName(RepositoryDir) + " - " + DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");

    private string CreateExportDirectory()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), ExportName());
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    /// Copies a branch's changed files into <paramref name="targetDir"/>. Deleted files are skipped
    /// (nothing on disk to copy) and a path listed twice -- git reports staged and unstaged edits to
    /// the same file separately -- is only copied once.
    /// </summary>
    private void CopyChanges(GitBranch branch, string targetDir, bool keepDirectory)
    {
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var relativePath in branch.Changes.Select(a => a.Path).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var source = Path.Combine(RepositoryDir, relativePath);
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

    /// <summary>Flat exports lose directories, so two changed files can share a name. Suffix the later ones.</summary>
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
    // Clipboard
    // ---------------------------------------------------------------------

    private bool CanCopyBranchName(object obj) => Selected(obj).Count > 0;

    [RelayCommand(CanExecute = nameof(CanCopyBranchName))]
    private async Task CopyBranchName(object arg1, CancellationToken token)
    {
        var names = Selected(arg1).Select(a => a.Name).ToList();
        if (names.Count == 0) return;
        Clipboard.SetText(string.Join(Environment.NewLine, names));
    }

    // ---------------------------------------------------------------------
    // Remote-only branches (no local branch of their own yet)
    // ---------------------------------------------------------------------

    private bool CanUseRemoteBranch(object obj) => obj is string name && !string.IsNullOrEmpty(name) && _repo?.IsValid == true;

    [RelayCommand(CanExecute = nameof(CanUseRemoteBranch))]
    private async Task CheckoutRemoteBranch(object arg1, CancellationToken token)
    {
        if (arg1 is not string name) return;

        var failures = new List<string>();
        // CreateBranch(name, startPoint) already runs `git checkout -b {name} {startPoint}` --
        // passing a remote-tracking ref as the start point is exactly what makes git set up
        // tracking on the new local branch automatically (confirmed empirically), same as typing
        // `git checkout -b name origin/name` by hand.
        await Task.Run(() => Ok(_repo.CreateBranch(name, $"origin/{name}"), $"Checkout '{name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanUseRemoteBranch))]
    private async Task DeleteRemoteOnlyBranch(object arg1, CancellationToken token)
    {
        if (arg1 is not string name) return;
        if (!Confirm($"Delete '{name}' from origin? This cannot be undone.", "Delete Remote Branch")) return;

        var failures = new List<string>();
        await Task.Run(() => Ok(_repo.DeleteRemoteBranch(name), $"Delete remote branch '{name}'", failures), token);
        ShowFailures(failures);
        RefreshBranches();
    }

    [RelayCommand(CanExecute = nameof(CanUseRemoteBranch))]
    private async Task CopyRemoteBranchName(object arg1, CancellationToken token)
    {
        if (arg1 is string name) Clipboard.SetText(name);
    }

    // ---------------------------------------------------------------------
    // Delete
    // ---------------------------------------------------------------------

    // Git refuses to delete the branch you are standing on, so disable rather than fail.
    private bool CanDeleteLocal(object obj)
    {
        var branches = Selected(obj);
        return branches.Count > 0 && branches.All(a => !a.IsCheckedout);
    }

    private bool CanDeleteRemote(object obj) => Selected(obj).Any(a => a.HasRemote);

    private bool CanDeleteBoth(object obj) => CanDeleteLocal(obj) && CanDeleteRemote(obj);

    [RelayCommand(CanExecute = nameof(CanDeleteLocal))]
    private Task DeleteBranchLocal(object arg1, CancellationToken token) =>
        DeleteAsync(arg1, DeleteScope.Local, force: false, token);

    [RelayCommand(CanExecute = nameof(CanDeleteRemote))]
    private Task DeleteBranchRemote(object arg1, CancellationToken token) =>
        DeleteAsync(arg1, DeleteScope.Remote, force: false, token);

    [RelayCommand(CanExecute = nameof(CanDeleteBoth))]
    private Task DeleteBranchBoth(object arg1, CancellationToken token) =>
        DeleteAsync(arg1, DeleteScope.Both, force: false, token);

    [RelayCommand(CanExecute = nameof(CanDeleteLocal))]
    private Task DeleteBranchAnywayLocal(object arg1, CancellationToken token) =>
        DeleteAsync(arg1, DeleteScope.Local, force: true, token);

    [RelayCommand(CanExecute = nameof(CanDeleteRemote))]
    private Task DeleteBranchAnywayRemote(object arg1, CancellationToken token) =>
        DeleteAsync(arg1, DeleteScope.Remote, force: true, token);

    [RelayCommand(CanExecute = nameof(CanDeleteBoth))]
    private Task DeleteBranchAnywayBoth(object arg1, CancellationToken token) =>
        DeleteAsync(arg1, DeleteScope.Both, force: true, token);

    private Task DeleteAsync(object parameter, DeleteScope scope, bool force, CancellationToken token)
    {
        var branches = Selected(parameter);
        return DeleteBranchesAsync(branches, Describe(branches), scope, force, token);
    }

    // ---------------------------------------------------------------------
    // Delete all branches in a folder
    // ---------------------------------------------------------------------

    // Same "can't delete the branch you're standing on" rule as the per-branch commands above --
    // if the checked-out branch happens to live in this folder, disable the whole batch rather
    // than silently deleting everything except it.
    private bool CanDeleteFolderLocal(object obj) =>
        obj is BranchTreeFolder folder && BranchesUnderFolder(folder) is { Count: > 0 } branches && branches.All(a => !a.IsCheckedout);

    private bool CanDeleteFolderRemote(object obj) =>
        obj is BranchTreeFolder folder && BranchesUnderFolder(folder).Any(a => a.HasRemote);

    private bool CanDeleteFolderBoth(object obj) => CanDeleteFolderLocal(obj) && CanDeleteFolderRemote(obj);

    [RelayCommand(CanExecute = nameof(CanDeleteFolderLocal))]
    private Task DeleteFolderBranchesLocal(object arg1, CancellationToken token) =>
        DeleteFolderAsync(arg1, DeleteScope.Local, force: false, token);

    [RelayCommand(CanExecute = nameof(CanDeleteFolderRemote))]
    private Task DeleteFolderBranchesRemote(object arg1, CancellationToken token) =>
        DeleteFolderAsync(arg1, DeleteScope.Remote, force: false, token);

    [RelayCommand(CanExecute = nameof(CanDeleteFolderBoth))]
    private Task DeleteFolderBranchesBoth(object arg1, CancellationToken token) =>
        DeleteFolderAsync(arg1, DeleteScope.Both, force: false, token);

    [RelayCommand(CanExecute = nameof(CanDeleteFolderLocal))]
    private Task DeleteFolderBranchesAnywayLocal(object arg1, CancellationToken token) =>
        DeleteFolderAsync(arg1, DeleteScope.Local, force: true, token);

    [RelayCommand(CanExecute = nameof(CanDeleteFolderRemote))]
    private Task DeleteFolderBranchesAnywayRemote(object arg1, CancellationToken token) =>
        DeleteFolderAsync(arg1, DeleteScope.Remote, force: true, token);

    [RelayCommand(CanExecute = nameof(CanDeleteFolderBoth))]
    private Task DeleteFolderBranchesAnywayBoth(object arg1, CancellationToken token) =>
        DeleteFolderAsync(arg1, DeleteScope.Both, force: true, token);

    private Task DeleteFolderAsync(object parameter, DeleteScope scope, bool force, CancellationToken token)
    {
        if (parameter is not BranchTreeFolder folder) return Task.CompletedTask;
        var branches = BranchesUnderFolder(folder);
        return DeleteBranchesAsync(branches, $"all {branches.Count} branches in '{folder.FullPath}'", scope, force, token);
    }

    /// <summary>Every branch nested under a folder, at any depth -- right-clicking "feature" acts
    /// on "feature/login" and "feature/auth/logout" alike, not just direct children.</summary>
    private static List<GitBranch> BranchesUnderFolder(BranchTreeFolder folder)
    {
        var result = new List<GitBranch>();
        Collect(folder.Children);
        return result;

        void Collect(IEnumerable<BranchTreeNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (node is BranchTreeLeaf leaf) result.Add(leaf.Branch);
                else if (node is BranchTreeFolder sub) Collect(sub.Children);
            }
        }
    }

    /// <summary>Shared by both the per-branch and per-folder delete commands: confirms anything
    /// hard to undo (a force delete, or touching the remote at all -- a plain local delete is
    /// refused by git unless the branch is merged, and is reflog-recoverable), then runs it.</summary>
    private async Task DeleteBranchesAsync(List<GitBranch> branches, string description, DeleteScope scope, bool force, CancellationToken token)
    {
        if (branches.Count == 0) return;

        var touchesRemote = scope is DeleteScope.Remote or DeleteScope.Both;
        if (force || touchesRemote)
        {
            var what = scope switch
            {
                DeleteScope.Local => "locally",
                DeleteScope.Remote => "on origin",
                _ => "locally and on origin",
            };
            var forceNote = force ? " even if unmerged" : "";
            if (!Confirm($"Delete {description} {what}{forceNote}?", "Delete branch")) return;
        }

        var failures = new List<string>();
        await Task.Run(() =>
        {
            foreach (var branch in branches)
            {
                if (scope is DeleteScope.Local or DeleteScope.Both)
                {
                    Ok(_repo.DeleteBranch(branch.Name, force), $"Delete local '{branch.Name}'", failures);
                }
                if (scope is DeleteScope.Remote or DeleteScope.Both && branch.HasRemote)
                {
                    Ok(_repo.DeleteRemoteBranch(branch.RemoteName!), $"Delete remote '{branch.RemoteName}'", failures);
                }
            }
        }, token);

        ShowFailures(failures);
        RefreshBranches();
    }

    // ---------------------------------------------------------------------
    // Repository tab
    // ---------------------------------------------------------------------

    [RelayCommand]
    private async Task RenameRepoTab(object arg1, CancellationToken token)
    {
        var newName = TextPromptWindow.Ask("Rename tab", "Tab name", Name);
        if (string.IsNullOrWhiteSpace(newName)) return;

        CustomName = newName;
        Name = newName;
        mainVm.SaveConfig();
    }

    private bool CanOpenRepoDirectory(object obj)
    {
        if (obj is GitRepoVm vm)
        {
            return vm.IsOk;
        }
        return false;
    }

    [RelayCommand(CanExecute = nameof(CanOpenRepoDirectory))]
    private async Task OpenRepoDirectory(object arg1, CancellationToken token)
    {
        if (arg1 is GitRepoVm vm)
        {
            var dir = vm.RepositoryDir;
            Cmd.Run("explorer", $"\"{dir}\"", dir);
        }
    }

    private bool CanMoveTab(object obj)
    {
        var repos = mainVm.RepoCollection.Repos;
        if (obj is string m)
        {
            if (m.Equals("left", StringComparison.OrdinalIgnoreCase) || m.Equals("first", StringComparison.OrdinalIgnoreCase))
            {
                return this != repos.FirstOrDefault();
            }
            else if (m.Equals("right", StringComparison.OrdinalIgnoreCase) || m.Equals("last", StringComparison.OrdinalIgnoreCase))
            {
                return this != repos.SkipLast(1).LastOrDefault();
            }
        }
        return false;
    }

    [RelayCommand(CanExecute = nameof(CanMoveTab))]
    private async Task MoveTab(object arg1, CancellationToken token)
    {
        var repos = mainVm.RepoCollection.Repos;
        var idx = repos.IndexOf(this);
        var moved = false;
        if (arg1 is string m)
        {
            if (m.Equals("left", StringComparison.OrdinalIgnoreCase))
            {
                repos.Move(idx, idx - 1); moved = true;
            }
            else if (m.Equals("right", StringComparison.OrdinalIgnoreCase))
            {
                repos.Move(idx, idx + 1); moved = true;
            }
            else if (m.Equals("first", StringComparison.OrdinalIgnoreCase))
            {
                repos.Move(idx, 0); moved = true;
            }
            else if (m.Equals("last", StringComparison.OrdinalIgnoreCase))
            {
                repos.Move(idx, repos.Count - 2); moved = true;
            }
        }
        if (moved)
        {
            mainVm.SaveConfig();
        }
    }

    private bool CanCloseRepo(object obj)
    {
        return mainVm.RepoCollection.Repos.Count > 1;
    }

    [RelayCommand(CanExecute = nameof(CanCloseRepo))]
    private async Task CloseRepo(object arg1, CancellationToken token)
    {
        if (mainVm.RepoCollection.Repos.Count > 2)
        {
            mainVm.RepoCollection.SelectedRepo = mainVm.RepoCollection.Repos.SkipLast(2).Last();
        }
        else
        {
            mainVm.RepoCollection.SelectedRepo = null;
        }
        mainVm.RepoCollection.Repos.Remove(this);
        mainVm.SaveConfig();
    }

    private bool IfBranchIsCheckedout(object obj) => Selected(obj).FirstOrDefault()?.IsCheckedout == true;
}
