using Smoke.Web;
using Xunit;

namespace Smoke.Tests;

/// <summary>Path-to-section mapping for LAN visitors. Uses the pure overload, so no saved settings are touched.</summary>
public sealed class LanAccessTests
{
    [Fact]
    public void Non_api_paths_are_always_allowed()
    {
        Assert.True(LanAccess.IsAllowed("/", []));
        Assert.True(LanAccess.IsAllowed("/assets/index.js", []));
        Assert.True(LanAccess.IsAllowed("/git", []));
    }

    [Fact]
    public void Api_prefix_needs_its_section_at_a_segment_boundary()
    {
        Assert.True(LanAccess.IsAllowed("/api/git/repo/1", ["git"]));
        Assert.False(LanAccess.IsAllowed("/api/git/repo/1", []));
        Assert.False(LanAccess.IsAllowed("/api/gitx", ["git"]));
        Assert.True(LanAccess.IsAllowed("/api/lan/allowed", []));
    }

    [Fact]
    public void Data_keys_follow_their_section()
    {
        Assert.True(LanAccess.IsAllowed("/api/data/smoke.http.saved", ["http"]));
        Assert.True(LanAccess.IsAllowed("/api/data/smoke.todos", ["todos"]));
        Assert.False(LanAccess.IsAllowed("/api/data/smoke.todos", ["usage"]));
        Assert.False(LanAccess.IsAllowed("/api/data/smoke.unknown", ["todos"]));
        Assert.False(LanAccess.IsAllowed("/api/data", ["todos"]));
    }

    [Fact]
    public void Running_a_shortcut_stays_behind_the_token_even_when_the_section_is_shared()
    {
        // The value comes from the caller, so a LAN visitor may read the list but not launch from it.
        Assert.True(LanAccess.IsAllowed("/api/shortcuts", ["shortcuts"]));
        Assert.False(LanAccess.IsAllowed("/api/shortcuts/abc/run", ["shortcuts"]));
        Assert.False(LanAccess.IsAllowed("/api/shortcuts/abc/run", LanAccess.Sections));
    }

    [Fact]
    public void Unmapped_api_paths_are_denied_even_when_everything_is_allowed()
    {
        var all = LanAccess.Sections;
        Assert.False(LanAccess.IsAllowed("/api/usage/report", all));
        Assert.False(LanAccess.IsAllowed("/api/lan", all));
        Assert.False(LanAccess.IsAllowed("/api/info", all));
    }
}
