using System.IO;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JsonTreeViewer.Models;

/// <summary>A saved reference to a JSON file the user opened, shown as a tab.</summary>
public sealed partial class FileLink : ObservableObject
{
    public FileLink(string path)
    {
        Path = path;
    }

    /// <summary>Absolute path to the file.</summary>
    public string Path { get; }

    /// <summary>File name shown on the tab.</summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>True for the tab whose file is currently displayed.</summary>
    [ObservableProperty]
    [property: JsonIgnore]
    private bool _isActive;
}
