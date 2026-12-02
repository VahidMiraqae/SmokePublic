using System.IO;
using System.Text.Json;
using Smoke.Models;

namespace Smoke.Services;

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

    private const int MaxAgeDays = 7;

    /// <summary>Best-effort removal of toast files older than <see cref="MaxAgeDays"/>.</summary>
    public static void Cleanup()
    {
        try
        {
            if (!System.IO.Directory.Exists(Directory)) return;
            var cutoff = DateTime.UtcNow.AddDays(-MaxAgeDays);
            foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*.json"))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file);
            }
        }
        catch { }
    }

    /// <param name="route">The Smoke UI page the toast opens when clicked.</param>
    public static string Save(string title, string body, string route = "/")
    {
        var messageId = Guid.NewGuid().ToString("N");
        System.IO.Directory.CreateDirectory(Directory);
        var record = new ToastMessageRecord
        {
            MessageId = messageId,
            Title = title,
            Body = body,
            Route = route
        };
        File.WriteAllText(Path.Combine(Directory, $"{messageId}.json"), JsonSerializer.Serialize(record));
        return messageId;
    }

    /// <summary>Ids are GUIDs in "N" format; anything else could escape the storage folder.</summary>
    public static bool IsValidId(string? messageId) =>
        Guid.TryParseExact(messageId, "N", out _);

    public static ToastMessageRecord? Load(string messageId)
    {
        if (!IsValidId(messageId)) return null;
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
