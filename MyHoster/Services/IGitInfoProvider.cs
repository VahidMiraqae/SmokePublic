namespace MyHoster.Services
{
    /// <summary>Reads the current branch and short commit of a directory's git repository (if any).</summary>
    public interface IGitInfoProvider
    {
        /// <summary>Branch, short commit, and the first non-empty line of the commit message; null when the
        /// directory is missing / not in a git repo / git is absent.</summary>
        (string Branch, string Commit, string Message)? GetInfo(string? directory);
    }
}
