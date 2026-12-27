using System.Collections.Generic;
using Smoke.Git.Core;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public class GitIdRequest { public string Id { get; set; } = string.Empty; }
public class GitCloneRequest { public string Url { get; set; } = string.Empty; public string ParentDirectory { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; }
public class GitRepoRequest { public string Directory { get; set; } = string.Empty; }
public class GitSetDirectoryRequest { public string Id { get; set; } = string.Empty; public string Directory { get; set; } = string.Empty; }

public class GitRenameRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; }
public class GitMoveRepoRequest { public string Id { get; set; } = string.Empty; public int Index { get; set; } }
public class GitFilterRequest { public string Id { get; set; } = string.Empty; public string Filter { get; set; } = string.Empty; }
public class GitExpandedRequest { public string Id { get; set; } = string.Empty; public string Path { get; set; } = string.Empty; public bool Expanded { get; set; } }
public class GitBranchRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; }
public class GitCreateBranchRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; public string? StartPoint { get; set; } }
public class GitRenameBranchRequest { public string Id { get; set; } = string.Empty; public string OldName { get; set; } = string.Empty; public string NewName { get; set; } = string.Empty; public bool RenameRemote { get; set; } }
public class GitPinRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public bool Pinned { get; set; } }
public class GitUpstreamRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public string UpstreamRef { get; set; } = string.Empty; }
public class GitSquashRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public string Message { get; set; } = string.Empty; public bool Amend { get; set; } public string[] Paths { get; set; } = System.Array.Empty<string>(); }
public class GitCommitRequest { public string Id { get; set; } = string.Empty; public string Message { get; set; } = string.Empty; public bool Amend { get; set; } public string[] Paths { get; set; } = System.Array.Empty<string>(); }
public class GitPathsRequest { public string Id { get; set; } = string.Empty; public string[] Paths { get; set; } = System.Array.Empty<string>(); }
public class GitStashSaveRequest { public string Id { get; set; } = string.Empty; public string Message { get; set; } = string.Empty; }
public class GitStashRefRequest { public string Id { get; set; } = string.Empty; public string Ref { get; set; } = string.Empty; }
public class GitCreateTagRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; public string Message { get; set; } = string.Empty; public string CommitId { get; set; } = string.Empty; }
public class GitDeleteTagRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; public bool Local { get; set; } public bool Remote { get; set; } }
public class GitCommitIdRequest { public string Id { get; set; } = string.Empty; public string CommitId { get; set; } = string.Empty; }
public class GitFilePathRequest { public string Id { get; set; } = string.Empty; public string Path { get; set; } = string.Empty; }
public class GitPushRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public bool ForceWithLease { get; set; } public string Remote { get; set; } = "origin"; }
public class GitResolveRequest { public string Id { get; set; } = string.Empty; public string Path { get; set; } = string.Empty; public string? Side { get; set; } }
public class GitInteractiveRebaseRequest { public string Id { get; set; } = string.Empty; public string BaseId { get; set; } = string.Empty; public Smoke.Common.GitInCSharp.GitRepo.RebaseStep[] Steps { get; set; } = System.Array.Empty<Smoke.Common.GitInCSharp.GitRepo.RebaseStep>(); }
public class GitWorktreeRequest { public string Id { get; set; } = string.Empty; public string Path { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; }
public class GitSyncRequest { public string Id { get; set; } = string.Empty; public string Remote { get; set; } = "origin"; }
public class GitRemoteEditRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; public string? NewName { get; set; } public string? Url { get; set; } }
public class GitResetRequest { public string Id { get; set; } = string.Empty; public string CommitId { get; set; } = string.Empty; public string Mode { get; set; } = string.Empty; }
public class GitDeleteBranchRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public bool Force { get; set; } public bool Local { get; set; } public bool Remote { get; set; } public string? RemoteName { get; set; } }
public class GitRemoteNameRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; }
public class GitExportRequest { public string Id { get; set; } = string.Empty; public bool KeepDirectory { get; set; } }
public class GitAllExpandedRequest { public string Id { get; set; } = string.Empty; public bool Expanded { get; set; } }
public class GitMergeRequestRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public string Target { get; set; } = string.Empty; }

