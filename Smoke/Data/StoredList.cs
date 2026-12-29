using System.IO;
using System.Text.Json;
using Smoke.Storage;

namespace Smoke.Data;

/// <summary>
/// A list kept whole as one stored item of the workspace in use. Nothing is held in memory: every read is the stored
/// text and every change is one read-modify-write inside the store, so a failed save leaves the list as it was and an
/// item brought in from another workspace is seen at once.
/// </summary>
internal sealed class StoredList<T>(string key)
{
    public List<T> Read()
    {
        var (value, _) = KvStore.Get(key);
        try { return value.Deserialize<List<T>>() ?? []; }
        catch (JsonException) { return []; } // left as it is; the next change sets it aside first
    }

    public void Change(Action<List<T>> change) => KvStore.Update(key, stored =>
    {
        var list = Parse(stored);
        change(list);
        return JsonSerializer.Serialize(list);
    });

    private List<T> Parse(string? stored)
    {
        if (stored is null) return [];
        try { return JsonSerializer.Deserialize<List<T>>(stored) ?? []; }
        catch (JsonException)
        {
            // Saving over text that cannot be read would destroy the only copy of it.
            var aside = Path.Combine(AppDir.Root, $"{key}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss-fff}");
            JsonFile.WriteAtomic(aside, stored);
            return [];
        }
    }
}
