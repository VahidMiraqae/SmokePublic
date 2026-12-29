using Smoke.Data;
using Smoke.Hoster.Models;
using Smoke.Hoster.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The Hoster documents are written beside the live file and moved into place, so a write that is cut short leaves the
/// previous document whole. The cut is made by holding the temp file open: a store that writes in place would not notice.
/// </summary>
public sealed class HosterStoreTests
{
    private static string Dir => Path.Combine(DataWorkspaces.RoamingRoot, "Hoster");

    [Fact]
    public void Settings_survive_a_write_that_fails()
    {
        var store = new SettingsStore();
        store.Save(new AppSettings());
        KeepsItsFile("settings.json", () => store.Save(new AppSettings()));
    }

    [Fact]
    public void Hosts_survive_a_write_that_fails()
    {
        var store = new HostRegistry();
        store.Upsert(new HostRecord { Port = 6101 });
        KeepsItsFile("hosts.json", () => store.Upsert(new HostRecord { Port = 6102 }));
        Assert.Equal(6101, Assert.Single(store.GetAll()).Port);
    }

    [Fact]
    public void Port_notes_survive_a_write_that_fails()
    {
        var store = new PortMetadataStore();
        store.Upsert(new PortMetadata { Port = 6101 });
        KeepsItsFile("ports.json", () => store.Upsert(new PortMetadata { Port = 6102 }));
        Assert.Equal(6101, Assert.Single(store.GetAll()).Port);
    }

    private static void KeepsItsFile(string name, Action write)
    {
        var path = Path.Combine(Dir, name);
        var before = File.ReadAllText(path);
        using (new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            Assert.ThrowsAny<IOException>(write);
        Assert.Equal(before, File.ReadAllText(path));
    }
}