public class GitDeleteBranchesRequest { public string Id { get; set; } = string.Empty; public string[] Branches { get; set; } = System.Array.Empty<string>(); public bool Force { get; set; } public bool Local { get; set; } public bool Remote { get; set; } }
public class GitCommitPageRequest { public string Id { get; set; } = string.Empty; public int Skip { get; set; } public int Count { get; set; } public string? Query { get; set; } public bool AllRefs { get; set; } }
public class GitDiffFilesRequest { public string Id { get; set; } = string.Empty; public string Mode { get; set; } = "working"; public string? Commit { get; set; } public string? BaseRef { get; set; } }
public class GitDiffPatchRequest { public string Id { get; set; } = string.Empty; public string Mode { get; set; } = "working"; public string? Commit { get; set; } public string Path { get; set; } = string.Empty; public string? OldPath { get; set; } public string? BaseRef { get; set; } }

[ApiController]
public class GitController : ControllerBase
{
    private readonly GitManager _git;

    public GitController(GitManager git) => _git = git;

    [HttpGet("/api/git/state")]
    public IActionResult GetState() => Ok(_git.GetState());

    [HttpGet("/api/git/repo/{id}")]
    public IActionResult GetRepo(string id)
    {
        var s = _git.GetRepoState(id);
        return s is null ? NotFound() : Ok(s);
    }

    [HttpPost("/api/git/commits")]
    public IActionResult GetCommitPage([FromBody] GitCommitPageRequest r)
    {
        var s = _git.GetCommitPage(r.Id, r.Skip, r.Count, r.Query, r.AllRefs);
        return s is null ? NotFound() : Ok(s);
    }

    [HttpPost("/api/git/repo/init")]
    public IActionResult InitRepo([FromBody] GitRepoRequest r) => Ok(_git.InitRepo(r.Directory));

    [HttpPost("/api/git/repo/clone")]
    public IActionResult CloneRepo([FromBody] GitCloneRequest r) => Ok(_git.CloneRepo(r.Url, r.ParentDirectory, r.Name));

    [HttpPost("/api/git/repo")]
    public IActionResult AddRepo([FromBody] GitRepoRequest r)
    {
        var id = _git.AddRepo(r.Directory);
        return Ok(new { id, state = _git.GetState() });
    }

    [HttpPost("/api/git/repo/close")]
    public IActionResult CloseRepo([FromBody] GitIdRequest r)
    {
        _git.CloseRepo(r.Id);
        return Ok(_git.GetState());
    }

    [HttpPut("/api/git/repo/directory")]
    public IActionResult SetDirectory([FromBody] GitSetDirectoryRequest r)
    {
        _git.SetRepoDirectory(r.Id, r.Directory);
        return Ok(_git.GetState());
    }


    [HttpPost("/api/git/repo/move")]
    public IActionResult MoveRepo([FromBody] GitMoveRepoRequest r)
    {
        _git.MoveRepo(r.Id, r.Index);
        return Ok(_git.GetState());
    }

    [HttpPut("/api/git/repo/name")]
    public IActionResult Rename([FromBody] GitRenameRequest r)
    {
        _git.RenameRepoTab(r.Id, r.Name);
        return Ok(_git.GetState());
    }

    [HttpPost("/api/git/refresh")]
    public IActionResult Refresh([FromBody] GitIdRequest r) => Ok(_git.Refresh(r.Id));

    [HttpPut("/api/git/filter")]
    public IActionResult SetFilter([FromBody] GitFilterRequest r) => Ok(_git.SetFilter(r.Id, r.Filter));

    [HttpPut("/api/git/expanded")]
    public IActionResult SetExpanded([FromBody] GitExpandedRequest r) => Ok(_git.SetExpanded(r.Id, r.Path, r.Expanded));

    [HttpPut("/api/git/branch/select")]
    public IActionResult SelectBranch([FromBody] GitBranchRequest r) => Ok(_git.SetSelectedBranch(r.Id, r.Branch));

