namespace AShort.Hoster.Services
{
    public interface IGitInfoProvider
    {
        (string Branch, string Commit, string Message)? GetInfo(string? directory);
    }
}
