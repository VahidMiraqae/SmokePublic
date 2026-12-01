using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Smoke.Share;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Smoke.Share;

/// <summary>
/// Second web listener for LAN file sharing. It binds to every network interface
/// (WebHost itself stays on loopback), but only serves the shares: the page, a listing,
/// a file and a zip. No other Smoke API is reachable through it.
/// </summary>
public sealed class ShareServer : IAsyncDisposable
{
    public const int Port = 5254;

    private readonly ShareStore _store;
    private WebApplication? _app;
    private static readonly FileExtensionContentTypeProvider ContentTypes = CreateContentTypes();

    private static FileExtensionContentTypeProvider CreateContentTypes()
    {
        var types = new FileExtensionContentTypeProvider();
        // Media types the built-in table may lack, so the browser plays them inline.
        types.Mappings[".flac"] = "audio/flac";
        types.Mappings[".opus"] = "audio/ogg";
        types.Mappings[".m4a"] = "audio/mp4";
        types.Mappings[".webm"] = "video/webm";
        types.Mappings[".m4v"] = "video/mp4";
        return types;
    }

    private readonly int _port;
    private readonly string _bind;

    /// <param name="bind">Address to listen on. The default is every interface, which is what a LAN share needs.</param>
    public ShareServer(ShareStore store, int port = Port, string bind = "0.0.0.0")
    {
        _store = store;
        _port = port;
        _bind = bind;
    }

    public bool IsRunning => _app is not null;
    public string? LastError { get; private set; }

