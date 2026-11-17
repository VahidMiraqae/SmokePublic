using System.Collections.Concurrent;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Xml.Serialization;

namespace Svm.Common;

public static class Xtensions
{
    public static string GetRTProBackEndCandidateBranchName(string key, string summary)
    {
        var a = summary.Split([" ", "\\", "/", "-"], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        List<string> tokens = [key, .. a];
        return tokens.StringJoin("-");
    }

    public static string StringJoin(this IEnumerable<object> objs, string separator)
    {
        return string.Join(separator, objs);
    }

    public static object[] ItemJoin(this object[] objs, object seperator)
    {
        var res = new object[objs.Length * 2 - 1];
        for (int i = 0; i < res.Length; i++)
        {
            if (i % 2 == 0)
            {
                res[i] = objs[i / 2];
            }
            else
            {
                res[i] = seperator;
            }
        }
        return res;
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

    public static T? FromJsonCamelCase<T>(this string json, JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions();
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        return JsonSerializer.Deserialize<T>(json, options);
    }

    public static string ToJsonIndented(this object obj)
    {
        return obj.ToJson(JsonOption_Indented);
    }

    public static void WriteToFile(this string content, string path)
    {
        File.WriteAllText(path, content);
    }

    public static string ReadAllText(this string path)
    {
        return File.ReadAllText(path);
    }

    public static T? FromJsonFile<T>(this string path)
    {
        var content = path.GetContent();
        if (content is not null)
        {
            return JsonSerializer.Deserialize<T>(content);
        }
        return default;
    }

    public static string? GetContent(this string path)
    {
        if (path.FileExist())
        {
            return File.ReadAllText(path);
        }
        return null;
    }

    public static string[] SplitClean(this string str, params char[] chars)
    {
        return str.Split(chars, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static string[] SplitClean(this string str, params string[] strings)
    {
        return str.Split(strings, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static bool FileExist(this string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return File.Exists(path);
    }

    public static void CreateDirectory(this string? dirPath)
    {
        if (dirPath.NullIfNoValue() is not null)
        {
            Directory.CreateDirectory(dirPath!);
        }
    }

    public static void DeleteIfExist(this string path)
    {
        if (path.FileExist())
        {
            File.Delete(path);
        }
    }

    public static void CopyFile(this string source, string destination)
    {
        File.Copy(source, destination);
    }

    public static void RenameFile(this string source, string destination)
    {
        File.Move(source, destination);
    }


    public static bool DirectoryExist(this string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return Directory.Exists(path);
    }

    public static JsonSerializerOptions JsonOption_Indented = new JsonSerializerOptions() { WriteIndented = true };

    public static string AddToUrl(this string baseUrl, string toAdd)
    {
        return $"{baseUrl}/{toAdd}";
    }

    public static StringContent ToFormUrlencodedContent(this string content)
    {
        return new StringContent(content, Encoding.UTF8, MediaTypeNames.Application.FormUrlEncoded);
    }

    public static T? DeserializeXmlFromFile<T>(this string filePath)
    {
        try
        {
            XmlSerializer serializer = new XmlSerializer(typeof(T));
            using FileStream stream = new FileStream(filePath, FileMode.Open);
            return (T?)serializer.Deserialize(stream);
        }
        catch (Exception)
        {
            return default;
        }
    }

    public static T? DeserializeXmlFromString<T>(this string content)
    {
        try
        {
            XmlSerializer serializer = new XmlSerializer(typeof(T));
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
            return (T?)serializer.Deserialize(stream);
        }
        catch (Exception)
        {
            return default;
        }
    }

    public static async Task<T?> Retry<T>(this Func<Task<T>> task, int retry, int delayMilliseconds)
    {
        int i = 0;
        for (i = 0; i < retry; i++)
        {
            try
            {
                return await task();
            }
            catch (TaskCanceledException ex1)
            {
                if (!ex1.Message.StartsWith("The request was canceled due to the configured HttpClient"))
                {
                    throw;
                }
            }
            catch (Exception)
            {
                if (i + 1 == retry)
                {
                    throw;
                }
            }
        }
        return default;
    }

    public static string ToUrlSafeBase64(this byte[] bytes)
    {
        string base64 = Convert.ToBase64String(bytes);
        // Replace unsafe characters
        return base64
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public static byte[] FromUrlSafeBase64(this string urlSafeBase64)
    {
        string base64 = urlSafeBase64
            .Replace('-', '+')
            .Replace('_', '/');

        // Add padding back if needed
        switch (base64.Length % 4)
        {
            case 2: base64 += "=="; break;
            case 3: base64 += "="; break;
        }

        return Convert.FromBase64String(base64);
    }

    public static string ToUrlSafeBase64(this string value)
    {
        return Encoding.UTF8.GetBytes(value).ToUrlSafeBase64();
    }

    public static int Count(this System.Collections.IEnumerable items)
    {
        var count = 0;
        foreach (var item in items)
        {
            count++;
        }
        return count;
    }

    public static List<T> AsList<T>(this object items)
    {
        return (items as System.Collections.IEnumerable)?.Cast<T>().ToList() ?? [];
    }

    public static void ForEach<T>(this object items, Action<T> action)
    {
        foreach (var item in items.AsList<T>())
        {
            action(item);
        }
    }

    public static void ForEach<T>(this IEnumerable<T> items, Action<T> action)
    {
        foreach (var item in items)
        {
            action(item);
        }
    }


    public static string? ToCamelCase(this string? value)
    {
        if (value is null)
        {
            return value;
        }
        return $"{char.ToLowerInvariant(value.First())}{value[1..]}";
    }

    public static bool EqualsIc(this string value1, string value2)
    {
        return value1.Equals(value2, StringComparison.OrdinalIgnoreCase);
    }

    public static bool StartsWithIc(this string value1, string value2)
    {
        return value1.StartsWith(value2, StringComparison.OrdinalIgnoreCase);
    }

    public static string? NullIfNoValue(this string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }
        return input;
    }

    public static string Combine(this string pathBase, params string[] paths)
    {
        return Path.Combine([pathBase, .. paths]);
    }

    public static void EnsureFileExists(this string filePath)
    {
        if (!filePath.FileExist())
        {
            throw new FileNotFoundException(filePath);
        }
    }

    public static void EnsureDirectoryExists(this string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        directory.CreateDirectory();
    }

    public static async Task<List<T>> ForEachParallel<T, T1>(this IEnumerable<T1> source, Func<T1, CancellationToken, Task<T?>> bbbb)
    {
        var counter = 0;
        var m = source.Select(a => new { Order = counter++, Obj = a }).ToList();
        var j = new ConcurrentBag<A<T?>>();
        await Parallel.ForEachAsync(m, async (a, ct) => j.Add(new A<T?>(a.Order, await bbbb(a.Obj, ct))));
        return j.Where(a => a.Result is not null).OrderBy(a => a!.Order).Select(a => a.Result).ToList()!;

    }

    record A<T>(int Order, T Result);

    public static string[] GetDirectories(this string path, string searchPattern, SearchOption searchOption)
    {
        return Directory.GetDirectories(path, searchPattern, searchOption);
    }

    public static List<TSource> AllThat<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
    {
        return source.Where(predicate).ToList();
    }
}
