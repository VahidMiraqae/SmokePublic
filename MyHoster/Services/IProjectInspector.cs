namespace MyHoster.Services
{
    /// <summary>Locates a project's single .csproj and derives the entry DLL name from it (or from output).</summary>
    public interface IProjectInspector
    {
        /// <summary>The single top-level <c>*.csproj</c> in the directory. Throws if none or more than one.</summary>
        string FindProjectFile(string projectDirectory);

        /// <summary>True when the directory contains exactly one top-level <c>*.csproj</c>.</summary>
        bool ContainsSingleProjectFile(string? projectDirectory);

        /// <summary>DLL name from the single .csproj: its <c>AssemblyName</c>, else the file stem, + ".dll".</summary>
        string GetEntryDllName(string projectDirectory);

        /// <summary>Entry DLL detected from a published folder's single <c>*.runtimeconfig.json</c>, or null.</summary>
        string? DetectEntryDllFromOutput(string publishedFolder);
    }
}
