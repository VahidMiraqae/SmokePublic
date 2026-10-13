using System.Text.Json;

namespace Svm.Common.SvmJson;

public class JsonSection(int start)
{
    private string _originalValue;
    private string _value;
    private int lastIndex = 0;
    public string Name { get; set; }
    public int Start { get; set; } = start;

    /// <summary>Exclusive end offset of this section's text in the original source.</summary>
    public int End { get; set; }

    public JsonSection? Parent { get; set; }
    public JsonSectionType Type { get; set; }
    public string Before { get; set; }
    public bool IsQuoted { get; set; }

    /// <summary>True once <see cref="SetOriginal"/> has captured this section's raw text.</summary>
    public bool HasOriginal { get; private set; }

    /// <summary>True when the value was changed via <see cref="Value"/> and must be re-emitted.</summary>
    public bool IsEdited { get; private set; }

    public string OriginalValue { get => _originalValue; set { _originalValue = value; Process(value); } }

    /// <summary>
    /// Captures the raw source text for this section from <paramref name="source"/>,
    /// starting at <see cref="Start"/> up to (but not including) <paramref name="endExclusive"/>,
    /// and records <see cref="End"/> so this exact range can be spliced on save.
    /// </summary>
    public void SetOriginal(string source, int endExclusive)
    {
        End = endExclusive;
        OriginalValue = source.Substring(Start, endExclusive - Start);
        HasOriginal = true;
    }

    private void Process(string value)
    {
        IsQuoted = Type is JsonSectionType.Value && value.Length >= 2 && value[0] == '"' && value[^1] == '"';
        _value = IsQuoted ? Unescape(value) : value;
    }

    public string Value
    {
        get => _value;
        set
        {
            _value = value;
            IsEdited = true;
            // Escape when the section is a quoted string so emitted JSON stays
            // valid for values containing quotes, backslashes or control chars.
            _originalValue = IsQuoted ? JsonSerializer.Serialize(value) : value;
        }
    }

    /// <summary>Decodes a raw JSON string literal (including its quotes) to its value.</summary>
    internal static string Unescape(string raw)
    {
        try
        {
            return JsonSerializer.Deserialize<string>(raw) ?? raw;
        }
        catch (JsonException)
        {
            // Not a well-formed string literal; fall back to trimming one quote pair.
            return raw.Length >= 2 ? raw[1..^1] : raw;
        }
    }

    public string After { get; set; }
    private List<JsonSection> _children = [];
    public IReadOnlyList<JsonSection> Children => _children;

    /// <summary>Full JSON path, computed once when the section is added to its parent.</summary>
    public string FullName { get; set; } = string.Empty;

    public void Add(JsonSection item)
    {
        if (Type is JsonSectionType.Array && (item.Type is JsonSectionType.Object || item.Type is JsonSectionType.Value || item.Type is JsonSectionType.Array))
        {
            item.Name = $"[{lastIndex++}]";
        }
        else if (Type is JsonSectionType.Object && item.Type is JsonSectionType.Property)
        {
            item.Name = "." + PropertyName(item.OriginalValue);
        }

        // Cache the full path once instead of walking the parent chain on every access.
        item.FullName = string.Concat(FullName, item.Name);
        _children.Add(item);
    }

    /// <summary>Extracts the decoded key from a raw property section, e.g. "\"a:b\":" -&gt; "a:b".</summary>
    private static string PropertyName(string original)
    {
        var raw = original.TrimEnd();
        if (raw.EndsWith(':'))
        {
            raw = raw[..^1].TrimEnd();
        }

        if (raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"')
        {
            return Unescape(raw);
        }

        return raw;
    }
}