    [HttpPut("/api/git/expanded-all")]
    public IActionResult SetAllExpanded([FromBody] GitAllExpandedRequest r) => Ok(_git.SetAllExpanded(r.Id, r.Expanded));

    [HttpPost("/api/git/open-directory")]
    public IActionResult OpenDirectory([FromBody] GitIdRequest r) => Ok(_git.OpenRepoDirectory(r.Id));

    [HttpPost("/api/git/merge-request")]
    public IActionResult CreateMergeRequest([FromBody] GitMergeRequestRequest r) => Ok(_git.CreateMergeRequest(r.Id, r.Branch, r.Target));

    [HttpPost("/api/git/last-commit-message")]
    public IActionResult LastCommitMessage([FromBody] GitBranchRequest r) => Ok(new { message = _git.GetLastCommitMessage(r.Id, r.Branch) });

    [HttpPost("/api/git/checkout")]
    public IActionResult Checkout([FromBody] GitBranchRequest r) => Ok(_git.Checkout(r.Id, r.Branch));

    [HttpPost("/api/git/branch/create")]
    public IActionResult CreateBranch([FromBody] GitCreateBranchRequest r) => Ok(_git.CreateBranch(r.Id, r.Name, r.StartPoint));

    [HttpPost("/api/git/branch/rename")]
    public IActionResult RenameBranch([FromBody] GitRenameBranchRequest r) => Ok(_git.RenameBranch(r.Id, r.OldName, r.NewName, r.RenameRemote));

    [HttpPost("/api/git/branch/pin")]
    public IActionResult PinBranch([FromBody] GitPinRequest r) => Ok(_git.PinBranch(r.Id, r.Branch, r.Pinned));

    [HttpPost("/api/git/conflict/resolve")]
    public IActionResult ResolveConflict([FromBody] GitResolveRequest r) => Ok(_git.ResolveConflict(r.Id, r.Path, r.Side));

    [HttpPost("/api/git/worktrees")]
    public IActionResult Worktrees([FromBody] GitIdRequest r) => Ok(_git.GetWorktrees(r.Id));

    [HttpPost("/api/git/worktree/add")]
    public IActionResult AddWorktree([FromBody] GitWorktreeRequest r) => Ok(_git.AddWorktree(r.Id, r.Path, r.Branch));

    [HttpPost("/api/git/worktree/open")]
    public IActionResult OpenWorktree([FromBody] GitWorktreeRequest r) => Ok(_git.OpenWorktree(r.Id, r.Path));

    [HttpPost("/api/git/worktree/remove")]
    public IActionResult RemoveWorktree([FromBody] GitWorktreeRequest r) => Ok(_git.RemoveWorktree(r.Id, r.Path));

    [HttpPost("/api/git/submodules")]
    public IActionResult Submodules([FromBody] GitIdRequest r) => Ok(_git.GetSubmodules(r.Id));

    [HttpPost("/api/git/submodules/update")]
    public IActionResult UpdateSubmodules([FromBody] GitIdRequest r) => Ok(_git.UpdateSubmodules(r.Id));

    [HttpPost("/api/git/remote/add")]
    public IActionResult AddRemote([FromBody] GitRemoteEditRequest r) => Ok(_git.AddRemote(r.Id, r.Name, r.Url ?? string.Empty));

    [HttpPost("/api/git/remote/remove")]
    public IActionResult RemoveRemote([FromBody] GitRemoteEditRequest r) => Ok(_git.RemoveRemote(r.Id, r.Name));

    [HttpPost("/api/git/remote/rename")]
    public IActionResult RenameRemote([FromBody] GitRemoteEditRequest r) => Ok(_git.RenameRemote(r.Id, r.Name, r.NewName ?? string.Empty));

    [HttpPost("/api/git/fetch")]
    public IActionResult Fetch([FromBody] GitSyncRequest r) => Ok(_git.Fetch(r.Id, r.Remote));

