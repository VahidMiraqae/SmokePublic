using Smoke.Machine;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The parts of the disk page that can be checked without a gigabyte folder: that a measurement adds up what it
/// walks, that it can leave a shared subtree out so the number matches the disk, and that emptying refuses a
/// folder Windows owns rather than trying it.
/// </summary>
public sealed class DiskUsageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-disk-" + Guid.NewGuid().ToString("N"));

    public DiskUsageTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private string Write(string relative, int bytes)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [Fact]
    public void Measure_adds_up_every_file_below_a_folder()
    {
        Write("a.bin", 1000);
        Write(@"sub\b.bin", 2000);
        Write(@"sub\deeper\c.bin", 3000);

        var measured = DiskUsage.Measure(_root, DateTime.UtcNow.AddSeconds(30));

        Assert.Equal(6000, measured.Bytes);
        Assert.Equal(3, measured.Files);
        Assert.True(measured.Complete);
    }

    [Fact]
    public void Measure_leaves_out_a_subtree_the_caller_skips()
    {
        Write("kept.bin", 1000);
        Write(@"layers\files\linked.bin", 900000);

        var measured = DiskUsage.Measure(_root, DateTime.UtcNow.AddSeconds(30),
            path => path.EndsWith(@"\files", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(1000, measured.Bytes);
        Assert.Equal(1, measured.Files);
    }

    [Fact]
    public void Measure_reports_incomplete_rather_than_a_small_number_when_time_runs_out()
    {
        for (var i = 0; i < 400; i++) Write($@"bulk\{i}.bin", 1);

        var measured = DiskUsage.Measure(_root, DateTime.UtcNow.AddTicks(-1));

        Assert.False(measured.Complete);
    }

    [Fact]
    public void Measure_of_a_missing_folder_is_zero_and_complete()
    {
        var measured = DiskUsage.Measure(Path.Combine(_root, "gone"), DateTime.UtcNow.AddSeconds(5));

        Assert.Equal(0, measured.Bytes);
        Assert.True(measured.Complete);
    }

    [Fact]
    public void Plain_files_are_not_reported_as_hardlinks()
    {
        Write("one.bin", 10);
        Write(@"two\three.bin", 10);

        Assert.False(DiskUsage.MostlyHardlinked(_root));
    }

    [Fact]
    public void Children_are_sorted_by_size_and_leave_the_folder_itself_out()
    {
        Write(@"big\a.bin", 5000);
        Write(@"small\b.bin", 10);

        var children = DiskUsage.Children(_root, 10, DateTime.UtcNow.AddSeconds(30));

        Assert.Equal("big", children[0].Name);
        Assert.Equal(5000, children[0].Bytes);
        Assert.Equal("small", children[1].Name);
    }

    [Fact]
    public void Children_of_a_missing_folder_say_so()
    {
        Assert.Throws<DirectoryNotFoundException>(() =>
            DiskUsage.Children(Path.Combine(_root, "gone"), 10, DateTime.UtcNow.AddSeconds(5)));
    }

    [Theory]
    [InlineData("winsxs")]
    [InlineData("windowsold")]
    [InlineData("pagefile")]
    [InlineData("hiberfil")]
    public void Emptying_a_folder_windows_owns_is_refused(string key)
    {
        var error = Assert.Throws<InvalidOperationException>(() => DiskUsage.Clear(key));
        Assert.Contains("not emptied from here", error.Message);
    }

    [Fact]
    public void Emptying_an_unknown_name_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => DiskUsage.Clear("C:\\Windows\\System32"));
        Assert.Contains("nothing to empty", error.Message);
    }

    [Fact]
    public void Every_folder_on_the_list_has_a_key_of_its_own_and_a_rooted_path()
    {
        var known = DiskUsage.Known();

        Assert.Equal(known.Count, known.Select(k => k.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(known, item => Assert.True(Path.IsPathRooted(item.Path), $"{item.Key} has a relative path"));
        Assert.All(known, item => Assert.False(string.IsNullOrWhiteSpace(item.Title)));
        Assert.All(known, item => Assert.False(string.IsNullOrWhiteSpace(item.What)));
        // A folder this page does not empty has to say who owns it instead.
        Assert.All(known.Where(k => !k.Clearable), item => Assert.False(string.IsNullOrWhiteSpace(item.Note), $"{item.Key} is not clearable without saying why"));
    }

    [Fact]
    public void The_sandbox_leftovers_are_the_one_that_needs_the_shared_bytes_explained()
    {
        var containers = DiskUsage.Known().Single(k => k.Key == "containers");

        Assert.True(containers.Clearable);
        Assert.Contains("no data of its own", containers.Note, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Only_the_sandbox_layer_copies_count_as_shared_content()
    {
        Assert.True(DiskUsage.IsSandboxLayerFiles(@"C:\ProgramData\Microsoft\Windows\Containers\Layers\0ff5a341\Files"));
        Assert.False(DiskUsage.IsSandboxLayerFiles(@"C:\ProgramData\Microsoft\Windows\Containers\ContainerStorages\e1556860"));
        Assert.False(DiskUsage.IsSandboxLayerFiles(@"C:\ProgramData\Microsoft\Windows\Containers\Layers\0ff5a341\Hives"));
        Assert.False(DiskUsage.IsSandboxLayerFiles(@"C:\Windows\WinSxS\Files"));
    }

    [Fact]
    public void Volumes_report_room_and_free_space()
    {
        var volumes = DiskUsage.Volumes();

        Assert.NotEmpty(volumes);
        Assert.All(volumes, v => Assert.True(v.TotalBytes > 0));
        Assert.All(volumes, v => Assert.InRange(v.FreeBytes, 0, v.TotalBytes));
    }
}
