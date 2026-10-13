using System.Collections.Concurrent;

namespace Svm.Common;

public class MyCacher
{
    private string dirPath;

    public static MyCacher Instance { get; private set; } = new MyCacher();
    public MyCacher()
    {
        dirPath = Path.Combine(Environment.CurrentDirectory, "cache");
        dirPath.CreateDirectory();
    }

    public async Task<string> GetOrCreatePersist(string key, CacheRefreshFrequency freq, Func<Task<string>> func)
    {
        var filename = key.ToUrlSafeBase64();
        var path = Path.Combine(dirPath, filename);
        if (path.FileExist())
        {
            if (new FileInfo(path).CreationTimeUtc.Add(asdf(freq)) < DateTime.UtcNow)
            {
                try
                {
                    var result = await func();
                    path.DeleteIfExist();
                    result.WriteToFile(path);
                }
                catch
                {
                    var tempPath = path + Guid.NewGuid();
                    path.CopyFile(tempPath);
                    path.DeleteIfExist();
                    tempPath.RenameFile(path);
                }
            }
            return path.ReadAllText();
        }
        else
        {
            try
            {
                var result = await func();
                result.WriteToFile(path);
                return result;
            }
            catch
            {
                throw;
            }
        }
    }

    private TimeSpan asdf(CacheRefreshFrequency freq)
    {
        return freq switch
        {
            CacheRefreshFrequency.Minutely01 => TimeSpan.FromMinutes(1),
            CacheRefreshFrequency.Minutely05 => TimeSpan.FromMinutes(5),
            CacheRefreshFrequency.Minutely15 => TimeSpan.FromMinutes(15),
            CacheRefreshFrequency.Minutely30 => TimeSpan.FromMinutes(30),
            CacheRefreshFrequency.Hourly01 => TimeSpan.FromHours(1),
            CacheRefreshFrequency.Hourly03 => TimeSpan.FromHours(3),
            CacheRefreshFrequency.Hourly06 => TimeSpan.FromHours(6),
            CacheRefreshFrequency.Hourly12 => TimeSpan.FromHours(12),
            CacheRefreshFrequency.Daily01 => TimeSpan.FromDays(1),
            CacheRefreshFrequency.Daily02 => TimeSpan.FromDays(2),
            CacheRefreshFrequency.Daily04 => TimeSpan.FromDays(4),
            CacheRefreshFrequency.Daily07 => TimeSpan.FromDays(7),
            CacheRefreshFrequency.Daily14 => TimeSpan.FromDays(14),
            CacheRefreshFrequency.Monthly => TimeSpan.FromDays(30),
            _ => TimeSpan.FromSeconds(1)
        };
    }


    private static ConcurrentDictionary<string, object?> _cache = [];

    public static async Task<T?> GetOrCreate<T>(string path, TimeSpan maxAge, Func<Task<Stream>> func, Func<string, Task<T?>> f1)
        where T : class
    {
        if (path.FileExist())
        {
            if (new FileInfo(path).CreationTimeUtc.Add(maxAge) < DateTime.UtcNow)
            {
                try
                {
                    await MakeFile(path, func);
                    _cache[path] = await f1(path);
                }
                catch
                {
                    var tempPath = path + Guid.NewGuid();
                    path.CopyFile(tempPath);
                    path.DeleteIfExist();
                    tempPath.RenameFile(path);
                }
            }
            else
            {
                if (!_cache.ContainsKey(path))
                {
                    _cache[path] = await f1(path);
                }
            }
        }
        else
        {
            try
            {
                await MakeFile(path, func); // with multiple tries
                _cache[path] = await f1(path);
            }
            catch
            {
                throw new Exception($"File required!\r\n{path}");
            }
        }
        // return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return _cache.GetValueOrDefault(path) as T;
    }

    private static async Task MakeFile(string path, Func<Task<Stream>> func)
    {
        using var result = await func();
        using var h = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write);
        await result.CopyToAsync(h);
        await h.FlushAsync();
    }
}

public enum CacheRefreshFrequency
{
    Minutely01,
    Minutely05,
    Minutely15,
    Minutely30,
    Hourly01,
    Hourly03,
    Hourly06,
    Hourly12,
    Daily01,
    Daily02,
    Daily04,
    Daily07,
    Daily14,
    Monthly,
}