    [HttpPost("/api/git/pull")]
    public IActionResult Pull([FromBody] GitSyncRequest r) => Ok(_git.Pull(r.Id, r.Remote));

    [HttpPost("/api/git/pull-rebase")]
    public IActionResult PullRebase([FromBody] GitSyncRequest r) => Ok(_git.PullRebase(r.Id, r.Remote));

    [HttpPost("/api/git/push")]
    public IActionResult Push([FromBody] GitPushRequest r) => Ok(_git.Push(r.Id, r.Branch, r.ForceWithLease, r.Remote));

    [HttpPost("/api/git/upstream")]
    public IActionResult SetUpstream([FromBody] GitUpstreamRequest r) => Ok(_git.SetUpstream(r.Id, r.Branch, r.UpstreamRef));

    [HttpPost("/api/git/merge")]
    public IActionResult Merge([FromBody] GitBranchRequest r) => Ok(_git.MergeIntoCurrent(r.Id, r.Branch));

    [HttpPost("/api/git/squash-merge")]
    public IActionResult SquashMerge([FromBody] GitSquashRequest r) => Ok(_git.SquashMerge(r.Id, r.Branch, r.Message, r.Amend, r.Paths));

    [HttpPost("/api/git/rebase/interactive")]
    public IActionResult InteractiveRebase([FromBody] GitInteractiveRebaseRequest r) => Ok(_git.InteractiveRebase(r.Id, r.BaseId, r.Steps));

    [HttpPost("/api/git/rebase")]
    public IActionResult Rebase([FromBody] GitBranchRequest r) => Ok(_git.RebaseOnto(r.Id, r.Branch));

    [HttpPost("/api/git/operation/abort")]
    public IActionResult Abort([FromBody] GitIdRequest r) => Ok(_git.AbortOperation(r.Id));

    [HttpPost("/api/git/operation/continue")]
    public IActionResult Continue([FromBody] GitIdRequest r) => Ok(_git.ContinueOperation(r.Id));

    [HttpPost("/api/git/operation/skip")]
    public IActionResult Skip([FromBody] GitIdRequest r) => Ok(_git.SkipOperation(r.Id));

    [HttpPost("/api/git/commit")]
    public IActionResult Commit([FromBody] GitCommitRequest r) => Ok(_git.Commit(r.Id, r.Message, r.Amend, r.Paths));

    [HttpPost("/api/git/uncommit")]
    public IActionResult Uncommit([FromBody] GitIdRequest r) => Ok(_git.Uncommit(r.Id));

    [HttpPost("/api/git/stage")]
    public IActionResult Stage([FromBody] GitPathsRequest r) => Ok(_git.StagePaths(r.Id, r.Paths));

    [HttpPost("/api/git/unstage")]
    public IActionResult Unstage([FromBody] GitPathsRequest r) => Ok(_git.UnstagePaths(r.Id, r.Paths));

    [HttpPost("/api/git/discard")]
    public IActionResult Discard([FromBody] GitPathsRequest r) => Ok(_git.Discard(r.Id, r.Paths));

    [HttpPost("/api/git/clean-dry-run")]
    public IActionResult CleanDryRun([FromBody] GitIdRequest r) => Ok(new { paths = _git.CleanDryRun(r.Id) });

    [HttpPost("/api/git/clean")]
    public IActionResult Clean([FromBody] GitPathsRequest r) => Ok(_git.Clean(r.Id, r.Paths));

    [HttpPost("/api/git/stash/save")]
    public IActionResult StashSave([FromBody] GitStashSaveRequest r) => Ok(_git.StashSave(r.Id, r.Message));

    [HttpPost("/api/git/stash/apply")]
    public IActionResult StashApply([FromBody] GitStashRefRequest r) => Ok(_git.StashApply(r.Id, r.Ref));

    [HttpPost("/api/git/stash/pop")]
    public IActionResult StashPop([FromBody] GitStashRefRequest r) => Ok(_git.StashPop(r.Id, r.Ref));

