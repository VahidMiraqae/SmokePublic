using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using Microsoft.Win32.SafeHandles;

namespace Smoke.Downloads;

/// <summary>What stops a download for good, in words for the user. Anything else is tried again first.</summary>
public sealed class DownloadException(string message) : Exception(message);

/// <summary>The limits of a transfer. A test makes them small.</summary>
public sealed record DownloadLimits
{
    /// <summary>Files downloading at the same time; the rest wait in the queue.</summary>
    public int Files { get; init; } = 3;

    /// <summary>Connections for one file.</summary>
    public int Segments { get; init; } = 6;

    /// <summary>A file is not cut into stretches smaller than this.</summary>
    public long SmallestSegment { get; init; } = 2 * 1024 * 1024;

    /// <summary>Tries in a row without a single new byte before a download fails.</summary>
    public int Tries { get; init; } = 5;

    /// <summary>The wait before the first new try; it doubles each time.</summary>
    public TimeSpan Wait { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>A connection that sends nothing for this long counts as broken.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How often the progress is stored.</summary>
    public TimeSpan SaveEvery { get; init; } = TimeSpan.FromSeconds(3);
}

/// <summary>
/// Fetches one file: asks the server what it can do, cuts the file into stretches when it can serve them, fetches those
/// side by side into the part file, and gives it its final name when every byte is in.
/// </summary>
internal sealed class DownloadTransfer(HttpClient http, DownloadLimits limits, Action save)
{
    public async Task RunAsync(Download item, CancellationToken stop)
    {
        await Retry(() => item.Received, () => PrepareAsync(item, stop), stop);

        using (var part = Open(item))
        {
            using var failed = CancellationTokenSource.CreateLinkedTokenSource(stop);
            var segments = item.Segments.Where(s => s.Length is null || s.Done < s.Length)
                .Select(s => StopOthers(Retry(() => s.Done, () => FetchAsync(item, s, part, failed.Token), failed.Token), failed)).ToList();
            var all = Task.WhenAll(segments);
            try
            {
                while (await Task.WhenAny(all, Task.Delay(limits.SaveEvery, CancellationToken.None)) != all) Save(part);
                await all;
            }
            catch when (!stop.IsCancellationRequested)
            {
                // The first segment that gave up stopped the others; its reason is the one to tell.
                throw segments.Select(t => t.Exception?.InnerException).FirstOrDefault(e => e is not null) ?? new DownloadException("The download stopped.");
            }
            finally { Save(part); }
        }

        Finish(item);
    }

    private static async Task StopOthers(Task segment, CancellationTokenSource others)
    {
        try { await segment; }
        catch { await others.CancelAsync(); throw; }
    }

    // The bytes first, then how many there are: a stored count must never promise bytes a power cut could take back.
    private void Save(SafeFileHandle part)
    {
        try { RandomAccess.FlushToDisk(part); }
        catch (IOException) { return; } // the writes report a disk that is gone; the last stored count stays true
        save();
    }

    /// <summary>Asks for the first byte only. The answer says whether stretches work, how large the file is and which version it is.</summary>
    private async Task PrepareAsync(Download item, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, item.Url);
        request.Headers.Range = new RangeHeaderValue(0, 0);
        using var response = await SendAsync(request, stop);
        var ranged = response.StatusCode == HttpStatusCode.PartialContent;
        // An empty file has no first byte to give.
        if (response.StatusCode != HttpStatusCode.RequestedRangeNotSatisfiable) Check(response);

        var total = ranged ? response.Content.Headers.ContentRange?.Length
            : response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable ? response.Content.Headers.ContentRange?.Length
            : response.Content.Headers.ContentLength;
        var version = VersionOf(response);
        // Without a mark of the version there is no telling whether the rest still belongs to what is already here.
        var resumable = ranged && total is not null && version.Length > 0;

        var same = item.Resumable && resumable && item.Total == total && item.Version == version;
        if (same && item.Segments.Count > 0 && File.Exists(item.PartPath)) return;

        DeletePart(item);
        item.Total = total;
        item.Version = version;
        item.Resumable = resumable;
        item.Segments = Cut(total, ranged && total is not null);
        if (!item.NameChosen) item.FileName = DownloadNames.From(response.RequestMessage?.RequestUri ?? new Uri(item.Url), response.Content.Headers.ContentDisposition);

        Directory.CreateDirectory(item.Folder);
        CheckSpace(item);
        item.PartPath = DownloadNames.Free(item.Folder, item.FileName + ".part", File.Exists);
        using (File.Open(item.PartPath, FileMode.CreateNew)) { }
        save();
    }

    private List<DownloadSegment> Cut(long? total, bool ranged)
    {
        if (total is not { } size) return [new DownloadSegment()];
        var count = ranged ? (int)Math.Clamp(size / Math.Max(1, limits.SmallestSegment), 1, limits.Segments) : 1;
        var each = size / count;
        return Enumerable.Range(0, count)
            .Select(i => new DownloadSegment { Start = i * each, Length = i == count - 1 ? size - i * each : each }).ToList();
    }

