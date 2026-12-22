using Smoke.Machine;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The report text is what the page copies and what the system_info MCP tool returns, so its shape is checked
/// here: one table per section, a value that would end a cell flattened, and a section that could not be read
/// reported as such instead of as an empty table.
/// </summary>
public class SystemReportTests
{
    private static Inventory Report(params InventorySection[] sections) =>
        new(new DateTime(2026, 12, 22, 9, 30, 0, DateTimeKind.Utc), false, sections);

    private static InventorySection Section(string id, params (string Key, string Value)[] cells) =>
        new(id, id, [new("key", "Key"), new("value", "Value")],
            cells.Select(c => new Dictionary<string, string> { ["key"] = c.Key, ["value"] = c.Value }).ToList(), 12, null);

    [Fact]
    public void Markdown_has_one_table_per_section()
    {
        var text = SystemReport.Markdown(Report(Section("overview", ("Operating system", "Windows 11 Pro"))));

        Assert.Contains("# Smoke system report", text);
        Assert.Contains("## overview", text);
        Assert.Contains("| Key | Value |", text);
        Assert.Contains("| Operating system | Windows 11 Pro |", text);
    }

    [Fact]
    public void Markdown_escapes_what_would_end_a_cell()
    {
        var text = SystemReport.Markdown(Report(Section("drivers", ("name", "a|b\nc"))));

        Assert.Contains(@"| a\|b c |", text);
        Assert.DoesNotContain("\n| a|b", text);
    }

    [Fact]
    public void Markdown_says_why_an_empty_section_is_empty()
    {
        var failed = new InventorySection("drivers", "Drivers", [new("name", "Name")], [], 30, "WMI refused the query.");
        var empty = new InventorySection("monitors", "Monitors", [new("name", "Name")], [], 4, null);

        var text = SystemReport.Markdown(Report(failed, empty));

        Assert.Contains("Could not be read: WMI refused the query.", text);
        Assert.Contains("(nothing reported)", text);
    }

    [Fact]
    public void Markdown_keeps_only_the_asked_section()
    {
        var text = SystemReport.Markdown(Report(Section("overview", ("a", "1")), Section("software", ("b", "2"))), "software");

        Assert.Contains("## software", text);
        Assert.DoesNotContain("## overview", text);
        Assert.Contains("section software", text);
    }

    [Fact]
    public void Markdown_shows_when_the_answer_came_from_the_snapshot()
    {
        var cached = Report(Section("overview", ("a", "1"))) with { Cached = true };

        Assert.Contains("cached snapshot", SystemReport.Markdown(cached));
    }
}