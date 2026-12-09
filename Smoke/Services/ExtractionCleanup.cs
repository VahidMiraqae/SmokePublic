using System.IO;

namespace Smoke.Services;

/// <summary>
/// Removes the single-file extraction folders left behind by earlier Smoke builds.
///
/// Smoke publishes as one exe with IncludeAllContentForSelfExtract, so at every startup the runtime
/// unpacks the whole bundle (assemblies, native dlls, wwwroot) into %TEMP%\.net\Smoke\&lt;build hash&gt;
/// and runs from there. That folder is AppContext.BaseDirectory for the process, and the runtime never
/// deletes it: every build that is ever run leaves about 15 MB in Temp permanently, one folder per build,
/// which for Smoke is effectively one per commit. The folders cannot be avoided, because the shipped app
/// is a single exe and the updater only swaps that exe, so the bundle has to carry wwwroot and the native
/// dlls with it.
///
/// Best-effort: anything that cannot be removed is left alone and tried again on the next start.
/// </summary>
public static class ExtractionCleanup
{
    /// <summary>
    /// A folder newer than this can belong to a Smoke process that is still extracting its bundle, or to
    /// a second instance that started over an already running one and is on its way out.
    /// </summary>
    private static readonly TimeSpan MinAge = TimeSpan.FromMinutes(10);

    /// <summary>Prunes the extraction folders of this app, keeping the one this process runs from.</summary>
    public static void Run()
    {
        var exePath = Environment.ProcessPath;
        if (exePath is null) return;

        var root = ExtractionRoot(Path.GetFileNameWithoutExtension(exePath));
        if (!IsBuildFolder(AppContext.BaseDirectory, root)) return;

        PruneOldBuilds(root, AppContext.BaseDirectory);
    }

    /// <summary>Where the runtime unpacks a bundle of this app: %TEMP%\.net\&lt;appName&gt;.</summary>
    public static string ExtractionRoot(string appName) =>
        Path.Combine(Path.GetTempPath(), ".net", appName);

    /// <summary>
    /// True only for the direct build folder of a bundle extraction (%TEMP%\.net\Smoke\&lt;hash&gt;). A loose
    /// build runs from bin\...\, and must not prune the folders of the published app it shares a name with.
    /// </summary>
    public static bool IsBuildFolder(string baseDirectory, string root)
    {
        var parent = Directory.GetParent(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory)));
        return parent is not null
            && string.Equals(Path.TrimEndingDirectorySeparator(parent.FullName), root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Deletes every build folder under <paramref name="root"/> except <paramref name="currentDir"/>.
    /// Split out of <see cref="Run"/> so it can be pointed at a scratch folder.
    /// </summary>
    public static void PruneOldBuilds(string root, string currentDir)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var currentName = Path.GetFileName(Path.TrimEndingDirectorySeparator(currentDir));
            var oldestAllowed = DateTime.UtcNow - MinAge;

            foreach (var folder in Directory.EnumerateDirectories(root))
            {
                if (string.Equals(Path.GetFileName(folder), currentName, StringComparison.OrdinalIgnoreCase)) continue;
                if (Directory.GetLastWriteTimeUtc(folder) > oldestAllowed) continue;
                Remove(folder);
            }
        }
        catch
        {
            // Cleaning up is never worth failing startup over.
        }
    }

    /// <summary>
    /// Removes a build folder. The assemblies go first: a folder that is mid-extraction or held by
    /// something outside Smoke then fails before its wwwroot is touched. A process that has already loaded
    /// these assemblies survives their removal on Windows, but its static files would not, so the age
    /// check in <see cref="PruneOldBuilds"/> is what protects a running instance of another build.
    /// </summary>
    private static void Remove(string folder)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories))
                File.Delete(file);

            Directory.Delete(folder, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
