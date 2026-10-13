using System.Collections.Generic;

namespace JsonTreeViewer.Models;

/// <summary>
/// Helpers for walking a JSON path up and down one level at a time.
/// </summary>
public static class JsonPathHelper
{
    /// <summary>
    /// Returns the path followed by each of its ancestors, most specific first,
    /// ending at "$". For example "$.a.b[1].c" yields
    /// "$.a.b[1].c", "$.a.b[1]", "$.a.b", "$.a", "$".
    /// </summary>
    public static List<string> Ancestors(string path)
    {
        var result = new List<string>();

        var current = string.IsNullOrWhiteSpace(path) ? "$" : path.Trim();
        result.Add(current);

        while (current.Length > 1)
        {
            current = ParentOf(current);
            result.Add(current);
        }

        return result;
    }

    /// <summary>Drops the last segment of a JSON path.</summary>
    private static string ParentOf(string path)
    {
        if (path.Length <= 1)
        {
            return "$";
        }

        // Array index segment: $.items[2] -> $.items
        if (path.EndsWith("]"))
        {
            var bracket = path.LastIndexOf('[');
            if (bracket > 1)
            {
                return path[..bracket];
            }
        }

        // Named segment: $.a.b -> $.a
        var dot = path.LastIndexOf('.');
        if (dot > 1)
        {
            return path[..dot];
        }

        return "$";
    }
}
