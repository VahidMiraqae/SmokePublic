using System.IO;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Smoke.Storage;

namespace Smoke.Downloads;

/// <summary>A download as the page sees it: never the server's version mark or how the file is cut up.</summary>
public sealed record DownloadView(string Id, string Url, string Folder, string FileName, DownloadState State, string Error,
    long? Total, long Received, bool Resumable, int Connections, DateTime AddedUtc, DateTime? CompletedUtc);

/// <summary>
/// The downloads list and its queue: a few files at a time, oldest first. The list is one stored document of the
/// workspace, written on every change and every few seconds while something downloads, so closing Smoke - or losing
/// power - costs at most the last seconds. What was downloading then goes on when Smoke starts again; what was paused
/// stays paused.
/// </summary>
public sealed class DownloadManager : IHostedService, IDisposable
{
    private sealed record Running(CancellationTokenSource Stop, Task Task);

    private readonly object _lock = new();
    private readonly IKvStore _store;
    private readonly HttpClient _http;
    private readonly DownloadLimits _limits;
    private readonly Dictionary<string, Running> _running = [];
    private List<Download> _items = [];
    private bool _open;

    public DownloadManager() : this(Smoke.Data.KvStore.Shared, new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(20) }, new DownloadLimits()) { }

    internal DownloadManager(IKvStore store, HttpMessageHandler handler, DownloadLimits limits)
    {
        _store = store;
        _limits = limits;
        // Each request has its own limit on silence; a large file may take as long as it needs.
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Smoke");
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var (value, _) = _store.Get(RootDocuments.DownloadsKey);
            try { _items = value.ValueKind == JsonValueKind.Array ? value.Deserialize<List<Download>>() ?? [] : []; }
            catch (JsonException ex) { Smoke.Services.ErrorLog.Write("downloads", ex); }
            foreach (var item in _items.Where(i => i.State == DownloadState.Downloading)) item.State = DownloadState.Queued;
            _open = true;
            Pump();
        }
        return Task.CompletedTask;
    }

    /// <summary>Stops the transfers and leaves them marked as downloading, which is what makes them go on next time.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        List<Running> running;
        lock (_lock)
        {
            _open = false;
            running = [.. _running.Values];
            foreach (var r in running) r.Stop.Cancel();
        }
        await Task.WhenAny(Task.WhenAll(running.Select(r => r.Task)), Task.Delay(TimeSpan.FromSeconds(5), CancellationToken.None));
    }

    public void Dispose() => _http.Dispose();

    /// <summary>The list, newest first.</summary>
    public List<DownloadView> List()
    {
        lock (_lock) return _items.AsEnumerable().Reverse().Select(View).ToList();
    }

    public DownloadView Add(string url, string folder, string? fileName)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https"))
            throw new ArgumentException("Enter a full http(s) address.");
        folder = folder.Trim();
        if (!Path.IsPathFullyQualified(folder)) throw new ArgumentException("Enter a full folder path.");
        if (!Directory.Exists(folder)) throw new ArgumentException("That folder does not exist.");
        var chosen = string.IsNullOrWhiteSpace(fileName) ? null
            : DownloadNames.Clean(fileName) ?? throw new ArgumentException("That file name cannot be used.");

        var item = new Download { Url = address.AbsoluteUri, Folder = Path.GetFullPath(folder), FileName = chosen ?? DownloadNames.From(address), NameChosen = chosen is not null };
        lock (_lock)
        {
            _items.Add(item);
            Save();
            Pump();
            return View(item);
        }
    }

    public Task PauseAsync(string id) => StopThen(id, item =>
    {
        if (item.State is DownloadState.Queued or DownloadState.Downloading) item.State = DownloadState.Paused;
    });

    /// <summary>Puts a paused or failed download back in the queue; it goes on from the bytes it has when the server allows it.</summary>
    public void Resume(string id)
    {
        lock (_lock)
        {
            var item = Find(id);
            if (item.State is not (DownloadState.Paused or DownloadState.Failed)) return;
            item.State = DownloadState.Queued;
            item.Error = string.Empty;
            Save();
            Pump();
        }
    }

    /// <summary>Takes a download off the list with its unfinished part. A finished file stays where it is.</summary>
    public Task RemoveAsync(string id) => StopThen(id, item =>
    {
        DownloadTransfer.DeletePart(item);
        _items.Remove(item);
    });

    /// <summary>Takes the finished ones off the list; the files stay.</summary>
    public void ClearCompleted()
    {
        lock (_lock)
        {
            _items.RemoveAll(i => i.State == DownloadState.Completed);
            Save();
        }
    }

    /// <summary>The finished file, or the folder while there is none yet.</summary>
    public string PathOf(string id)
    {
        lock (_lock)
        {
            var item = Find(id);
            var file = Path.Combine(item.Folder, item.FileName);
            return item.State == DownloadState.Completed && File.Exists(file) ? file : item.Folder;
        }
    }

    // The part file is free only once the transfer has let go of it, so that is waited for before anything changes.
    private async Task StopThen(string id, Action<Download> change)
    {
        Running? running;
        lock (_lock)
        {
            Find(id);
            if (_running.TryGetValue(id, out running)) running.Stop.Cancel();
        }
        if (running is not null) await running.Task;
        lock (_lock)
        {
            if (_items.FirstOrDefault(i => i.Id == id) is not { } item) return;
            change(item);
            Save();
            Pump();
        }
    }

    private void Pump()
    {
        if (!_open) return;
        foreach (var item in _items.Where(i => i.State == DownloadState.Queued).Take(Math.Max(0, _limits.Files - _running.Count)).ToList())
        {
            item.State = DownloadState.Downloading;
            var stop = new CancellationTokenSource();
            _running[item.Id] = new Running(stop, Task.Run(() => RunAsync(item, stop)));
        }
    }

    private async Task RunAsync(Download item, CancellationTokenSource stop)
    {
        var error = string.Empty;
        var completed = false;
        try { await new DownloadTransfer(_http, _limits, SaveLocked).RunAsync(item, stop.Token); completed = true; }
        catch (Exception) when (stop.IsCancellationRequested) { }
        catch (Exception ex) { error = ex.Message; }

        lock (_lock)
        {
            _running.Remove(item.Id);
            // Stopped before the end: whoever stopped it says what it is now.
            if (error.Length > 0) { item.State = DownloadState.Failed; item.Error = error; }
            else if (completed) { item.State = DownloadState.Completed; item.CompletedUtc = DateTime.UtcNow; }
            stop.Dispose();
            SaveLocked();
            Pump();
        }
    }

    private Download Find(string id) => _items.FirstOrDefault(i => i.Id == id) ?? throw new KeyNotFoundException("That download is no longer on the list.");

    // Progress that cannot be stored right now must not end a transfer that goes well; the next save brings it along.
    private void SaveLocked()
    {
        lock (_lock)
        {
            try { Save(); }
            catch (Exception ex) { Smoke.Services.ErrorLog.Write("downloads", ex); }
        }
    }

    private void Save() => _store.Put(RootDocuments.DownloadsKey, JsonSerializer.SerializeToElement(_items));

    private DownloadView View(Download i) => new(i.Id, i.Url, i.Folder, i.FileName, i.State, i.Error, i.Total, i.Received, i.Resumable,
        i.State == DownloadState.Downloading ? i.Segments.Count(s => s.Length is null || s.Done < s.Length) : 0, i.AddedUtc, i.CompletedUtc);
}
