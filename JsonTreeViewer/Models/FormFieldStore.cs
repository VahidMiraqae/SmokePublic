using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace JsonTreeViewer.Models;

/// <summary>Persisted state for one form field: its path plus its validation rule.</summary>
public sealed class FormFieldState
{
    public string Path { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public FormValidationType ValidationType { get; set; } = FormValidationType.Any;
    public string Min { get; set; } = string.Empty;
    public string Max { get; set; } = string.Empty;
    public string ListItems { get; set; } = string.Empty;
}

/// <summary>
/// Persists the form view's selected leaves (and their validation rules) per file
/// to a JSON file under the user's local application data folder so the selection
/// survives app restarts.
/// </summary>
public sealed class FormFieldStore
{
    private readonly string _storePath;

    public FormFieldStore()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JsonTreeViewer",
            "form-fields.json"))
    {
    }

    public FormFieldStore(string storePath)
    {
        _storePath = storePath;
    }

    /// <summary>Maps a file path to the list of fields shown in its form.</summary>
    public Dictionary<string, List<FormFieldState>> Load()
    {
        try
        {
            if (!File.Exists(_storePath))
            {
                return new Dictionary<string, List<FormFieldState>>(StringComparer.OrdinalIgnoreCase);
            }

            var json = File.ReadAllText(_storePath);
            return JsonSerializer.Deserialize<Dictionary<string, List<FormFieldState>>>(json)
                ?? new Dictionary<string, List<FormFieldState>>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            // A corrupt or unreadable store should never crash the app.
            return new Dictionary<string, List<FormFieldState>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Save(Dictionary<string, List<FormFieldState>> selections)
    {
        try
        {
            var directory = Path.GetDirectoryName(_storePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(selections, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_storePath, json);
        }
        catch
        {
            // Persistence failures are non-fatal.
        }
    }
}
