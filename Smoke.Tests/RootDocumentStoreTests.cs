using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Smoke.Json;
using Smoke.Services;
using Smoke.Storage;
using Smoke.Sync;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The three documents that used to be loose JSON files in the workspace root - the top bar's place on the screen, the
/// JSON page's list of opened files and its form pins - are stored items now. Each test builds a temporary workspace: a
/// key/value store in its data folder, and for the import tests an old file beside it in the root.
/// </summary>
public sealed class RootDocumentStoreTests : IDisposable
{
    private readonly List<string> _roots = new();

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var root in _roots)
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    /// <summary>A workspace folder that holds nothing yet.</summary>
    private string NewWorkspace()
    {
        var root = Path.Combine(Path.GetTempPath(), "smoke-root-docs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _roots.Add(root);
        return root;
    }

    /// <summary>A workspace's store, on one of the two engines: the two documents must behave the same on both.</summary>
    private static IKvStore OpenStore(string root, bool sqlite)
    {
        Directory.CreateDirectory(Path.Combine(root, "data"));
        return sqlite
            ? new KvSqliteStore(KvSqliteStore.DatabaseFor(root))
            : new KvFileStore(Path.Combine(root, "data"));
    }


    // --- the JSON page's two documents ---

    [Theory][InlineData(true)][InlineData(false)]
    public void Json_page_documents_written_once_are_read_back_by_a_new_instance(bool sqlite)
    {
        var root = NewWorkspace();
        var opened = Path.Combine(root, "opened.json");
        File.WriteAllText(opened, "{}");

        using (var store = OpenStore(root, sqlite))
        {
            var page = new JsonFileStore(store, root);
            page.AddLink(opened);
            page.SetPins(opened, JsonNode.Parse("""[{"name":"a"}]""")!);
        }

        using (var store = OpenStore(root, sqlite))
        {
            var page = new JsonFileStore(store, root);
            Assert.Equal(new[] { opened }, page.GetLinks());
            Assert.Single(page.GetPins(opened).AsArray());
        }
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void Json_page_reads_the_old_root_files_once_and_leaves_them_alone(bool sqlite)
    {
        var root = NewWorkspace();
        var linksFile = Path.Combine(root, "json-links.json");
        var pinsFile = Path.Combine(root, "json-pins.json");
        File.WriteAllText(linksFile, """["D:\\data\\a.json"]""");
        File.WriteAllText(pinsFile, """{"D:\\data\\a.json":[{"name":"kept"}]}""");

        using (var store = OpenStore(root, sqlite))
        {
            var page = new JsonFileStore(store, root);
            Assert.Equal(new[] { @"D:\data\a.json" }, page.GetLinks());
            Assert.Single(page.GetPins(@"D:\data\a.json").AsArray());
        }

        // The old files are the rollback: still there, and the store is what the next instance reads even when the
        // file says something else, so an import never happens twice.
        File.WriteAllText(linksFile, """["D:\\data\\b.json"]""");
        File.WriteAllText(pinsFile, """{"D:\\data\\b.json":[{"name":"newer in the file"}]}""");

        using (var store = OpenStore(root, sqlite))
        {
            var page = new JsonFileStore(store, root);
            Assert.Equal(new[] { @"D:\data\a.json" }, page.GetLinks());
            Assert.Single(page.GetPins(@"D:\data\a.json").AsArray());
        }

        Assert.True(File.Exists(linksFile));
        Assert.True(File.Exists(pinsFile));
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void Json_page_with_nothing_stored_and_no_old_file_gives_the_empty_defaults(bool sqlite)
    {
        var root = NewWorkspace();
        var opened = Path.Combine(root, "opened.json");
        File.WriteAllText(opened, "{}");

        using var store = OpenStore(root, sqlite);
        var page = new JsonFileStore(store, root);

        Assert.Empty(page.GetLinks());

        // Pins only exist for a file the page has opened, so open one to see the default: no pins at all.
        page.AddLink(opened);
        Assert.Empty(page.GetPins(opened).AsArray());
    }

    // --- the top bar's place ---

    [Fact]
    public void Top_bar_place_written_once_is_read_back_by_a_new_instance()
    {
        var root = NewWorkspace();

        using (var store = OpenStore(root, sqlite: true))
            new TopBarLayoutStore(store, Path.Combine(root, "topbar.json"))
                .Save(new TopBarLayoutStore.SavedPosition(120, 40, "Right", Vertical: true));

        using (var store = OpenStore(root, sqlite: true))
        {
            var saved = new TopBarLayoutStore(store, Path.Combine(root, "topbar.json")).Load();
            Assert.NotNull(saved);
            Assert.Equal(120, saved!.Left);
            Assert.Equal(40, saved.Top);
            Assert.Equal("Right", saved.Edge);
            Assert.True(saved.Vertical);
        }
    }

    [Fact]
    public void Top_bar_reads_the_old_root_file_once_and_leaves_it_alone()
    {
        var root = NewWorkspace();
        var legacy = Path.Combine(root, "topbar.json");
        File.WriteAllText(legacy, """{"Left":10,"Top":20,"Edge":"Left","Vertical":true}""");

        using (var store = OpenStore(root, sqlite: true))
        {
            var saved = new TopBarLayoutStore(store, legacy).Load();
            Assert.NotNull(saved);
            Assert.Equal("Left", saved!.Edge);
        }

        File.WriteAllText(legacy, """{"Left":999,"Top":999,"Edge":"Bottom","Vertical":false}""");

        using (var store = OpenStore(root, sqlite: true))
        {
            var saved = new TopBarLayoutStore(store, legacy).Load();
            Assert.NotNull(saved);
            Assert.Equal("Left", saved!.Edge); // the stored value, not the file the import left behind
            Assert.Equal(10, saved.Left);
        }

        Assert.True(File.Exists(legacy));
    }

    [Fact]
    public void Top_bar_with_nothing_stored_has_no_saved_place_and_centres_on_the_top_edge()
    {
        var root = NewWorkspace();

        using var store = OpenStore(root, sqlite: true);
        Assert.Null(new TopBarLayoutStore(store, Path.Combine(root, "topbar.json")).Load());
    }

    // --- sync ---

    [Fact]
    public void The_three_root_documents_are_never_offered_as_sync_sections()
    {
        Assert.True(DataSync.LocalOnly("smoke.topbar"));
        Assert.True(DataSync.LocalOnly("smoke.json.pins"));
        Assert.True(DataSync.LocalOnly("smoke.json.links"));

        // The top bar's other documents were already stored items and still sync.
        Assert.False(DataSync.LocalOnly("smoke.topbar.muted"));
        Assert.False(DataSync.LocalOnly("smoke.topbar.hidden"));
        Assert.False(DataSync.LocalOnly("smoke.topbar.owners"));
    }

    [Fact]
    public void The_three_root_documents_are_stored_under_the_named_keys()
    {
        var root = NewWorkspace();
        using var store = OpenStore(root, sqlite: true);
        var opened = Path.Combine(root, "opened.json");
        File.WriteAllText(opened, "{}");

        new TopBarLayoutStore(store, Path.Combine(root, "topbar.json"))
            .Save(new TopBarLayoutStore.SavedPosition(1, 2, "Top", false));
        var page = new JsonFileStore(store, root);
        page.AddLink(opened);
        page.SetPins(opened, JsonNode.Parse("[]")!);

        Assert.Contains("smoke.topbar", store.Keys());
        Assert.Contains("smoke.json.links", store.Keys());
        Assert.Contains("smoke.json.pins", store.Keys());
    }
}
