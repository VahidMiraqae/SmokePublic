using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Smoke.Data;
using Smoke.Notes;
using Smoke.Shortcuts;
using Smoke.Storage;
using Smoke.Web.Controllers;
using Xunit;

namespace Smoke.Tests;

/// <summary>What the export file carries, what it must never carry, and that an import adds to what is there.</summary>
public sealed class BackupFileTests : IDisposable
{
    private readonly DataWorkspace _from = DataWorkspaces.Create("ws-" + Guid.NewGuid().ToString("N"));
    private readonly DataWorkspace _to = DataWorkspaces.Create("ws-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        DataWorkspaces.Delete(_from.Id);
        DataWorkspaces.Delete(_to.Id);
    }

    private static DataController Controller() => new(new NotesStore(), new ShortcutStore())
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
    };

    private string Export()
    {
        using var scope = DataWorkspaces.UseInTest(_from.Id);
        KvStore.Put("smoke.todos", JsonSerializer.SerializeToElement(new[] { "todo" }));
        new NotesStore().Upsert(null, new Note { Title = "a note" });
        TrashStore.Add("todo", "deleted todo", new { text = "gone" });
        NotificationLog.Add("a notification", "body");
        VaultStore.Upsert("no-such-id", "Mail login", "someone", "", "", "s3cret");
        VaultStore.Upsert(null, "Old login", "someone-else", "", "", "0ld");
        var old = KvStore.Get(RootDocuments.VaultKey).Value.EnumerateArray().Single(e => e.GetProperty("Name").GetString() == "Old login");
        VaultStore.Remove(old.GetProperty("Id").GetString()!);
        return Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(Controller().Export()).FileContents);
    }

    [Fact]
    public void The_file_holds_the_trash_and_the_notifications_but_no_secret_live_or_deleted()
    {
        var text = Export();
        var file = JsonSerializer.Deserialize<BackupFile>(text)!;

        Assert.Equal("deleted todo", Assert.Single(file.Trash).Label);
        Assert.Equal("a notification", Assert.Single(file.Notifications).Title);
        Assert.Equal("a note", Assert.Single(file.Notes).Title);
        Assert.Equal(["smoke.todos"], file.Data.Keys);
        Assert.DoesNotContain("Mail login", text);
        Assert.DoesNotContain("someone-else", text);
    }

    [Fact]
    public void An_import_adds_the_missing_entries_once_and_ignores_secrets_and_private_keys()
    {
        var file = JsonSerializer.Deserialize<BackupFile>(Export())!;
        file.Trash.Add(new TrashEntry { Kind = "secret", Label = "planted" });
        file.Data[RootDocuments.VaultKey] = JsonSerializer.SerializeToElement(new[] { new { Id = "x", Name = "planted" } });

        using var scope = DataWorkspaces.UseInTest(_to.Id);
        TrashStore.Add("todo", "already here", new { });
        var controller = Controller();
        Assert.IsType<OkObjectResult>(controller.Import(file));
        Assert.IsType<OkObjectResult>(controller.Import(file));

        Assert.Equal(["already here", "deleted todo"], TrashStore.All().Select(e => e.Label).Order());
        Assert.Equal("gone", TrashStore.All().Single(e => e.Label == "deleted todo").Item.GetProperty("text").GetString());
        Assert.Single(NotificationLog.All());
        Assert.Empty(VaultStore.List());
    }

    [Fact]
    public void A_file_of_an_earlier_version_still_imports()
    {
        using var scope = DataWorkspaces.UseInTest(_to.Id);
        var file = JsonSerializer.Deserialize<BackupFile>("""{"Version":1,"Data":{"smoke.todos":[]},"Notes":[],"Shortcuts":[]}""")!;

        Assert.IsType<OkObjectResult>(Controller().Import(file));
        Assert.Equal("[]", KvStore.Shared.StoredText("smoke.todos"));
    }
}