    private async Task FetchAsync(Download item, DownloadSegment segment, SafeFileHandle part, CancellationToken stop)
    {
        // Nothing left: the try before this one got the last byte and then lost the connection.
        if (segment.Length is { } all && segment.Done >= all) return;

        var whole = item.Segments.Count == 1 && !item.Resumable;
        if (whole) segment.Done = 0; // this server can only send the file from the start
        var from = segment.Start + segment.Done;

        using var request = new HttpRequestMessage(HttpMethod.Get, item.Url);
        if (!whole)
        {
            request.Headers.Range = new RangeHeaderValue(from, segment.Start + segment.Length - 1);
            if (item.Version.Length > 0) request.Headers.TryAddWithoutValidation("If-Range", item.Version);
        }
        using var response = await SendAsync(request, stop);
        Check(response);
        if (!whole)
        {
            // The whole file instead of the stretch, or a different one: it is not the file the other parts came from.
            var range = response.Content.Headers.ContentRange;
            if (response.StatusCode != HttpStatusCode.PartialContent || range?.From != from || range.Length != item.Total
                || (item.Version.Length > 0 && VersionOf(response) is { Length: > 0 } now && now != item.Version))
                throw new DownloadException("The file changed on the server while it was downloading. Resume to start over.");
        }

        await using var body = await response.Content.ReadAsStreamAsync(stop);
        var buffer = new byte[128 * 1024];
        while (segment.Length is null || segment.Done < segment.Length)
        {
            using var silence = CancellationTokenSource.CreateLinkedTokenSource(stop);
            silence.CancelAfter(limits.Silence);
            int read;
            try { read = await body.ReadAsync(buffer, silence.Token); }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new IOException("The server stopped sending."); }
            if (read == 0)
            {
                if (segment.Length is null) { segment.Length = segment.Done; return; }
                throw new IOException("The connection closed early.");
            }
            if (segment.Length is { } length) read = (int)Math.Min(read, length - segment.Done);
            // Not cancelled half-way: the count and the bytes move together.
            await RandomAccess.WriteAsync(part, buffer.AsMemory(0, read), segment.Start + segment.Done, CancellationToken.None);
            segment.Done += read;
        }
    }

    /// <summary>Tries again after a broken connection, for as long as every few tries bring something new.</summary>
    private async Task Retry(Func<long> progress, Func<Task> attempt, CancellationToken stop)
    {
        var failures = 0;
        while (true)
        {
            var before = progress();
            try { await attempt(); return; }
            catch (Exception ex) when (!stop.IsCancellationRequested && Passing(ex))
            {
                failures = progress() > before ? 1 : failures + 1;
                if (failures >= limits.Tries) throw;
                await Task.Delay(limits.Wait * Math.Pow(2, failures - 1), stop);
            }
        }
    }

    // A disk that is full or gone is an IOException too, but it carries a Windows error code of its own.
    private static bool Passing(Exception ex) => ex switch
    {
        DownloadException => false,
        HttpRequestException { StatusCode: { } code } => (int)code is 408 or 429 or >= 500,
        HttpRequestException => true,
        IOException io => io.HResult is not (unchecked((int)0x80070070) or unchecked((int)0x80070027) or unchecked((int)0x80070015) or unchecked((int)0x80070003)),
        _ => false,
    };

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(stop);
        silence.CancelAfter(limits.Silence);
        try { return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new IOException("The server did not answer."); }
    }

    private static void Check(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"The server answered {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd() + ".", null, response.StatusCode);
    }

    /// <summary>A strong ETag, else the modification time: the two marks If-Range accepts.</summary>
    private static string VersionOf(HttpResponseMessage response) =>
        response.Headers.ETag is { IsWeak: false } tag ? tag.ToString()
        : response.Content.Headers.LastModified is { } modified ? modified.ToUniversalTime().ToString("r") : string.Empty;

    private static SafeFileHandle Open(Download item) =>
        File.OpenHandle(item.PartPath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, FileOptions.Asynchronous);

    private static void CheckSpace(Download item)
    {
        if (item.Total is not { } total) return;
        long free;
        try { free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(item.Folder)) ?? item.Folder).AvailableFreeSpace; }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return; } // a network folder: the write will tell
        if (free < total) throw new DownloadException("There is not enough free space on that drive.");
    }

    private void Finish(Download item)
    {
        var size = new FileInfo(item.PartPath).Length;
        if (item.Segments.Any(s => s.Done != s.Length) || size != item.Received)
            throw new DownloadException("The downloaded file is not complete. Resume to try again.");

        MarkFromInternet(item.PartPath);
        while (true)
        {
            var target = DownloadNames.Free(item.Folder, item.FileName, File.Exists);
            try { File.Move(item.PartPath, target, overwrite: false); }
            catch (IOException) when (File.Exists(target) && File.Exists(item.PartPath)) { continue; } // taken in between
            item.FileName = Path.GetFileName(target);
            break;
        }
        item.PartPath = string.Empty;
        item.Total = size;
    }

    /// <summary>The mark browsers leave, so Windows checks a downloaded program before it runs. A drive without NTFS has no place for it.</summary>
    private static void MarkFromInternet(string path)
    {
        try { File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { }
    }

    public static void DeletePart(Download item)
    {
        if (item.PartPath.Length > 0) File.Delete(item.PartPath);
        item.PartPath = string.Empty;
        item.Segments = [];
    }
}
