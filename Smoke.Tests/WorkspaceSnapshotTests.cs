using Smoke.Data;
using Smoke.Services;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>Every workspace gets copies of its own, and one that is not in use only when it changed.</summary>
public sealed class WorkspaceSnapshotTests : IDisposable
{
    private readonly DataWorkspace _workspace = DataWorkspaces.Create("ws-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly string _copies;

    public WorkspaceSnapshotTests()
    {
        _root = DataWorkspaces.LocalRootFor(_workspace.Id);
        _copies = Snapshot.FolderFor(DataWorkspaces.LocalBasePath, _workspace.Id);
        Directory.CreateDirectory(_root);
        using var store = KvStores.Open(_root);
        store.Update("smoke.todos", _ => "[1]");
    }

    public void Dispose() => DataWorkspaces.Delete(_workspace.Id);

    // Moves the workspace's files, and the record of its last copy, into the past.
    private void Age(TimeSpan copy)
    {
        foreach (var file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-10));
        File.WriteAllText(Snapshot.MarkerPath(_copies), $$"""{"takenAtUtc":"{{DateTime.UtcNow - copy:O}}"}""");
    }

    [Fact]
    public void A_workspace_that_is_not_in_use_is_copied_into_its_own_folder()
    {
        Assert.NotEqual(_workspace.Id, DataWorkspaces.ActiveId);
        Assert.Contains(_workspace.Id, WorkspaceSnapshot.Workspaces());
        Assert.Contains(DataWorkspaces.DefaultId, WorkspaceSnapshot.Workspaces());
        Assert.True(WorkspaceSnapshot.Due(_workspace.Id));

        WorkspaceSnapshot.Take(_workspace.Id, CancellationToken.None);

        var copy = Assert.Single(Snapshot.Copies(_copies));
        using var stored = new KvSqliteStore(Path.Combine(copy.Folder, "local", "smoke.db"));
        Assert.Equal("[1]", stored.StoredText("smoke.todos"));
        Assert.False(WorkspaceSnapshot.Due(_workspace.Id));
    }

    [Fact]
    public void An_unused_workspace_is_copied_again_only_after_a_change()
    {
        WorkspaceSnapshot.Take(_workspace.Id, CancellationToken.None);
        Age(TimeSpan.FromDays(2));
        Assert.False(WorkspaceSnapshot.Due(_workspace.Id));

        File.WriteAllText(Path.Combine(_root, "new.json"), "{}");
        File.SetLastWriteTimeUtc(Path.Combine(_root, "new.json"), DateTime.UtcNow.AddMinutes(1));
        Assert.True(WorkspaceSnapshot.Due(_workspace.Id));
    }

    [Fact]
    public void The_workspace_in_use_is_copied_every_day_whether_it_changed_or_not()
    {
        WorkspaceSnapshot.Take(_workspace.Id, CancellationToken.None);
        Age(TimeSpan.FromDays(2));

        using var scope = DataWorkspaces.UseInTest(_workspace.Id);
        Assert.True(WorkspaceSnapshot.Due(_workspace.Id));
        Assert.Equal(_workspace.Id, WorkspaceSnapshot.Workspaces()[0]);
    }

    [Fact]
    public void Reading_a_database_is_not_a_change()
    {
        WorkspaceSnapshot.Take(_workspace.Id, CancellationToken.None);
        Age(TimeSpan.FromDays(2));
        File.WriteAllText(Path.Combine(_root, "smoke.db-shm"), "x");
        File.WriteAllText(Path.Combine(_root, "smoke.db-wal"), "");

        Assert.False(WorkspaceSnapshot.Due(_workspace.Id));
    }
}
