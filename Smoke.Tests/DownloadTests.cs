using System.Net;
using System.Net.Http.Headers;
using Smoke.Downloads;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>The download queue against a server that lives in this process. No network.</summary>
public sealed class DownloadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-downloads-" + Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly IKvStore _store;
    private readonly FakeServer _server = new();
    private readonly List<DownloadManager> _managers = [];

    private static readonly DownloadLimits Small = new()
    {
        Files = 2, Segments = 4, SmallestSegment = 1000, Tries = 3,
        Wait = TimeSpan.FromMilliseconds(5), Silence = TimeSpan.FromSeconds(10), SaveEvery = TimeSpan.FromMilliseconds(20),
    };

    public DownloadTests()
    {
        _folder = Path.Combine(_root, "files");
        Directory.CreateDirectory(_folder);
        _store = KvStores.Open(_root);
    }

    public void Dispose()
    {
        foreach (var m in _managers) { m.StopAsync(default).Wait(); m.Dispose(); }
        _store.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<DownloadManager> Start(DownloadLimits? limits = null)
    {
        var m = new DownloadManager(_store, _server, limits ?? Small);
        _managers.Add(m);
        await m.StartAsync(default);
        return m;
    }

    private static async Task<DownloadView> Until(DownloadManager m, string id, Func<DownloadView, bool> ready)
    {
        for (var i = 0; i < 1000; i++)
        {
            var item = m.List().Single(d => d.Id == id);
            if (ready(item)) return item;
            await Task.Delay(10);
        }
        throw new TimeoutException($"The download never got there: {m.List().Single(d => d.Id == id)}");
    }

    private static Task<DownloadView> UntilOver(DownloadManager m, string id) =>
        Until(m, id, d => d.State is DownloadState.Completed or DownloadState.Failed);

    private byte[] Saved(DownloadView item) => File.ReadAllBytes(Path.Combine(_folder, item.FileName));

    [Fact]
    public async Task A_file_is_fetched_in_segments_and_put_together()
    {
        var m = await Start();
        var item = await UntilOver(m, m.Add("https://files.test/a%20b.bin", _folder, null).Id);
        Assert.Equal((DownloadState.Completed, "a b.bin", (long?)_server.Content.Length), (item.State, item.FileName, item.Total));
        Assert.Equal(_server.Content, Saved(item));
        Assert.Equal(4, _server.Ranges.Count(r => r != (0, 0)));
        Assert.Single(Directory.GetFiles(_folder)); // no part file left
        Assert.Contains("ZoneId=3", File.ReadAllText(Path.Combine(_folder, item.FileName) + ":Zone.Identifier"));
    }

    [Fact]
    public async Task Pausing_keeps_the_bytes_and_resuming_fetches_only_the_rest()
    {
        _server.Gate = new SemaphoreSlim(12); // twelve blocks, then it waits
        var m = await Start();
        var id = m.Add("https://files.test/a.bin", _folder, null).Id;
        await Until(m, id, d => d.Received >= 12 * FakeServer.Block);
        await m.PauseAsync(id);
        var paused = m.List().Single();
        Assert.Equal((DownloadState.Paused, 12L * FakeServer.Block, 0), (paused.State, paused.Received, paused.Connections));

        _server.Gate = null;
        _server.Sent = 0;
        m.Resume(id);
        var item = await UntilOver(m, id);
        Assert.Equal(DownloadState.Completed, item.State);
        Assert.Equal(_server.Content, Saved(item));
        Assert.Equal(_server.Content.Length - 12 * FakeServer.Block, _server.Sent);
    }

    [Fact]
    public async Task What_was_downloading_goes_on_after_a_restart_and_what_was_paused_stays()
    {
        _server.Gate = new SemaphoreSlim(8);
        var first = await Start();
        var id = first.Add("https://files.test/a.bin", _folder, null).Id;
        await Until(first, id, d => d.Received >= 8 * FakeServer.Block);
        var other = first.Add("https://files.test/b.bin", _folder, null).Id;
        await first.PauseAsync(other);
        await first.StopAsync(default);

        _server.Gate = null;
        _server.Sent = 0;
        var second = await Start();
        var item = await UntilOver(second, id);
        Assert.Equal(_server.Content, Saved(item));
        Assert.True(_server.Sent < _server.Content.Length);
        Assert.Equal(DownloadState.Paused, second.List().Single(d => d.Id == other).State);
    }

    [Fact]
    public async Task A_file_that_changed_on_the_server_starts_over()
    {
        _server.Gate = new SemaphoreSlim(8);
        var m = await Start();
        var id = m.Add("https://files.test/a.bin", _folder, null).Id;
        await Until(m, id, d => d.Received >= 8 * FakeServer.Block);
        await m.PauseAsync(id);

        _server.Change();
        _server.Gate = null;
        m.Resume(id);
        Assert.Equal(_server.Content, Saved(await UntilOver(m, id)));
    }

    [Fact]
    public async Task A_file_that_changes_during_the_download_is_never_joined_from_two_versions()
    {
        _server.ChangeAfterProbe = true;
        var m = await Start();
        var item = await UntilOver(m, m.Add("https://files.test/a.bin", _folder, null).Id);
        Assert.Equal(DownloadState.Failed, item.State);
        Assert.Contains("changed on the server", item.Error);
        Assert.All(Directory.GetFiles(_folder), f => Assert.EndsWith(".part", f));
    }

    [Fact]
    public async Task A_broken_connection_is_continued()
    {
        _server.BreakEvery = 3; // each connection ends after three blocks
        var m = await Start();
        var item = await UntilOver(m, m.Add("https://files.test/a.bin", _folder, null).Id);
        Assert.Equal(DownloadState.Completed, item.State);
        Assert.Equal(_server.Content, Saved(item));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_server_without_ranges_sends_the_file_in_one_piece(bool sayLength)
    {
        _server.NoRanges = true;
        _server.NoLength = !sayLength;
        var m = await Start();
        var item = await UntilOver(m, m.Add("https://files.test/a.bin", _folder, null).Id);
        Assert.Equal((DownloadState.Completed, false, (long?)_server.Content.Length), (item.State, item.Resumable, item.Total));
        Assert.Equal(_server.Content, Saved(item));
    }

    [Fact]
    public async Task An_empty_file_is_a_file()
    {
        _server.Content = [];
        var m = await Start();
        var item = await UntilOver(m, m.Add("https://files.test/a.bin", _folder, null).Id);
        Assert.Equal((DownloadState.Completed, ""), (item.State, item.Error));
        Assert.Empty(Saved(item));
    }

    [Fact]
    public async Task A_refusal_fails_at_once_and_a_busy_server_is_tried_again()
    {
        _server.Status = HttpStatusCode.NotFound;
        var m = await Start();
        var gone = await UntilOver(m, m.Add("https://files.test/a.bin", _folder, null).Id);
        Assert.Equal((DownloadState.Failed, "The server answered 404 Not Found."), (gone.State, gone.Error));
        Assert.Equal(1, _server.Requests);

        _server.Status = HttpStatusCode.ServiceUnavailable;
        m.Resume(gone.Id);
        var busy = await Until(m, gone.Id, d => d.State == DownloadState.Failed);
        Assert.Contains("503", busy.Error);
        Assert.Equal(1 + Small.Tries, _server.Requests);

        _server.Status = null;
        m.Resume(gone.Id);
        Assert.Equal(DownloadState.Completed, (await UntilOver(m, gone.Id)).State);
    }

    [Fact]
    public async Task Only_a_few_files_download_at_once_and_the_rest_wait()
    {
        _server.Gate = new SemaphoreSlim(0);
        var m = await Start();
        var ids = Enumerable.Range(1, 4).Select(i => m.Add($"https://files.test/{i}.bin", _folder, null).Id).ToList();
        Assert.Equal([DownloadState.Downloading, DownloadState.Downloading, DownloadState.Queued, DownloadState.Queued],
            m.List().AsEnumerable().Reverse().Select(d => d.State));

        await m.RemoveAsync(ids[0]); // makes room for the third
        Assert.Equal([DownloadState.Downloading, DownloadState.Downloading, DownloadState.Queued],
            m.List().AsEnumerable().Reverse().Select(d => d.State));
        _server.Gate.Release(100000);
        foreach (var id in ids.Skip(1)) Assert.Equal(DownloadState.Completed, (await UntilOver(m, id)).State);
    }

    [Fact]
    public async Task Removing_deletes_the_part_but_never_a_finished_file()
    {
        var m = await Start();
        var done = await UntilOver(m, m.Add("https://files.test/done.bin", _folder, null).Id);
        _server.Gate = new SemaphoreSlim(4);
        var half = m.Add("https://files.test/half.bin", _folder, null).Id;
        await Until(m, half, d => d.Received > 0);
        await m.RemoveAsync(half);
        await m.RemoveAsync(done.Id);
        Assert.Empty(m.List());
        Assert.Equal("done.bin", Path.GetFileName(Assert.Single(Directory.GetFiles(_folder))));
    }

    [Fact]
    public async Task Nothing_is_written_over()
    {
        File.WriteAllText(Path.Combine(_folder, "a.bin"), "mine");
        var m = await Start();
        var item = await UntilOver(m, m.Add("https://files.test/a.bin", _folder, null).Id);
        Assert.Equal("a (1).bin", item.FileName);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_folder, "a.bin")));
    }

    [Fact]
    public async Task The_server_names_the_file_but_cannot_choose_the_folder()
    {
        _server.Name = "..\\..\\outside.exe";
        var m = await Start();
        var item = await UntilOver(m, m.Add("https://files.test/get?id=1", _folder, null).Id);
        Assert.Equal("outside.exe", item.FileName);
        Assert.True(File.Exists(Path.Combine(_folder, "outside.exe")));

        Assert.Equal("chosen.bin", (await UntilOver(m, m.Add("https://files.test/get?id=1", _folder, "chosen.bin").Id)).FileName);
    }

    [Theory]
    [InlineData("a/b\\c.txt", "c.txt")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("a:b?.txt ", "a_b_.txt")]
    [InlineData("..", null)]
    [InlineData("  ", null)]
    public void Names_are_made_safe(string given, string? expected) => Assert.Equal(expected, DownloadNames.Clean(given));

    [Fact]
    public async Task Only_web_addresses_and_existing_folders_are_taken()
    {
        var m = await Start();
        Assert.Throws<ArgumentException>(() => m.Add("file:///c:/x", _folder, null));
        Assert.Throws<ArgumentException>(() => m.Add("https://files.test/a", "relative", null));
        Assert.Throws<ArgumentException>(() => m.Add("https://files.test/a", Path.Combine(_folder, "missing"), null));
        Assert.Empty(m.List());
    }

    [Fact]
    public void The_list_is_private_and_stays_on_this_pc()
    {
        Assert.True(RootDocuments.Private(RootDocuments.DownloadsKey));
        Assert.True(Smoke.Sync.DataSync.MachineLocal(RootDocuments.DownloadsKey));
        Assert.False(Smoke.Web.LanAccess.IsAllowed("/api/downloads", Smoke.Web.LanAccess.Sections));
    }

    /// <summary>A file server with the faults a real one has.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public const int Block = 100;
        private int _version = 1;

        public byte[] Content = Make(1);
        public bool NoRanges, NoLength, ChangeAfterProbe;
        public int BreakEvery;
        public string? Name;
        public HttpStatusCode? Status;
        public volatile SemaphoreSlim? Gate; // one pass per block
        public long Sent;
        public int Requests;
        public readonly System.Collections.Concurrent.ConcurrentBag<(long, long)> Ranges = [];

        private static byte[] Make(int seed)
        {
            var bytes = new byte[10_050];
            new Random(seed).NextBytes(bytes);
            return bytes;
        }

        public void Change() => Content = Make(++_version);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            if (Status is { } status) return Task.FromResult(new HttpResponseMessage(status) { RequestMessage = request });
            lock (Ranges)
            {
                var tag = $"\"v{_version}\"";
                var content = Content;
                var range = request.Headers.Range?.Ranges.Single();
                var ifRange = request.Headers.TryGetValues("If-Range", out var marks) ? marks.Single() : tag;
                var response = new HttpResponseMessage { RequestMessage = request };
                var (from, to) = (0L, content.Length - 1L);
                if (range is not null && !NoRanges && ifRange == tag)
                {
                    if (range.From >= content.Length)
                    {
                        response.StatusCode = HttpStatusCode.RequestedRangeNotSatisfiable;
                        response.Content.Headers.ContentRange = new ContentRangeHeaderValue(content.Length);
                        return Task.FromResult(response);
                    }
                    (from, to) = (range.From!.Value, Math.Min(range.To ?? to, to));
                    Ranges.Add((from, to));
                    response.StatusCode = HttpStatusCode.PartialContent;
                }
                response.Content = new StreamContent(new Body(this, content.AsMemory((int)from, (int)(to - from + 1)), probe: from == to));
                if (response.StatusCode == HttpStatusCode.PartialContent) response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, content.Length);
                if (!NoLength) response.Content.Headers.ContentLength = to - from + 1;
                if (Name is not null) response.Content.Headers.TryAddWithoutValidation("Content-Disposition", $"attachment; filename=\"{Name}\"");
                response.Headers.ETag = new EntityTagHeaderValue(tag);
                if (ChangeAfterProbe && range is { From: 0, To: 0 }) Change();
                return Task.FromResult(response);
            }
        }

        private sealed class Body(FakeServer server, ReadOnlyMemory<byte> data, bool probe) : Stream
        {
            private int _at, _blocks;

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (_at >= data.Length) return 0;
                if (!probe && server.BreakEvery > 0 && _blocks++ >= server.BreakEvery) return 0;
                if (!probe && server.Gate is { } gate) await gate.WaitAsync(cancellationToken);
                var n = Math.Min(Block, Math.Min(buffer.Length, data.Length - _at));
                data.Slice(_at, n).CopyTo(buffer);
                _at += n;
                Interlocked.Add(ref server.Sent, n);
                return n;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
