namespace AShort.Hoster.Services
{
    public interface IProjectInspector
    {
        string FindProjectFile(string projectDirectory);
        bool ContainsSingleProjectFile(string? projectDirectory);
        string GetEntryDllName(string projectDirectory);
        string? DetectEntryDllFromOutput(string publishedFolder);
    }
}
