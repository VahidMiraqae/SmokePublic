using System.IO;
using Smoke.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// Pruning the single-file extraction folders of older builds. Pointed at a scratch folder instead of the
/// real %TEMP%\.net\Smoke, so it also shows what the age check protects.
/// </summary>
public sealed class ExtractionCleanupTests : IDisposable
{
    private readonly string _root;
    private readonly string _current;

    public ExtractionCleanupTests()
    {
        _root = ExtractionCleanup.ExtractionRoot("SmokePruneTests-" + Guid.NewGuid().ToString("N"));
        _current = Build("current", age: TimeSpan.Zero);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void Older_build_folders_are_removed_and_the_running_one_is_kept()
    {
        var previous = Build("previous", age: TimeSpan.FromHours(2));

        ExtractionCleanup.PruneOldBuilds(_root, _current);

        Assert.False(Directory.Exists(previous));
        Assert.True(File.Exists(Path.Combine(_current, "Smoke.dll")));
        Assert.True(File.Exists(Path.Combine(_current, "wwwroot", "index.html")));
    }

    [Fact]
    public void Folder_written_a_moment_ago_is_left_alone()
    {
        // A second instance started over a running one extracts, fails the single-instance mutex and exits;
        // pruning it while it is still starting would break that start-up.
        var starting = Build("starting", age: TimeSpan.FromSeconds(5));

        ExtractionCleanup.PruneOldBuilds(_root, _current);

        Assert.True(Directory.Exists(starting));
    }

    [Fact]
    public void Missing_root_is_ignored() =>
        ExtractionCleanup.PruneOldBuilds(Path.Combine(_root, "no-such-root"), _current);

    [Theory]
    [InlineData("a1b2c3d4", true)]            // the build folder of this very extraction
    [InlineData("", false)]                   // the root itself
    [InlineData("a1b2c3d4\\wwwroot", false)]  // deeper inside a build folder
    public void Only_the_build_folder_of_an_extraction_counts(string relative, bool expected)
    {
        Directory.CreateDirectory(Path.Combine(_root, "a1b2c3d4"));
        Assert.Equal(expected, ExtractionCleanup.IsBuildFolder(Path.Combine(_root, relative), _root));
    }

    [Fact]
    public void Loose_build_folder_is_not_an_extraction_folder()
    {
        var loose = Path.Combine(_root, "..", "bin", "Release", "net10.0-windows");
        Assert.False(ExtractionCleanup.IsBuildFolder(loose, _root));
    }

    /// <summary>Creates one build folder with an assembly and a wwwroot file, aged as requested.</summary>
    private string Build(string name, TimeSpan age)
    {
        var folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(folder, "wwwroot"));
        File.WriteAllText(Path.Combine(folder, "Smoke.dll"), "fake assembly");
        File.WriteAllText(Path.Combine(folder, "wwwroot", "index.html"), "<html></html>");
        Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow - age);
        return folder;
    }
}
