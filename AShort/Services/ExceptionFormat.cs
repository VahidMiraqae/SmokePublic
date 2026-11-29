namespace AShort.Services;

public static class ExceptionFormat
{
    /// <summary>Joins an exception and all its inner exceptions into one line.</summary>
    public static string Flatten(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (!string.IsNullOrWhiteSpace(e.Message)) parts.Add(e.Message.Trim());
        }
        return string.Join(" -> ", parts);
    }
}
