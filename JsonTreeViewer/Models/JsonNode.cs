using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JsonTreeViewer.Models;

/// <summary>
/// A single node in the JSON tree (object, array or leaf value).
/// </summary>
public sealed partial class JsonNode : ObservableObject
{
    public JsonNode(string name, string path, string typeLabel, string? value = null, bool isLeaf = false, int depth = 0)
    {
        Name = name;
        Path = path;
        TypeLabel = typeLabel;
        Value = value;
        IsLeaf = isLeaf;
        Depth = depth;
    }

    /// <summary>Property name, array index ("[0]") or "$" for the root.</summary>
    public string Name { get; }

    /// <summary>Full JSON path of this node, e.g. $.items[2].name.</summary>
    public string Path { get; }

    /// <summary>object, array, string, number, boolean or null.</summary>
    public string TypeLabel { get; }

    /// <summary>Raw text for leaf values; null for containers.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Display))]
    private string? _value;

    public bool IsLeaf { get; }

    /// <summary>True for objects and arrays (nodes that hold children).</summary>
    public bool IsContainer => !IsLeaf;

    /// <summary>Nesting level: the root is 0, its children 1, and so on.</summary>
    public int Depth { get; }

    public List<JsonNode> Children { get; } = new();

    /// <summary>Two-way bound to the TreeViewItem so the node can be selected from code.</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>Two-way bound to the TreeViewItem so ancestors can be expanded from code.</summary>
    [ObservableProperty]
    private bool _isExpanded = true;

    /// <summary>Compact text shown next to the node name in the tree.</summary>
    public string Display => IsLeaf
        ? Value ?? "null"
        : Children.Count == 0
            ? TypeLabel == "array" ? "[ ]" : "{ }"
            : TypeLabel == "array" ? $"[{Children.Count}]" : $"{{{Children.Count}}}";
}
