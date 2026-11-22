using AShort.Share;
using Xunit;

namespace AShort.Tests;

/// <summary>Each test gets its own share root, so nothing touches the real %LocalAppData%\AShort\Share.</summary>
public sealed class ShareStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ashort-share-tests", Guid.NewGuid().ToString("N"));
    private readonly ShareStore _store;

    public ShareStoreTests()
    {
        _store = new ShareStore(_root);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private string NewShare() => _store.Create("Test").Id;

    private Task<string> Upload(string shareId, string? dir, string name, string text) =>
        _store.SaveUploadAsync(shareId, dir, name, new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)));

    [Theory]
    [InlineData("", "a.txt", "")]
    [InlineData("Team", "a.txt", "Team")]
    [InlineData("Team", "Photos/2024/a.jpg", "Team/Photos/2024")]
    [InlineData("", "Photos/a.jpg", "Photos")]
    [InlineData("Team", null, "Team")]
    public void Uploaded_files_go_to_the_target_folder_plus_the_folder_they_came_from(string target, string? folder, string expected)
    {
        Assert.Equal(expected, ShareStore.UploadFolder(target, folder));
    }

    [Fact]
    public async Task Uploading_a_folder_tree_into_a_subfolder_keeps_the_tree_under_that_subfolder()
    {
        var id = NewShare();
        var saved = await Upload(id, ShareStore.UploadFolder("Reports", "2024/q1.txt"), "q1.txt", "data");
        Assert.Equal("Reports/2024/q1.txt", saved);
        Assert.Equal("data", File.ReadAllText(Path.Combine(_store.RootFor(id), "Reports", "2024", "q1.txt")));
    }

    [Fact]
    public async Task Duplicate_file_names_are_numbered_from_2_before_the_extension()
    {
        var id = NewShare();
        Assert.Equal("photo.jpg", await Upload(id, null, "photo.jpg", "a"));
        Assert.Equal("photo (2).jpg", await Upload(id, null, "photo.jpg", "b"));
        Assert.Equal("photo (3).jpg", await Upload(id, null, "photo.jpg", "c"));
        Assert.Equal("b", File.ReadAllText(Path.Combine(_store.RootFor(id), "photo (2).jpg")));
    }

    [Fact]
    public void New_folders_with_a_taken_name_get_the_next_number()
    {
        var id = NewShare();
        Assert.Equal("New folder", _store.CreateFolder(id, null, "New folder"));
        Assert.Equal("New folder (2)", _store.CreateFolder(id, null, "New folder"));
    }

    [Theory]
    [InlineData("Report (final)")]
    [InlineData("draft_")]
    [InlineData("v1-2")]
    [InlineData("CONTACTS.txt")]
    public void Names_Windows_can_store_are_accepted(string name)
    {
        Assert.Equal(name, _store.CreateFolder(NewShare(), null, name));
    }

    [Theory]
    [InlineData("name.")]
    [InlineData(".hidden")]
    [InlineData("CON")]
    [InlineData("nul.txt")]
    [InlineData("bad:name")]
    public void Names_Windows_cannot_store_are_refused(string name)
    {
        Assert.Throws<InvalidOperationException>(() => _store.CreateFolder(NewShare(), null, name));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../outside")]
    [InlineData("a/../../outside")]
    public void Paths_cannot_climb_out_of_the_share(string relative)
    {
        Assert.Throws<InvalidOperationException>(() => _store.Resolve(NewShare(), relative));
    }

    [Theory]
    [InlineData("../../etc")]
    [InlineData("short")]
    public void Malformed_share_ids_are_refused(string id)
    {
        Assert.Throws<InvalidOperationException>(() => _store.RootFor(id));
    }

    [Fact]
    public async Task Renaming_only_the_letter_case_of_a_file_works()
    {
        var id = NewShare();
        await Upload(id, null, "notes.txt", "x");
        Assert.Equal("Notes.txt", _store.RenameItem(id, "notes.txt", "Notes.txt"));
        Assert.Contains(_store.List(id, null), e => e.Name == "Notes.txt");
    }

    [Fact]
    public async Task Renaming_onto_an_existing_name_is_refused()
    {
        var id = NewShare();
        await Upload(id, null, "a.txt", "1");
        await Upload(id, null, "b.txt", "2");
        Assert.Throws<InvalidOperationException>(() => _store.RenameItem(id, "b.txt", "a.txt"));
    }

    [Fact]
    public async Task Hidden_and_half_written_files_are_left_out_of_the_listing()
    {
        var id = NewShare();
        await Upload(id, null, "visible.txt", "x");
        File.WriteAllText(Path.Combine(_store.RootFor(id), ".leftover.part"), "half");
        Assert.Equal(new[] { "visible.txt" }, _store.List(id, null).Select(e => e.Name));
    }

    [Fact]
    public async Task A_failed_upload_leaves_no_partial_file_behind()
    {
        var id = NewShare();
        await Assert.ThrowsAsync<IOException>(() => _store.SaveUploadAsync(id, null, "broken.bin", new BrokenStream()));
        Assert.Empty(Directory.GetFiles(_store.RootFor(id), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Deleting_a_share_removes_it_and_its_files()
    {
        var id = NewShare();
        var root = _store.RootFor(id);
        _store.Delete(id);
        Assert.Null(_store.Find(id));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void The_server_switch_is_saved_for_the_next_start()
    {
        _store.ServerOn = true;
        Assert.True(new ShareStore(_root).ServerOn);
    }

    /// <summary>A source that fails halfway through, like a dropped connection.</summary>
    private sealed class BrokenStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("connection lost");
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
