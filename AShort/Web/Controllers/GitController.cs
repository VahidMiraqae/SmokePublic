using System.Collections.Generic;
using AShort.Git.Core;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public class GitIdRequest { public string Id { get; set; } = string.Empty; }
public class GitRepoRequest { public string Directory { get; set; } = string.Empty; }
public class GitSetDirectoryRequest { public string Id { get; set; } = string.Empty; public string Directory { get; set; } = string.Empty; }

public class GitRenameRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; }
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
public class GitDeleteBranchRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public bool Force { get; set; } public bool Local { get; set; } public bool Remote { get; set; } public string? RemoteName { get; set; } }
public class GitRemoteNameRequest { public string Id { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; }
public class GitExportRequest { public string Id { get; set; } = string.Empty; public bool KeepDirectory { get; set; } }
public class GitAllExpandedRequest { public string Id { get; set; } = string.Empty; public bool Expanded { get; set; } }
public class GitMergeRequestRequest { public string Id { get; set; } = string.Empty; public string Branch { get; set; } = string.Empty; public string Target { get; set; } = string.Empty; }

public class GitDeleteBranchesRequest { public string Id { get; set; } = string.Empty; public string[] Branches { get; set; } = System.Array.Empty<string>(); public bool Force { get; set; } public bool Local { get; set; } public bool Remote { get; set; } }
public class GitCommitPageRequest { public string Id { get; set; } = string.Empty; public int Skip { get; set; } public int Count { get; set; } }
public class GitDiffFilesRequest { public string Id { get; set; } = string.Empty; public string Mode { get; set; } = "working"; public string? Commit { get; set; } }
public class GitDiffPatchRequest { public string Id { get; set; } = string.Empty; public string Mode { get; set; } = "working"; public string? Commit { get; set; } public string Path { get; set; } = string.Empty; public string? OldPath { get; set; } }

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
        var s = _git.GetCommitPage(r.Id, r.Skip, r.Count);
        return s is null ? NotFound() : Ok(s);
    }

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

    [HttpPost("/api/git/fetch")]
    public IActionResult Fetch([FromBody] GitIdRequest r) => Ok(_git.Fetch(r.Id));

    [HttpPost("/api/git/pull")]
    public IActionResult Pull([FromBody] GitIdRequest r) => Ok(_git.Pull(r.Id));

    [HttpPost("/api/git/pull-rebase")]
    public IActionResult PullRebase([FromBody] GitIdRequest r) => Ok(_git.PullRebase(r.Id));

    [HttpPost("/api/git/push")]
    public IActionResult Push([FromBody] GitBranchRequest r) => Ok(_git.Push(r.Id, r.Branch));

    [HttpPost("/api/git/upstream")]
    public IActionResult SetUpstream([FromBody] GitUpstreamRequest r) => Ok(_git.SetUpstream(r.Id, r.Branch, r.UpstreamRef));

    [HttpPost("/api/git/merge")]
    public IActionResult Merge([FromBody] GitBranchRequest r) => Ok(_git.MergeIntoCurrent(r.Id, r.Branch));

    [HttpPost("/api/git/squash-merge")]
    public IActionResult SquashMerge([FromBody] GitSquashRequest r) => Ok(_git.SquashMerge(r.Id, r.Branch, r.Message, r.Amend, r.Paths));

    [HttpPost("/api/git/rebase")]
    public IActionResult Rebase([FromBody] GitBranchRequest r) => Ok(_git.RebaseOnto(r.Id, r.Branch));

    [HttpPost("/api/git/operation/abort")]
    public IActionResult Abort([FromBody] GitIdRequest r) => Ok(_git.AbortOperation(r.Id));

    [HttpPost("/api/git/operation/continue")]
    public IActionResult Continue([FromBody] GitIdRequest r) => Ok(_git.ContinueOperation(r.Id));

    [HttpPost("/api/git/operation/skip")]
    public IActionResult Skip([FromBody] GitIdRequest r) => Ok(_git.SkipOperation(r.Id));

    [HttpPost("/api/git/diff-working-tree")]
    public IActionResult DiffWorkingTree([FromBody] GitIdRequest r) => Ok(_git.DiffWorkingTree(r.Id));

    [HttpPost("/api/git/commit")]
    public IActionResult Commit([FromBody] GitCommitRequest r) => Ok(_git.Commit(r.Id, r.Message, r.Amend, r.Paths));

    [HttpPost("/api/git/uncommit")]
    public IActionResult Uncommit([FromBody] GitIdRequest r) => Ok(_git.Uncommit(r.Id));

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

    [HttpPost("/api/git/diff-commit")]
    public IActionResult DiffCommit([FromBody] GitCommitIdRequest r) => Ok(_git.DiffCommit(r.Id, r.CommitId));

    // Browser diff viewer: file list, then one file's patch on demand.
    [HttpPost("/api/git/diff/files")]
    public IActionResult DiffFiles([FromBody] GitDiffFilesRequest r) => Ok(_git.GetDiffFiles(r.Id, r.Mode, r.Commit));

    [HttpPost("/api/git/diff/patch")]
    public IActionResult DiffPatch([FromBody] GitDiffPatchRequest r) => Ok(_git.GetDiffPatch(r.Id, r.Mode, r.Commit, r.Path, r.OldPath));

    [HttpPost("/api/git/reflog")]
    public IActionResult Reflog([FromBody] GitIdRequest r) => Ok(_git.Reflog(r.Id));

    [HttpPost("/api/git/reset-hard")]
    public IActionResult ResetHard([FromBody] GitCommitIdRequest r) => Ok(_git.ResetHard(r.Id, r.CommitId));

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
