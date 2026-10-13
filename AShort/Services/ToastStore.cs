using System.IO;
using System.Text.Json;
using AShort.Models;

namespace AShort.Services;

/// <summary>
/// Persists full toast messages to disk so the details window can show them
/// after the toast is clicked. Uses the same location as the former ToastHelper
/// so existing messages remain readable.
/// </summary>
public static class ToastStore
{
    private static string Directory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AutomationService",
        "ToastMessages");

    public static string Save(string title, string body)
    {
        var messageId = Guid.NewGuid().ToString("N");
        System.IO.Directory.CreateDirectory(Directory);
        var record = new ToastMessageRecord
        {
            MessageId = messageId,
            Title = title,
            Body = body
        };
        File.WriteAllText(Path.Combine(Directory, $"{messageId}.json"), JsonSerializer.Serialize(record));
        return messageId;
    }

    public static ToastMessageRecord? Load(string messageId)
    {
        var path = Path.Combine(Directory, $"{messageId}.json");
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<ToastMessageRecord>(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }
}
