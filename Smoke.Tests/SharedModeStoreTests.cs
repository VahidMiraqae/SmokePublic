using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Smoke.Notes;
using Smoke.Shortcuts;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The read-only flag of a shared copy is share state, not an edit: SetSharedMode writes it past the guards that stop
/// an edit, and those guards keep working afterwards. Each test builds a temporary workspace, as the other store tests
/// do, so the notes and shortcuts of the user are never touched.
/// </summary>
public sealed class SharedModeStoreTests : IDisposable
{
    private readonly List<string> _roots = new();

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var root in _roots)
            try { Directory.Delete(root, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // left behind, the test still passed
    }

    private (IKvStore store, string root) NewWorkspace()
    {
        var root = Path.Combine(Path.GetTempPath(), "smoke-shared-mode-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _roots.Add(root);
        return (KvStores.Open(root), root);
    }

    [Fact]
    public void A_shared_read_only_note_flips_when_the_sender_changes_its_mind_and_the_guard_still_throws()
    {
        var (kv, root) = NewWorkspace();
        using (kv)
        {
            var notes = new NotesStore(kv, root);
            var shared = notes.Upsert(null, new Note { Title = "milk", Body = "from Alice", ReadOnly = true, SharedSourceId = "n1" })!;
            Assert.True(shared.ReadOnly);
            Assert.Throws<InvalidOperationException>(() => notes.Upsert(shared.Id, new Note { Title = "mine now" }));
            Assert.Throws<InvalidOperationException>(() => notes.Delete(shared.Id));

            notes.SetSharedMode("n1", false);

            Assert.False(notes.GetAll().Single(n => n.Id == shared.Id).ReadOnly);
            // No longer a read-only copy, so an edit lands here as it would on any note.
            notes.Upsert(shared.Id, new Note { Title = "mine now" });
            Assert.Equal("mine now", notes.GetAll().Single(n => n.Id == shared.Id).Title);
        }
    }

    [Fact]
    public void An_empty_or_unknown_source_id_sweeps_no_notes()
    {
        var (kv, root) = NewWorkspace();
        using (kv)
        {
            var notes = new NotesStore(kv, root);
            var own = notes.Upsert(null, new Note { Title = "mine" })!;

            notes.SetSharedMode("", true);
            notes.SetSharedMode("nobody", true);

            Assert.False(notes.GetAll().Single(n => n.Id == own.Id).ReadOnly);
        }
    }

    [Fact]
    public void A_shared_read_only_shortcut_flips_and_the_guards_still_throw()
    {
        var (kv, root) = NewWorkspace();
        using (kv)
        {
            // AddShared is used for the machine's own shortcut too: it skips the target-exists check, so the test does
            // not depend on what is installed on this PC.
            var shortcuts = new ShortcutStore(kv, root);
            var shared = shortcuts.AddShared(new Shortcut { Name = "milk", Target = "notepad.exe", ReadOnly = true, SharedSourceId = "n1" });
            var own = shortcuts.AddShared(new Shortcut { Name = "mine", Target = "notepad.exe" });
            Assert.True(shared.ReadOnly);
            Assert.Throws<InvalidOperationException>(() => shortcuts.Update(shared.Id, new Shortcut { Name = "changed", Target = "notepad.exe" }));
            Assert.Throws<InvalidOperationException>(() => shortcuts.Remove(shared.Id));

            shortcuts.SetSharedMode("n1", false);

            Assert.False(shortcuts.GetAll().Single(s => s.Id == shared.Id).ReadOnly);
            // An empty id would match every shortcut this machine made itself, so it must sweep nothing.
            shortcuts.SetSharedMode("", true);
            shortcuts.SetSharedMode("nobody", true);
            Assert.False(shortcuts.GetAll().Single(s => s.Id == own.Id).ReadOnly);
        }
    }
}