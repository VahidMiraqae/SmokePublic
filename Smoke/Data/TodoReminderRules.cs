using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Smoke.Data;

/// <summary>Reminder rules for todos. No UI types here, so the rules can be checked on their own.</summary>
public static class TodoReminderRules
{
    public sealed record Due(string Id, string Text, string DueValue);

    /// <summary>Open todos whose reminder time has passed and that have not been announced yet.</summary>
    public static List<Due> Pick(JsonElement list, DateTime now) => Passed(list, now, announcedToo: false);

    /// <summary>Open todos whose reminder time has passed, whether or not they were announced.</summary>
    public static List<Due> Overdue(JsonElement list, DateTime now) => Passed(list, now, announcedToo: true);

    private static List<Due> Passed(JsonElement list, DateTime now, bool announcedToo)
    {
        var result = new List<Due>();
        if (list.ValueKind != JsonValueKind.Array) return result;
        foreach (var todo in list.EnumerateArray())
        {
            if (todo.ValueKind != JsonValueKind.Object) continue;
            if (IsTrue(todo, "done") || (!announcedToo && IsTrue(todo, "notified"))) continue;
            var id = Str(todo, "id");
            var due = Str(todo, "due");
            if (id is null || due is null) continue;
            if (!DateTime.TryParse(due, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) continue;
            if (at > now) continue;
            result.Add(new Due(id, Str(todo, "text") ?? string.Empty, due));
        }
        return result;
    }

    /// <summary>Sets notified on the announced todos. A todo changes only if it is still open and still has the due time that was announced.</summary>
    public static string MarkNotified(string json, IEnumerable<Due> announced)
    {
        var wanted = new Dictionary<string, string>();
        foreach (var a in announced) wanted[a.Id] = a.DueValue;
        if (JsonNode.Parse(json) is not JsonArray array) return json;
        foreach (var node in array)
        {
            if (node is not JsonObject todo) continue;
            var id = Str(todo, "id");
            if (id is null || !wanted.TryGetValue(id, out var due)) continue;
            if (Str(todo, "due") != due || IsTrue(todo, "done")) continue;
            todo["notified"] = JsonValue.Create(true);
        }
        return array.ToJsonString();
    }

    private static bool IsTrue(JsonElement todo, string name) =>
        todo.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Str(JsonElement todo, string name) =>
        todo.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsTrue(JsonObject todo, string name) =>
        todo[name] is JsonValue value && value.TryGetValue(out bool flag) && flag;

    private static string? Str(JsonObject todo, string name) =>
        todo[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
