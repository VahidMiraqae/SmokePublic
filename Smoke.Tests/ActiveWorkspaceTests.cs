using Smoke.Data;
using Smoke.Json;
using Smoke.Notes;
using Smoke.Services;
using Smoke.Shortcuts;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The stores built with their real constructors use the active workspace: its database, and its root for the files their
/// documents used to be. A store with a fixed folder, or one that assumes the Default workspace, fails here.
/// </summary>
public sealed class ActiveWorkspaceTests : IDisposable
{
    private readonly DataWorkspace _workspace = DataWorkspaces.Create("ws-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;

    public ActiveWorkspaceTests()
    {
        _root = DataWorkspaces.LocalRootFor(_workspace.Id);
        Directory.CreateDirectory(_root);
    }

    public void Dispose() => DataWorkspaces.Delete(_workspace.Id);

    [Fact]
    public void Real_constructors_read_the_old_files_of_the_active_workspace()
    {
        var opened = Path.Combine(_root, "opened.json");
        File.WriteAllText(Path.Combine(_root, "notes.json"), """[{"Id":"n1","Title":"from this workspace"}]""");
        File.WriteAllText(Path.Combine(_root, "shortcuts.json"), """[{"Id":"s1","Name":"here","Target":"x"}]""");
        File.WriteAllText(Path.Combine(_root, "json-links.json"), System.Text.Json.JsonSerializer.Serialize(new[] { opened }));
        File.WriteAllText(Path.Combine(_root, "topbar.json"), """{"Left":12,"Top":34}""");

        using var scope = DataWorkspaces.UseInTest(_workspace.Id);
        Assert.Equal("from this workspace", Assert.Single(new NotesStore().GetAll()).Title);
        Assert.Equal("here", Assert.Single(new ShortcutStore().GetAll()).Name);
        Assert.Equal(opened, Assert.Single(new JsonFileStore().GetLinks()));
        Assert.Equal(12, new TopBarLayoutStore().Load()?.Left);
    }

    [Fact]
    public void Real_constructors_write_into_the_active_workspace_only()
    {
        var title = "only here " + Guid.NewGuid().ToString("N");
        using (DataWorkspaces.UseInTest(_workspace.Id))
        {
            new NotesStore().Upsert(null, new Note { Title = title });
            new TopBarLayoutStore().Save(new TopBarLayoutStore.SavedPosition(1, 2));
            Assert.Equal(_root, AppDir.Root);
        }

        Assert.NotEqual(_root, AppDir.Root);
        Assert.DoesNotContain(new NotesStore().GetAll(), n => n.Title == title);
        using var store = KvStores.Open(_root);
        Assert.Contains(title, store.StoredText(RootDocuments.NotesKey));
        Assert.NotNull(store.StoredText(RootDocuments.TopBarKey));
    }
}
