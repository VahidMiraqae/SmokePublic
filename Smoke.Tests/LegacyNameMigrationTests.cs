using System.Text.Json;
using Smoke.Data;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>The old AShort names are renamed in whichever workspace is opened, not only in the Default one.</summary>
public sealed class LegacyNameMigrationTests : IDisposable
{
    private readonly DataWorkspace _workspace = DataWorkspaces.Create("ws-" + Guid.NewGuid().ToString("N"));
    private readonly DataWorkspaces.TestWorkspace _scope;

    public LegacyNameMigrationTests() => _scope = DataWorkspaces.UseInTest(_workspace.Id);

    public void Dispose()
    {
        _scope.Dispose();
        DataWorkspaces.Delete(_workspace.Id);
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public void Old_keys_of_another_workspace_are_renamed_with_their_text_and_tag_unchanged()
    {
        const string text = """[ {"id":"1",  "text":"kept as written"} ]""";
        KvStore.Update("ashort.todos", _ => text);
        var (_, tag) = KvStore.Get("ashort.todos");

        LegacyNameMigration.RenameStoredNames();

        Assert.Equal(text, KvStore.Shared.StoredText("smoke.todos"));
        Assert.Equal(tag, KvStore.Get("smoke.todos").Tag);
        Assert.DoesNotContain("ashort.todos", KvStore.Shared.Keys());
    }

    [Fact]
    public void A_new_name_that_already_holds_something_is_not_overwritten()
    {
        KvStore.Put("ashort.snippets", Json("""["old"]"""));
        KvStore.Put("smoke.snippets", Json("""["new"]"""));

        LegacyNameMigration.RenameStoredNames();
        LegacyNameMigration.RenameStoredNames();

        Assert.Equal("""["new"]""", KvStore.Shared.StoredText("smoke.snippets"));
        Assert.Equal("""["old"]""", KvStore.Shared.StoredText("ashort.snippets"));
    }

    [Fact]
    public void The_sync_sections_of_the_workspace_are_renamed_too()
    {
        KvStore.Put("sync", Json("""{"Sections":["notes","ashort.todos","smoke.todos"],"States":{"ashort.todos":{},"notes":{}}}"""));

        LegacyNameMigration.RenameStoredNames();

        var config = KvStore.Get("sync").Value;
        Assert.Equal(["notes", "smoke.todos"], config.GetProperty("Sections").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(["notes"], config.GetProperty("States").EnumerateObject().Select(s => s.Name));
    }
}
