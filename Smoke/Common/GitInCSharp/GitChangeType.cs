namespace Smoke.Common.GitInCSharp;

// Enum for all possible git status codes
public enum GitChangeType
{
    Unmodified,     // (not typically shown in status)
    Modified,       // M - file has been modified
    Added,          // A - file has been added
    Deleted,        // D - file has been deleted
    Renamed,        // R - file has been renamed
    Copied,         // C - file has been copied
    Untracked,      // ?? - file is untracked
    Ignored,        // ! - file is ignored (with --ignored flag)
    TypeChanged,    // T - file type changed (e.g., from file to symlink)
    Unmerged,       // U - unmerged changes (conflicts)
    ModifiedStaged, // M (staged version) - modified in staging area
    AddedStaged,    // A (staged version) - added in staging area
    DeletedStaged,  // D (staged version) - deleted in staging area
    RenamedStaged,  // R (staged version) - renamed in staging area
    CopiedStaged,   // C (staged version) - copied in staging area
    TypeChangedStaged // T (staged version) - type changed in staging area
}