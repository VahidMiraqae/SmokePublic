namespace Smoke.Common.GitInCSharp;

/// <summary>
/// A git operation that leaves the repository paused mid-way -- checkout and most other commands
/// are blocked (or actively unsafe) until it's continued, skipped, or aborted, and the escape
/// hatch is a command most users only know from the command line (`git rebase --abort`, etc.).
/// </summary>
public enum GitOperationState
{
    None,
    Rebasing,
    Merging,
    CherryPicking,
    Reverting,
    Bisecting,
}
