using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Smoke.Common;

public static class Xtensions
{
    public static string StringJoin(this IEnumerable<object> objs, string separator)
    {
        return string.Join(separator, objs);
    }

    public static string ToJson(this object obj, JsonSerializerOptions? options = null)
    {
        return JsonSerializer.Serialize(obj, options: options);
    }

    public static async Task<T?> FromJsonToObject<T>(this HttpResponseMessage obj, JsonSerializerOptions? options = null)
    {
        var j = await obj.Content.ReadAsStringAsync();
        return j.FromJson<T>(options);
    }

    public static T? FromJson<T>(this string json, JsonSerializerOptions? options = null)
    {
        return JsonSerializer.Deserialize<T>(json, options);
    }

    public static string[] SplitClean(this string str, params char[] chars)
    {
        return str.Split(chars, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static bool FileExist(this string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return File.Exists(path);
    }

    public static bool DirectoryExist(this string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return Directory.Exists(path);
    }
}
