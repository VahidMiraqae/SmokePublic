using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace MyHoster.Services
{
    /// <summary>Implements project/output inspection so the .csproj and DLL names are never hardcoded.</summary>
    public class ProjectInspector : IProjectInspector
    {
        private const string RuntimeConfigSuffix = ".runtimeconfig.json";

        public string FindProjectFile(string projectDirectory)
        {
            if (string.IsNullOrWhiteSpace(projectDirectory))
                throw new InvalidOperationException("Project directory is not set.");
            if (!Directory.Exists(projectDirectory))
                throw new DirectoryNotFoundException($"Project directory not found: {projectDirectory}");

            string[] projects = Directory.GetFiles(projectDirectory, "*.csproj", SearchOption.TopDirectoryOnly);
            if (projects.Length == 0)
                throw new FileNotFoundException($"No .csproj file found in {projectDirectory}.");
            if (projects.Length > 1)
                throw new InvalidOperationException($"Multiple .csproj files found in {projectDirectory}; a project folder must contain exactly one.");

            return projects[0];
        }

        public bool ContainsSingleProjectFile(string? projectDirectory)
        {
            if (string.IsNullOrWhiteSpace(projectDirectory) || !Directory.Exists(projectDirectory))
                return false;

            return Directory.GetFiles(projectDirectory, "*.csproj", SearchOption.TopDirectoryOnly).Length == 1;
        }

        public string GetEntryDllName(string projectDirectory)
        {
            string csproj = FindProjectFile(projectDirectory);
            string? assemblyName = ReadAssemblyName(csproj);
            string baseName = string.IsNullOrWhiteSpace(assemblyName)
                ? Path.GetFileNameWithoutExtension(csproj)
                : assemblyName!.Trim();
            return baseName + ".dll";
        }

        public string? DetectEntryDllFromOutput(string publishedFolder)
        {
            if (string.IsNullOrWhiteSpace(publishedFolder) || !Directory.Exists(publishedFolder))
                return null;

            string[] configs = Directory.GetFiles(publishedFolder, "*" + RuntimeConfigSuffix, SearchOption.TopDirectoryOnly);
            if (configs.Length != 1)
                return null;

            string fileName = Path.GetFileName(configs[0]);
            string baseName = fileName.Substring(0, fileName.Length - RuntimeConfigSuffix.Length);
            return baseName + ".dll";
        }

        private static string? ReadAssemblyName(string csprojPath)
        {
            try
            {
                var doc = XDocument.Load(csprojPath);
                string? value = doc.Descendants()
                    .FirstOrDefault(e => string.Equals(e.Name.LocalName, "AssemblyName", StringComparison.OrdinalIgnoreCase))
                    ?.Value?.Trim();

                // Ignore empty or MSBuild-expression values (e.g. "$(MSBuildProjectName)") — fall back to the file stem.
                if (string.IsNullOrWhiteSpace(value) || value!.Contains('$'))
                    return null;

                return value;
            }
            catch
            {
                return null;
            }
        }
    }
}
