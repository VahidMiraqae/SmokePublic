namespace AShort.Services;

public enum TopBarLevel
{
    Info,
    Success,
    Warning,
    Alert
}

public sealed record TopBarItem(string Id, string Text, TopBarLevel Level, DateTime CreatedAt);

/// <summary>
/// In-memory list of messages shown on the always-on-top top bar.
/// Changed is raised on the calling thread; subscribers marshal to the UI thread.
/// </summary>
public static class TopBarStore
{
    private const int MaxItems = 50;
    private const int MaxTextLength = 200;

    private static readonly object Gate = new();
    private static readonly List<TopBarItem> Items = new();

    public static event Action? Changed;

    public static IReadOnlyList<TopBarItem> Snapshot()
    {
        lock (Gate) return Items.ToList();
    }

    public static TopBarItem Add(string text, TopBarLevel level)
    {
        var clean = text.Trim();
        if (clean.Length > MaxTextLength) clean = clean[..MaxTextLength];
        var item = new TopBarItem(Guid.NewGuid().ToString("N"), clean, level, DateTime.Now);
        lock (Gate)
        {
            Items.Add(item);
            if (Items.Count > MaxItems) Items.RemoveRange(0, Items.Count - MaxItems);
        }
        Changed?.Invoke();
        return item;
    }

    public static void Remove(string id)
    {
        bool removed;
        lock (Gate) removed = Items.RemoveAll(i => i.Id == id) > 0;
        if (removed) Changed?.Invoke();
    }

    public static void Clear()
    {
        lock (Gate) Items.Clear();
        Changed?.Invoke();
    }
}
