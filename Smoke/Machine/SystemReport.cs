namespace Smoke.Machine;

/// <summary>
/// The report as text: one markdown table per section. This is what the System info page copies and what the
/// system_info MCP tool returns, so an AI reads the same thing the user can see and paste.
/// </summary>
public static class SystemReport
{
    public static string Markdown(Inventory inventory, string? sectionId = null)
    {
        var lines = new List<string>
        {
            "# Smoke system report",
            $"Generated {inventory.GeneratedAt.ToLocalTime():yyyy-MM-dd HH:mm} local time" +
                $" - {(sectionId is null ? $"{inventory.Sections.Count} sections" : $"section {sectionId}")}" +
                (inventory.Cached ? ", from the cached snapshot" : ", read from the machine"),
            string.Empty,
        };

        foreach (var section in inventory.Sections)
        {
            if (sectionId is not null && !string.Equals(section.Id, sectionId, StringComparison.OrdinalIgnoreCase)) continue;

            lines.Add($"## {section.Label}");
            switch (section)
            {
                case { Error: not null }:
                    lines.Add($"Could not be read: {section.Error}");
                    break;
                case { Rows.Count: 0 }:
                    lines.Add("(nothing reported)");
                    break;
                default:
                    lines.Add($"| {string.Join(" | ", section.Columns.Select(c => c.Label))} |");
                    lines.Add($"|{string.Join("|", section.Columns.Select(_ => " --- "))}|");
                    foreach (var row in section.Rows)
                        lines.Add($"| {string.Join(" | ", section.Columns.Select(c => Cell(row.TryGetValue(c.Key, out var value) ? value : null)))} |");
                    break;
            }

            lines.Add(string.Empty);
        }

        return string.Join("\n", lines).TrimEnd('\n') + "\n";
    }

    // A pipe or a line break inside a value would end the cell, so both are flattened.
    private static string Cell(string? value) =>
        string.IsNullOrEmpty(value) ? "-" : value.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
}