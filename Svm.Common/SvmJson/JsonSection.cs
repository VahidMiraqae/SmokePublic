namespace Svm.Common.SvmJson;

public class JsonSection(int start)
{
    private string _originalValue = string.Empty;
    private string _value = string.Empty;
    private int lastIndex = 0;
    public string Name { get; set; } = string.Empty;
    public int Start { get; set; } = start;
    public JsonSection? Parent { get; set; }
    public JsonSectionType Type { get; set; }
    public string Before { get; set; } = string.Empty;
    public bool IsQuoted { get; set; }
    public string OriginalValue { get => _originalValue; set { _originalValue = value; Process(value); } }

    private void Process(string value)
    {
        IsQuoted = Type is JsonSectionType.Value && value.StartsWith('"') && value.EndsWith('"');
        _value = IsQuoted ? value.Trim('"') : value;
    }
    public string Value { get => _value; set { _value = value; _originalValue = IsQuoted ? $"\"{value}\"" : value; } }
    public string After { get; set; } = string.Empty;
    private List<JsonSection> _children = [];
    public IReadOnlyList<JsonSection> Children => _children;

    public string FullName => Parent?.FullName + Name;

    public void Add(JsonSection item)
    {
        if (Type is JsonSectionType.Array && (item.Type is JsonSectionType.Object || item.Type is JsonSectionType.Value || item.Type is JsonSectionType.Array))
        {
            item.Name = $"[{lastIndex++}]";
        }
        else if (Type is JsonSectionType.Object && item.Type is JsonSectionType.Property)
        {
            item.Name = "." + item.OriginalValue.Replace(":", "").Trim().Trim('"');
        }
        _children.Add(item);
    }
}
