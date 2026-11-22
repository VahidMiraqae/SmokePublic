using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using AShort.Share;
using Xunit;

namespace AShort.Tests;

/// <summary>Runs the real share listener on a free loopback port and checks what it sends back.</summary>
public sealed class ShareServerTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ashort-share-http-tests", Guid.NewGuid().ToString("N"));
    private ShareStore _store = null!;
    private ShareServer _server = null!;
    private HttpClient _http = null!;
    private string _id = null!;

    public async Task InitializeAsync()
    {
        _store = new ShareStore(_root);
        _id = _store.Create("Team files").Id;
        var dir = _store.RootFor(_id);
        Directory.CreateDirectory(Path.Combine(dir, "media"));
        File.WriteAllBytes(Path.Combine(dir, "media", "clip.mp4"), Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray());
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "café");
        File.WriteAllText(Path.Combine(dir, "fotó.txt"), "accented name");
        File.WriteAllText(Path.Combine(dir, "page.pdf"), "%PDF-1.4");
        File.WriteAllText(Path.Combine(dir, "logo.svg"), "<svg xmlns='http://www.w3.org/2000/svg'></svg>");
        File.WriteAllText(Path.Combine(dir, ".hidden.part"), "half");

        var port = FreePort();
        _server = new ShareServer(_store, port, "127.0.0.1");
        Assert.Null(await _server.StartAsync());
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task The_share_page_may_play_media_and_frame_files_only_from_its_own_origin()
    {
        using var response = await _http.GetAsync($"/s/{_id}/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var csp = string.Join(";", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'none'", csp);
        Assert.Contains("media-src 'self'", csp);
        Assert.Contains("frame-src 'self'", csp);
    }

    [Fact]
    public async Task An_inline_PDF_can_be_framed_by_the_share_page_but_by_nothing_else()
    {
        using var response = await _http.GetAsync($"/s/{_id}/api/file?path=page.pdf&inline=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("SAMEORIGIN", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task SVG_always_downloads_even_when_inline_is_asked_for()
    {
        using var response = await _http.GetAsync($"/s/{_id}/api/file?path=logo.svg&inline=1");
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
    }

    [Fact]
    public async Task Media_answers_range_requests_so_players_can_seek()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/s/{_id}/api/file?path=media/clip.mp4&inline=1");
        request.Headers.Range = new RangeHeaderValue(100, 199);
        using var response = await _http.SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal(100, (await response.Content.ReadAsByteArrayAsync()).Length);
        Assert.Equal(4096L, response.Content.Headers.ContentRange?.Length);
        Assert.Equal("video/mp4", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Non_ASCII_file_names_come_through_the_download_header()
    {
        using var response = await _http.GetAsync($"/s/{_id}/api/file?path={Uri.EscapeDataString("fotó.txt")}");
        Assert.Equal("fotó.txt", response.Content.Headers.ContentDisposition?.FileNameStar);
    }

    [Fact]
    public async Task Unknown_shares_are_not_found()
    {
        using var response = await _http.GetAsync("/s/zzzzzzzz/api/meta");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Paths_that_leave_the_share_are_refused()
    {
        using var response = await _http.GetAsync($"/s/{_id}/api/file?path={Uri.EscapeDataString("../../shares.json")}");
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Folder_zips_leave_out_the_hidden_files_the_listing_hides()
    {
        var bytes = await _http.GetByteArrayAsync($"/s/{_id}/api/zip?path=");
        using var archive = new ZipArchive(new MemoryStream(bytes));
        var names = archive.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("notes.txt", names);
        Assert.Contains("media/clip.mp4", names);
        Assert.DoesNotContain(names, n => n.Split('/').Any(part => part.StartsWith('.')));
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}
