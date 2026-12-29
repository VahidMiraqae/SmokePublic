using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Smoke.Data;
using Smoke.Notes;
using Smoke.Shortcuts;
using Smoke.Storage;
using Smoke.Sync;
using Smoke.Web.Controllers;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The trash, the notification history and the vault are stored items of the workspace: the old files are read once, a
/// transfer carries them, and nothing hands them out as plain data or offers them to GitHub.
/// </summary>
public sealed class PrivateDocumentTests : IDisposable
{
    private readonly DataWorkspace _workspace = DataWorkspaces.Create("ws-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;

    public PrivateDocumentTests()
    {
        _root = DataWorkspaces.LocalRootFor(_workspace.Id);
        Directory.CreateDirectory(_root);
    }

    public void Dispose() => DataWorkspaces.Delete(_workspace.Id);

    [Fact]
    public void The_old_files_are_read_once_and_kept()
    {
        File.WriteAllText(Path.Combine(_root, "trash.json"), """[{"Id":"t1","Kind":"todo","Label":"old","Item":{"a":1}}]""");
        File.WriteAllText(Path.Combine(_root, "notifications.json"), """[{"Id":"n1","Title":"hello","Body":"there"}]""");
        File.WriteAllText(Path.Combine(_root, "vault.json"), """[{"Id":"v1","Name":"Mail","Username":"me","Protected":""}]""");

        using (DataWorkspaces.UseInTest(_workspace.Id))
        {
            Assert.Equal("old", Assert.Single(TrashStore.All()).Label);
            Assert.Equal("hello", Assert.Single(NotificationLog.All()).Title);
            Assert.Equal("me", VaultStore.RevealByName("mail")?.Username);
            TrashStore.Clear();
        }

        using (DataWorkspaces.UseInTest(_workspace.Id))
            Assert.Empty(TrashStore.All()); // the emptied trash is not filled again from the old file
        Assert.True(File.Exists(Path.Combine(_root, "trash.json")));
    }

    [Fact]
    public void A_deleted_secret_goes_through_the_trash_and_comes_back_readable()
    {
        using var scope = DataWorkspaces.UseInTest(_workspace.Id);
        VaultStore.Upsert(null, "Server", "admin", "", "", "s3cret");
        var id = KvStore.Get(RootDocuments.VaultKey).Value[0].GetProperty("Id").GetString()!;
        Assert.DoesNotContain("s3cret", KvStore.Shared.StoredText(RootDocuments.VaultKey));

        VaultStore.Remove(id);
        Assert.Null(VaultStore.RevealByName("Server"));

        var entry = Assert.Single(TrashStore.All());
        VaultStore.Restore(entry.Item.Deserialize<VaultEntry>()!);
        TrashStore.Remove(entry.Id);

        Assert.Equal("s3cret", VaultStore.Reveal(id));
        Assert.Empty(TrashStore.All());
    }

    [Fact]
    public void The_notification_history_is_capped_newest_first()
    {
        using var scope = DataWorkspaces.UseInTest(_workspace.Id);
        var many = Enumerable.Range(0, 300).Select(i => new NotificationEntry { Title = "old " + i });
        KvStore.Put(RootDocuments.NotificationsKey, JsonSerializer.SerializeToElement(many));

        NotificationLog.Add("newest", new string('x', 3000));

        var all = NotificationLog.All();
        Assert.Equal(300, all.Count);
        Assert.Equal("newest", all[0].Title);
        Assert.Equal(2000, all[0].Body.Length);
        Assert.Equal("old 298", all[^1].Title);
    }

    [Fact]
    public void Text_that_cannot_be_read_is_set_aside_before_a_save_replaces_it()
    {
        using var scope = DataWorkspaces.UseInTest(_workspace.Id);
        KvStore.Update(RootDocuments.TrashKey, _ => "[{half");

        Assert.Empty(TrashStore.All());
        TrashStore.Add("todo", "new", new { a = 1 });

        Assert.Equal("new", Assert.Single(TrashStore.All()).Label);
        Assert.Equal("[{half", File.ReadAllText(Assert.Single(Directory.GetFiles(_root, "smoke.trash.corrupt-*"))));
    }

    [Theory]
    [InlineData(RootDocuments.TrashKey)]
    [InlineData(RootDocuments.NotificationsKey)]
    [InlineData(RootDocuments.VaultKey)]
    [InlineData("Smoke.Vault")]
    public void Nothing_hands_them_out_as_plain_data_or_offers_them_to_github(string key)
    {
        using var scope = DataWorkspaces.UseInTest(_workspace.Id);
        var stored = JsonSerializer.SerializeToElement(new[] { new { Id = "x" } });
        KvStore.Put(key, stored);
        KvStore.Put("smoke.todos", stored);
        var controller = new DataController(new NotesStore(), new ShortcutStore())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        Assert.IsType<NotFoundObjectResult>(controller.GetOne(key));
        Assert.IsType<NotFoundObjectResult>(controller.Put(key, stored));
        var all = Assert.IsType<Dictionary<string, JsonElement>>(Assert.IsType<OkObjectResult>(controller.GetAll()).Value);
        Assert.Equal(["smoke.todos"], all.Keys);
        Assert.True(DataSync.LocalOnly(key));
        Assert.DoesNotContain(key, DataSync.AvailableSections());
    }

    [Fact]
    public void A_workspace_transfer_carries_the_vault_even_when_it_is_still_a_file()
    {
        var target = DataWorkspaces.Create("ws-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(Path.Combine(_root, "vault.json"), """[{"Id":"v1","Name":"Mail","Username":"me","Protected":""}]""");
            using var scope = DataWorkspaces.UseInTest(target.Id);

            Assert.Contains(WorkspaceTransfer.Items(_workspace.Id), i => i.Key == RootDocuments.VaultKey && i.InSource);
            Assert.Equal(1, WorkspaceTransfer.Transfer(_workspace.Id, [RootDocuments.VaultKey], move: false));
            Assert.Equal("me", VaultStore.RevealByName("Mail")?.Username);
        }
        finally { DataWorkspaces.Delete(target.Id); }
    }
}
