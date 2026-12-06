using Smoke.Sync;
using Xunit;

namespace Smoke.Tests;

/// <summary>The first link of a section on a PC must never overwrite a side that has data, except where the user chooses.</summary>
public sealed class SyncFirstLinkTests
{
    [Fact]
    public void Identical_texts_need_nothing()
    {
        Assert.Equal(FirstLinkAction.Nothing, DataSync.FirstLink("smoke.todos", "[1]", "[1]"));
    }

    [Fact]
    public void An_empty_GitHub_copy_never_erases_local_data()
    {
        Assert.Equal(FirstLinkAction.PushLocal, DataSync.FirstLink("smoke.todos", "{\"lists\":[1]}", "null"));
        Assert.Equal(FirstLinkAction.PushLocal, DataSync.FirstLink("smoke.todos", "{\"lists\":[1]}", " [] "));
    }

    [Fact]
    public void An_empty_local_copy_takes_GitHub()
    {
        Assert.Equal(FirstLinkAction.TakeGitHub, DataSync.FirstLink("smoke.todos", "null", "{\"lists\":[1]}"));
        Assert.Equal(FirstLinkAction.TakeGitHub, DataSync.FirstLink("notes", "[]", "[{\"id\":\"a\"}]"));
    }

    [Theory]
    [InlineData("notes")]
    [InlineData("shortcuts")]
    public void Notes_and_shortcuts_with_data_on_both_sides_are_merged_by_id(string section)
    {
        Assert.Equal(FirstLinkAction.Merge, DataSync.FirstLink(section, "[{\"id\":\"a\"}]", "[{\"id\":\"b\"}]"));
    }

    [Fact]
    public void Other_sections_with_data_on_both_sides_need_a_choice()
    {
        Assert.Equal(FirstLinkAction.Choose, DataSync.FirstLink("smoke.todos", "{\"lists\":[1]}", "{\"lists\":[2]}"));
    }
}
