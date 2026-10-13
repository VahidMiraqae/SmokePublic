using CommunityToolkit.Mvvm.ComponentModel;

namespace JsonTreeViewer.Models;

/// <summary>A toggle for one JSON value type shown under the filter box.</summary>
public partial class TypeFilterItem : ObservableObject
{
    public TypeFilterItem(string typeLabel)
    {
        TypeLabel = typeLabel;
    }

    /// <summary>Matches <see cref="JsonLeaf.TypeLabel"/> / <see cref="JsonNode.TypeLabel"/>.</summary>
    public string TypeLabel { get; }

    [ObservableProperty]
    private bool _isSelected = true;
}
