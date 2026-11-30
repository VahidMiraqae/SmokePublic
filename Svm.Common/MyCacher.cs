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
            if (IsDue(path, asdf(freq)))
            {
                await RefreshOrKeep(path, async () =>
                {
                    var result = await func();
                    path.DeleteIfExist();
                    result.WriteToFile(path);
                });
            }
            return path.ReadAllText();
        }
        else
        {
            var result = await func();
            result.WriteToFile(path);
            return result;
        }
    }

    /// <summary>True when the file was created more than <paramref name="maxAge"/> ago.</summary>
    private static bool IsDue(string path, TimeSpan maxAge) =>
        new FileInfo(path).CreationTimeUtc.Add(maxAge) < DateTime.UtcNow;

    /// <summary>Runs a refresh. If it fails, the existing file is kept as it was.</summary>
    private static async Task RefreshOrKeep(string path, Func<Task> refresh)
    {
        try
        {
            await refresh();
        }
        catch
        {
            var tempPath = path + Guid.NewGuid();
            path.CopyFile(tempPath);
            path.DeleteIfExist();
            tempPath.RenameFile(path);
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
    private static DateTime _lastSweepUtc = DateTime.MinValue;
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Drops cached values whose file no longer exists. GetOrCreate never returns a cached value
    /// for a missing file (it regenerates it), so this does not change what callers see.
    /// Entries for expired but present files are kept: GetOrCreate returns them when a refresh fails.
    /// </summary>
    private static void SweepDeadEntries()
    {
        var now = DateTime.UtcNow;
        if (now - _lastSweepUtc < SweepInterval) return;
        _lastSweepUtc = now;
        foreach (var path in _cache.Keys)
        {
            if (!path.FileExist()) _cache.TryRemove(path, out _);
        }
    }

    public static async Task<T?> GetOrCreate<T>(string path, TimeSpan maxAge, Func<Task<Stream>> func, Func<string, Task<T?>> f1)
        where T : class
    {
        SweepDeadEntries();
        if (path.FileExist())
        {
            if (IsDue(path, maxAge))
            {
                await RefreshOrKeep(path, async () =>
                {
                    await MakeFile(path, func);
                    _cache[path] = await f1(path);
                });
            }
            else if (!_cache.ContainsKey(path))
            {
                _cache[path] = await f1(path);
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