    public async Task<string?> StartAsync()
    {
        if (_app is not null) return null;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory,
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls($"http://{_bind}:{_port}");

            var app = builder.Build();
            MapRoutes(app);
            await app.StartAsync();

            _app = app;
            LastError = null;
            return null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            _app = null;
            return $"Could not start sharing on port {_port}: {ex.Message}";
        }
    }

    public async Task StopAsync()
    {
        if (_app is null) return;
        var app = _app;
        _app = null;
        try { await app.StopAsync(TimeSpan.FromSeconds(2)); } catch { }
        try { await app.DisposeAsync(); } catch { }
    }

    private void MapRoutes(WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            // The page never embeds and never runs a foreign script; sniffing an uploaded
            // file as something else is the other obvious risk.
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            try
            {
                await next();
            }
            catch (Exception ex)
            {
                // A readable failure beats an empty 500 for whoever opened the link.
                if (!ctx.Response.HasStarted)
                {
                    ctx.Response.StatusCode = 500;
                    await WriteErrorBodyAsync(ctx, ex);
                }
            }
        });

        app.MapGet("/", () => Status());
        // One pattern covers both /s/<id> and /s/<id>/; registering the trailing-slash form as
        // well makes the router ambiguous and every page request answers 500.
        app.MapGet("/s/{id}", (HttpContext ctx, string id) => Page(ctx, id));

        app.MapGet("/s/{id}/api/meta", (string id) => Json(() =>
        {
            var share = RequireShare(id);
            return Results.Json(new { name = share.Name, id = share.Id });
        }));

        app.MapGet("/s/{id}/api/list", (string id, string? path) => Json(() =>
        {
            var share = RequireShare(id);
            return Results.Json(new { name = share.Name, path = path ?? string.Empty, entries = _store.List(share.Id, path) });
        }));

        app.MapGet("/s/{id}/api/file", (HttpContext ctx, string id, string? path, string? inline) =>
            Json(() => File_(ctx, id, path, IsTrue(inline))));

        // A zip is streamed straight into the response, so this endpoint writes the body itself.
        app.MapGet("/s/{id}/api/zip", async (HttpContext ctx, string id, string? path) =>
        {
            try { await ZipAsync(ctx, id, path); }
            catch (Exception ex) { await WriteErrorAsync(ctx, ex); }
        });
    }

    private static bool IsTrue(string? value) =>
        value is not null && value is not "0" && !value.Equals("false", StringComparison.OrdinalIgnoreCase);

    private static async Task WriteErrorBodyAsync(HttpContext ctx, Exception ex)
    {
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.WriteAsync(
            "<!doctype html><meta charset=utf-8><title>Smoke sharing</title>" +
            $"<body style=\"font:14px/1.6 system-ui;margin:40px auto;max-width:34em\">{WebUtility.HtmlEncode(ex.Message)}</body>");
    }

    private static async Task WriteErrorAsync(HttpContext ctx, Exception ex)
    {
        if (ctx.Response.HasStarted) return;
        var status = ex is InvalidOperationException ? 404 : 400;
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        await ctx.Response.WriteAsync($"{{\"error\":{JsonEncodedTextEncode(ex.Message)}}}");
    }

    private static string JsonEncodedTextEncode(string value) =>
        System.Text.Json.JsonSerializer.Serialize(value);


    private static IResult Json(Func<IResult> action)
    {
        try { return action(); }
        catch (InvalidOperationException ex) { return Results.NotFound(new { error = ex.Message }); }
        catch (Exception ex) { return Results.BadRequest(new { error = ex.Message }); }
    }

    private ShareRecord RequireShare(string id) =>
        _store.Find(id) ?? throw new InvalidOperationException("This link is no longer available.");

    private IResult Page(HttpContext ctx, string id)
    {
        try
        {
            var share = RequireShare(id);
            ctx.Response.Headers["Content-Security-Policy"] =
                "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; " +
                "img-src 'self' data: blob:; media-src 'self'; frame-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'";
            return Results.Text(SharePage.Html, "text/html; charset=utf-8");
        }
        catch (Exception ex)
        {
            return Results.Content(
                "<!doctype html><meta charset=utf-8><title>Smoke sharing</title>" +
                $"<body style=\"font:14px/1.6 system-ui;margin:40px auto;max-width:34em\">{WebUtility.HtmlEncode(ex.Message)}</body>",
                "text/html; charset=utf-8",
                statusCode: 404);
        }
    }

    private IResult File_(HttpContext ctx, string id, string? path, bool inline)
    {
        var share = RequireShare(id);
        var full = _store.Resolve(share.Id, path);
        if (!File.Exists(full)) throw new InvalidOperationException("File not found.");

        var contentType = ContentTypeFor(full);
        // Only formats that cannot run against the viewer's origin are shown in the browser.
        var safeInline = inline && IsSafeInline(contentType, Path.GetExtension(full));

        ctx.Response.Headers["Content-Disposition"] = Disposition(safeInline ? "inline" : "attachment", Path.GetFileName(full));
        // The preview frame on the share page shows PDFs from this same origin, so inline files may be framed by it.
        if (safeInline) ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
        return Results.File(full, contentType, enableRangeProcessing: true);
    }

    public static string ContentTypeFor(string path) =>
        ContentTypes.TryGetContentType(path, out var type) ? type : "application/octet-stream";

    /// <summary>
    /// Content-Disposition with an ASCII fallback name plus the UTF-8 name, so non-English names survive the header.
    /// </summary>
    public static string Disposition(string type, string fileName)
    {
        var ascii = new string(fileName.Select(c => c >= ' ' && c < '\u007f' && c != '"' && c != '\\' ? c : '_').ToArray());
        return $"{type}; filename=\"{ascii}\"; filename*=UTF-8''{Uri.EscapeDataString(fileName)}";
    }

    public static bool IsSafeInline(string contentType, string extension)
    {
        // SVG and XML can carry script that would run on the share's own origin, so they always download.
        if (contentType is "image/svg+xml" or "application/xml" or "text/xml") return false;
        var ext = extension.ToLowerInvariant();
        return contentType.StartsWith("image/") || contentType.StartsWith("audio/") ||
               contentType is "application/pdf" || contentType.StartsWith("video/") ||
               ext is ".txt" or ".log" or ".md" or ".json" or ".csv" or ".srt";
    }

    private async Task ZipAsync(HttpContext ctx, string id, string? path)
    {
        var share = RequireShare(id);
        var full = _store.Resolve(share.Id, path);
        if (!Directory.Exists(full)) throw new InvalidOperationException("Folder not found.");

        var name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(name)) name = share.Name;
        await SendFolderZipAsync(ctx.Response, full, ZipName(name));
    }

    /// <summary>
    /// Sends a folder tree as a zip. Hidden entries are left out, as they are in the listing.
    /// The archive is built in a temp file first: ZipArchive writes synchronously, which Kestrel does not allow
    /// on a response body, and a failure then still gets a proper error reply instead of a cut-off zip.
    /// </summary>
    public static async Task SendFolderZipAsync(HttpResponse response, string fullDir, string zipName)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"ashort-zip-{Guid.NewGuid():N}.zip");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
                await AddToZipAsync(archive, fullDir, string.Empty);

            response.Headers["Content-Disposition"] = Disposition("attachment", zipName);
            response.ContentType = "application/zip";
            response.ContentLength = new FileInfo(temp).Length;
            await using var source = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read);
            await source.CopyToAsync(response.Body);
        }
        finally
        {
            try { File.Delete(temp); } catch { }
        }
    }

    private static readonly HashSet<string> AlreadyCompressed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".heic", ".heif",
        ".mp3", ".m4a", ".aac", ".ogg", ".flac",
        ".mp4", ".m4v", ".mov", ".avi", ".mkv", ".webm", ".wmv",
        ".zip", ".7z", ".rar", ".gz", ".tgz", ".bz2", ".xz", ".jar", ".apk", ".docx", ".xlsx", ".pptx"
    };

    private static async Task AddToZipAsync(ZipArchive archive, string dir, string prefix)
    {
        foreach (var file in Directory.GetFiles(dir))
        {
            var fileName = Path.GetFileName(file);
            if (fileName.StartsWith('.')) continue;
            // Media and archives are already compressed; storing them avoids spending CPU for no size gain.
            var level = AlreadyCompressed.Contains(Path.GetExtension(fileName))
                ? CompressionLevel.NoCompression
                : CompressionLevel.Optimal;
            var entry = archive.CreateEntry(prefix + fileName, level);
            await using (var writer = entry.Open())
            await using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                await fs.CopyToAsync(writer);
        }
        foreach (var sub in Directory.GetDirectories(dir))
        {
            var subName = Path.GetFileName(sub);
            if (subName.StartsWith('.')) continue;
            await AddToZipAsync(archive, sub, prefix + subName + "/");
        }
    }

    public static string ZipName(string name)
    {
        var safe = new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim();
        if (safe.Length == 0) safe = "share";
        if (!safe.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) safe += ".zip";
        return safe;
    }

    private IResult Status() =>
        Results.Text("<!doctype html><meta charset=utf-8><title>Smoke sharing</title>" +
            "<body style=\"font:14px/1.6 system-ui;margin:40px auto;max-width:34em\">Smoke file sharing is running. " +
            "Open the link you were given.</body>", "text/html; charset=utf-8");

    /// <summary>IPv4 addresses this machine offers on the local network, most likely first.</summary>
    public static List<string> LanAddresses()
    {
        var result = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback) continue;
                if (ni.Name.Contains("Loopback", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (IPAddress.IsLoopback(ua.Address)) continue;
                    result.Add(ua.Address.ToString());
                }
            }
        }
        catch { }
        // Private ranges first, so a VPN or docker adapter does not end up as the suggested link.
        return result.OrderBy(a => PrivateRank(a)).ThenBy(a => a).ToList();
    }

    private static int PrivateRank(string ip)
    {
        if (ip.StartsWith("192.168.")) return 0;
        if (ip.StartsWith("10.")) return 1;
        if (ip.StartsWith("172.") && int.TryParse(ip.Split('.')[1], out var second) && second is >= 16 and <= 31) return 2;
        return 3;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }
}