    [HttpPost("/api/git/stash/drop")]
    public IActionResult StashDrop([FromBody] GitStashRefRequest r) => Ok(_git.StashDrop(r.Id, r.Ref));

    [HttpPost("/api/git/tag/create")]
    public IActionResult CreateTag([FromBody] GitCreateTagRequest r) => Ok(_git.CreateTag(r.Id, r.Name, r.Message, r.CommitId));

    [HttpPost("/api/git/tag/push")]
    public IActionResult PushTag([FromBody] GitStashRefRequest r) => Ok(_git.PushTag(r.Id, r.Ref));

    [HttpPost("/api/git/tag/delete")]
    public IActionResult DeleteTag([FromBody] GitDeleteTagRequest r) => Ok(_git.DeleteTag(r.Id, r.Name, r.Local, r.Remote));

    [HttpPost("/api/git/cherry-pick")]
    public IActionResult CherryPick([FromBody] GitCommitIdRequest r) => Ok(_git.CherryPick(r.Id, r.CommitId));

    [HttpPost("/api/git/revert")]
    public IActionResult Revert([FromBody] GitCommitIdRequest r) => Ok(_git.Revert(r.Id, r.CommitId));

    // Browser diff viewer: file list, then one file's patch on demand.
    [HttpPost("/api/git/diff/files")]
    public IActionResult DiffFiles([FromBody] GitDiffFilesRequest r) => Ok(_git.GetDiffFiles(r.Id, r.Mode, r.Commit, r.BaseRef));

    [HttpPost("/api/git/diff/patch")]
    public IActionResult DiffPatch([FromBody] GitDiffPatchRequest r) => Ok(_git.GetDiffPatch(r.Id, r.Mode, r.Commit, r.Path, r.OldPath, r.BaseRef));

    [HttpPost("/api/git/file/blame")]
    public IActionResult FileBlame([FromBody] GitFilePathRequest r) => Ok(_git.GetFileBlame(r.Id, r.Path));

    [HttpPost("/api/git/file/history")]
    public IActionResult FileHistory([FromBody] GitFilePathRequest r) => Ok(_git.GetFileHistory(r.Id, r.Path));

    [HttpPost("/api/git/reflog")]
    public IActionResult Reflog([FromBody] GitIdRequest r) => Ok(_git.Reflog(r.Id));

    [HttpPost("/api/git/reset-hard")]
    public IActionResult ResetHard([FromBody] GitCommitIdRequest r) => Ok(_git.ResetHard(r.Id, r.CommitId));

    [HttpPost("/api/git/reset")]
    public IActionResult Reset([FromBody] GitResetRequest r) => Ok(_git.Reset(r.Id, r.CommitId, r.Mode));

    [HttpPost("/api/git/branch/delete")]
    public IActionResult DeleteBranch([FromBody] GitDeleteBranchRequest r) => Ok(_git.DeleteBranch(r.Id, r.Branch, r.Force, r.Local, r.Remote, r.RemoteName));

    [HttpPost("/api/git/branch/delete-remote-only")]
    public IActionResult DeleteRemoteOnly([FromBody] GitRemoteNameRequest r) => Ok(_git.DeleteRemoteOnlyBranch(r.Id, r.Name));

    [HttpPost("/api/git/branch/delete-many")]
    public IActionResult DeleteBranches([FromBody] GitDeleteBranchesRequest r) => Ok(_git.DeleteBranches(r.Id, r.Branches, r.Force, r.Local, r.Remote));

    [HttpPost("/api/git/branch/checkout-remote")]
    public IActionResult CheckoutRemote([FromBody] GitRemoteNameRequest r) => Ok(_git.CheckoutRemoteBranch(r.Id, r.Name));

    [HttpPost("/api/git/export/zip")]
    public IActionResult SaveAsZip([FromBody] GitIdRequest r) => Ok(_git.SaveAsZip(r.Id));

    [HttpPost("/api/git/export/files")]
    public IActionResult SaveAsFiles([FromBody] GitExportRequest r) => Ok(_git.SaveAsFiles(r.Id, r.KeepDirectory));
}
