using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Smoke.Json;
using Smoke.Notes;
using Smoke.Shortcuts;
using Smoke.Services;
using Smoke.Storage;
using Smoke.Sync;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The documents that used to be loose JSON files in the workspace root - the top bar's place on the screen, the JSON
/// page's list of opened files and its form pins, the notes and the shortcuts - are stored items now. Each test builds a
/// temporary workspace: a key/value store in its data folder, and for the import tests an old file beside it in the root.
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

    /// <summary>Two workspaces on one PC: the old file belongs to the workspace it sits in, so a workspace that never
    /// had one is not seeded from another's, and the memory that the import happened is kept in the workspace that read
    /// it. A shared path here would also mark the other workspace's import as done, losing its bar position for good.</summary>
    [Fact]
    public void One_workspaces_old_top_bar_file_is_never_read_into_another_workspace()
    {
        var home = NewWorkspace();
        var work = NewWorkspace();
        File.WriteAllText(Path.Combine(home, "topbar.json"), """{"Left":10,"Top":20,"Edge":"Left","Vertical":true}""");

        // Work's own file does not exist, so Work starts with no saved place rather than Home's.
        using (var store = OpenStore(work, sqlite: true))
            Assert.Null(new TopBarLayoutStore(store, Path.Combine(work, "topbar.json")).Load());

        // Home's import is still waiting: Work's start did not mark it as handled.
        using (var store = OpenStore(home, sqlite: true))
        {
            var saved = new TopBarLayoutStore(store, Path.Combine(home, "topbar.json")).Load();
            Assert.NotNull(saved);
            Assert.Equal(10, saved!.Left);
            Assert.Equal("Left", saved.Edge);
        }
    }

    // --- the notes and the shortcuts ---

    [Theory][InlineData(true)][InlineData(false)]
    public void A_note_a_shortcut_and_a_folder_written_once_are_read_back_by_a_new_instance(bool sqlite)
    {
        var root = NewWorkspace();

        using (var store = OpenStore(root, sqlite))
        {
            new NotesStore(store, root).Upsert(null, new Note { Title = "kept", Body = "body" });

            var shortcuts = new ShortcutStore(store, root);
            shortcuts.AddFolder("Tools");
            shortcuts.Add(new Shortcut { Name = "Calc", Kind = "command", Target = "calc" });
        }

        using (var store = OpenStore(root, sqlite))
        {
            var note = Assert.Single(new NotesStore(store, root).GetAll());
            Assert.Equal("kept", note.Title);
            Assert.Equal("body", note.Body);

            var later = new ShortcutStore(store, root);
            Assert.Equal("Calc", Assert.Single(later.GetAll()).Name);
            Assert.Contains("Tools", later.GetFolders());
        }
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void Notes_and_shortcuts_read_the_five_old_root_files_once_and_leave_them_alone(bool sqlite)
    {
        var root = NewWorkspace();
        var notesFile = Path.Combine(root, "notes.json");
        var notesDeletedFile = Path.Combine(root, "notes-deleted.json");
        var shortcutsFile = Path.Combine(root, "shortcuts.json");
        var foldersFile = Path.Combine(root, "shortcut-folders.json");
        var shortcutsDeletedFile = Path.Combine(root, "shortcuts-deleted.json");

        File.WriteAllText(notesFile, """[{"Id":"n1","Title":"from the file","Body":"b","Pinned":true,"Images":["data:x"],"UpdatedUtc":"2026-01-01T00:00:00Z"}]""");
        File.WriteAllText(notesDeletedFile, """[{"Id":"n0","Utc":"2026-01-01T00:00:00Z"}]""");
        File.WriteAllText(shortcutsFile, """[{"Id":"s1","Name":"From the file","Kind":"command","Target":"calc","Args":"","Color":"","Folder":"Old","UpdatedUtc":"2026-01-01T00:00:00Z"}]""");
        File.WriteAllText(foldersFile, """["Old"]""");
        File.WriteAllText(shortcutsDeletedFile, """[{"Id":"s0","Utc":"2026-01-01T00:00:00Z"}]""");

        using (var store = OpenStore(root, sqlite))
        {
            var notes = new NotesStore(store, root);
            Assert.Equal("from the file", Assert.Single(notes.GetAll()).Title);
            Assert.Equal("n0", Assert.Single(notes.Snapshot().Deleted).Id);

            var shortcuts = new ShortcutStore(store, root);
            Assert.Equal("From the file", Assert.Single(shortcuts.GetAll()).Name);
            Assert.Contains("Old", shortcuts.GetFolders());
            Assert.Equal("s0", Assert.Single(shortcuts.Snapshot().Deleted).Id);
        }

        // The old files are the rollback: the store is what the next instance reads even when a file says something
        // else, so an import never happens twice.
        File.WriteAllText(notesFile, """[{"Id":"n2","Title":"newer in the file"}]""");
        File.WriteAllText(notesDeletedFile, """[{"Id":"n9","Utc":"2026-01-01T00:00:00Z"}]""");
        File.WriteAllText(shortcutsFile, """[{"Id":"s2","Name":"Newer in the file","Kind":"command","Target":"calc"}]""");
        File.WriteAllText(foldersFile, """["Newer"]""");
        File.WriteAllText(shortcutsDeletedFile, """[{"Id":"s9","Utc":"2026-01-01T00:00:00Z"}]""");

        using (var store = OpenStore(root, sqlite))
        {
            var notes = new NotesStore(store, root);
            Assert.Equal("from the file", Assert.Single(notes.GetAll()).Title);
            Assert.Equal("n0", Assert.Single(notes.Snapshot().Deleted).Id);

            var shortcuts = new ShortcutStore(store, root);
            Assert.Equal("From the file", Assert.Single(shortcuts.GetAll()).Name);
            Assert.Contains("Old", shortcuts.GetFolders());
            Assert.Equal("s0", Assert.Single(shortcuts.Snapshot().Deleted).Id);
        }

        // Still on disk, and holding what the test wrote: the store never writes them again.
        foreach (var file in new[] { notesFile, notesDeletedFile, shortcutsFile, foldersFile, shortcutsDeletedFile })
            Assert.True(File.Exists(file));
        Assert.Contains("newer in the file", File.ReadAllText(notesFile));
        Assert.Contains("Newer", File.ReadAllText(foldersFile));
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void Notes_and_shortcuts_with_nothing_stored_and_no_old_file_give_the_empty_defaults(bool sqlite)
    {
        var root = NewWorkspace();

        using var store = OpenStore(root, sqlite);

        var notes = new NotesStore(store, root);
        Assert.Empty(notes.GetAll());
        Assert.Empty(notes.Snapshot().Items);
        Assert.Empty(notes.Snapshot().Deleted);
        Assert.Null(notes.Find("nope"));
        Assert.False(notes.Delete("nope"));

        var shortcuts = new ShortcutStore(store, root);
        Assert.Empty(shortcuts.GetAll());
        Assert.Empty(shortcuts.GetFolders());
        Assert.Empty(shortcuts.Snapshot().Deleted);
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void An_old_root_file_that_cannot_be_parsed_reads_as_empty_and_the_key_can_be_written_again(bool sqlite)
    {
        var root = NewWorkspace();
        File.WriteAllText(Path.Combine(root, "notes.json"), "{ this is not json ]");
        File.WriteAllText(Path.Combine(root, "shortcuts.json"), "[ oops");

        using var store = OpenStore(root, sqlite);

        var notes = new NotesStore(store, root);
        Assert.Empty(notes.GetAll());
        notes.Upsert(null, new Note { Title = "written after" });
        Assert.Equal("written after", Assert.Single(new NotesStore(store, root).GetAll()).Title);

        var shortcuts = new ShortcutStore(store, root);
        Assert.Empty(shortcuts.GetAll());
        shortcuts.Add(new Shortcut { Name = "written after", Kind = "command", Target = "calc" });
        Assert.Equal("written after", Assert.Single(new ShortcutStore(store, root).GetAll()).Name);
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

    /// <summary>
    /// The text GitHub holds for the notes and shortcuts sections, and the SHA256 Smoke records for it, come from the
    /// store objects (what <c>DataSync.Export</c> serializes), never from the stored keys. If that shape ever changes,
    /// every PC's recorded hash stops matching and each one pushes its own copy over the others, so this test pins the
    /// shape down: it must still start with {"Items" and still read back through the sync's own parser.
    /// </summary>
    // --- what the transfer page sees in another workspace ---

    /// <summary>
    /// Moving an item to another workspace deletes it from the source. The old file is still lying there as the rollback,
    /// so without remembering that the document was already handled, the next start of the source workspace would read
    /// that file again and the notes would be in both workspaces.
    /// </summary>
    [Theory][InlineData(true)][InlineData(false)]
    public void A_moved_document_does_not_come_back_from_the_file_it_left_behind(bool sqlite)
    {
        var root = NewWorkspace();
        File.WriteAllText(Path.Combine(root, "notes.json"), """[{"Id":"n1","Title":"from the file"}]""");

        using (var store = OpenStore(root, sqlite))
        {
            Assert.Equal("from the file", Assert.Single(new NotesStore(store, root).GetAll()).Title);
            store.Remove("notes"); // this is what a move does to the source workspace
        }

        using (var store = OpenStore(root, sqlite))
        {
            var notes = new NotesStore(store, root);
            Assert.Empty(notes.GetAll());
            Assert.Empty(store.Keys());
        }
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void Documents_still_only_as_files_are_counted_and_then_imported_once(bool sqlite)
    {
        var root = NewWorkspace();
        File.WriteAllText(Path.Combine(root, "notes.json"), """[{"Id":"n1","Title":"from the file"}]""");
        File.WriteAllText(Path.Combine(root, "shortcut-folders.json"), """["Old"]""");

        // A listing of a workspace must see them without changing anything: the transfer page reads another workspace.
        var pending = RootDocuments.Pending(root);
        Assert.Equal(2, pending.Count);
        Assert.Contains(pending, p => p.Key == "notes" && p.Bytes > 0);
        Assert.Contains(pending, p => p.Key == "shortcuts.folders");

        using (var peek = OpenStore(root, sqlite)) Assert.Empty(peek.Keys());

        using var store = OpenStore(root, sqlite);
        RootDocuments.ImportAll(store, root);
        Assert.Contains("notes", store.Keys());
        Assert.Contains("shortcuts.folders", store.Keys());
        Assert.Empty(RootDocuments.Pending(root));
    }

    /// <summary>
    /// The two lists are not the same thing, and the transfer page uses the narrower one: the deletions and folder names
    /// behind the notes and shortcuts are hidden from the sync because the sync sends them inside the notes and
    /// shortcuts sections, but a workspace transfer has to carry them or the target loses its deletion history.
    /// </summary>
    [Fact]
    public void The_keys_behind_notes_and_shortcuts_sync_as_part_of_their_section_but_transfer_on_their_own()
    {
        foreach (var key in new[] { "notes.deleted", "shortcuts.folders", "shortcuts.deleted" })
        {
            Assert.True(DataSync.LocalOnly(key));
            Assert.False(DataSync.MachineLocal(key));
        }

        foreach (var key in new[] { "smoke.topbar", "smoke.json.pins", "smoke.json.links", "smoke.gallery.settings" })
        {
            Assert.True(DataSync.LocalOnly(key));
            Assert.True(DataSync.MachineLocal(key));
        }

        Assert.False(DataSync.LocalOnly("notes"));
        Assert.False(DataSync.LocalOnly("smoke.smtp.profiles"));
    }

    [Fact]
    public void The_notes_and_shortcuts_section_text_keeps_the_shape_its_hash_is_taken_from()
    {
        var root = NewWorkspace();
        using var store = OpenStore(root, sqlite: true);

        var notes = new NotesStore(store, root);
        var kept = notes.Upsert(null, new Note { Title = "kept", Body = "b" })!;
        var gone = notes.Upsert(null, new Note { Title = "deleted" })!;
        notes.Delete(gone.Id);

        var shortcuts = new ShortcutStore(store, root);
        shortcuts.Add(new Shortcut { Name = "Calc", Kind = "command", Target = "calc" });
        shortcuts.AddFolder("Tools");

        var notesText = JsonSerializer.Serialize(notes.Snapshot());
        var shortcutsText = JsonSerializer.Serialize(shortcuts.Snapshot());

        Assert.StartsWith("""{"Items":""", notesText);
        Assert.StartsWith("""{"Items":""", shortcutsText);

        var parsedNotes = SyncMerge.Parse<Note>(notesText);
        Assert.Equal("kept", Assert.Single(parsedNotes.Items).Title);
        Assert.Equal(gone.Id, Assert.Single(parsedNotes.Deleted).Id);

        var parsedShortcuts = SyncMerge.Parse<Shortcut>(shortcutsText);
        Assert.Equal("Calc", Assert.Single(parsedShortcuts.Items).Name);
        Assert.Empty(parsedShortcuts.Deleted);

        // And the five keys themselves hold exactly what the files used to hold: a bare JSON array, not the sync shape.
        foreach (var key in new[] { "notes", "notes.deleted", "shortcuts", "shortcuts.folders", "shortcuts.deleted" })
        {
            Assert.Equal(JsonValueKind.Array, store.Get(key).Value.ValueKind);
            Assert.DoesNotContain("\"Items\"", store.Get(key).Value.GetRawText());
        }
        Assert.Equal(kept.Id, Assert.Single(JsonSerializer.Deserialize<List<Note>>(store.Get("notes").Value.GetRawText())!).Id);
    }
}
