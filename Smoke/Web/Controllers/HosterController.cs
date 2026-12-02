using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Smoke.Hoster.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public class SetPathRequest
{
    public string Path { get; set; } = string.Empty;
}

public class AddPortRequest
{
    public int Port { get; set; }
    public string ProjectDirectory { get; set; } = string.Empty;
}

public class SetPortRequest
{
    public string ProjectDirectory { get; set; } = string.Empty;
}

public class FsEntry
{
    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
}

public class FsListing
{
    public string Path { get; set; } = string.Empty;
    public string? Parent { get; set; }
    public bool AtDriveRoot { get; set; }
    public List<FsEntry> Directories { get; set; } = new();
    public string? Error { get; set; }
}

[ApiController]
public class HosterController : ControllerBase
{
    private readonly HosterManager _hoster;

    public HosterController(HosterManager hoster) => _hoster = hoster;

    [HttpGet("/api/hoster/state")]
    public IActionResult GetState()
    {
        return Ok(new
        {
            state = _hoster.GetState()
        });
    }

    [HttpPut("/api/hoster/host-root")]
    public IActionResult SetHostRoot([FromBody] SetPathRequest request)
    {
        _hoster.SetHostRoot(request.Path);
        return Ok(_hoster.GetState());
    }

    [HttpPut("/api/hoster/project-directory")]
    public IActionResult SetProjectDirectory([FromBody] SetPathRequest request)
    {
        _hoster.SetProjectDirectory(request.Path);
        return Ok(_hoster.GetState());
    }

    [HttpPost("/api/hoster/ports")]
    public async Task<IActionResult> AddPort([FromBody] AddPortRequest request)
    {
        await _hoster.AddPortAsync(request.Port, request.ProjectDirectory);
        return Ok(_hoster.GetState());
    }

    [HttpPut("/api/hoster/ports/{port:int}/project-directory")]
    public IActionResult SetPortProjectDirectory(int port, [FromBody] SetPortRequest request)
    {
        _hoster.SetPortProjectDirectory(port, request.ProjectDirectory);
        return Ok(_hoster.GetState());
    }

    [HttpPost("/api/hoster/ports/{port:int}/start")]
    public async Task<IActionResult> Start(int port, [FromQuery] bool publish = false)
    {
        await _hoster.StartAsync(port, publish);
        return Ok(_hoster.GetState());
    }

    [HttpPost("/api/hoster/ports/{port:int}/stop")]
    public async Task<IActionResult> Stop(int port)
    {
        await _hoster.StopAsync(port);
        return Ok(_hoster.GetState());
    }

    [HttpPost("/api/hoster/ports/{port:int}/publish")]
    public async Task<IActionResult> Publish(int port)
    {
        await _hoster.PublishAsync(port);
        return Ok(_hoster.GetState());
    }

    [HttpDelete("/api/hoster/ports/{port:int}")]
    public async Task<IActionResult> Delete(int port)
    {
        await _hoster.DeletePortAsync(port);
        return Ok(_hoster.GetState());
    }

    [HttpGet("/api/hoster/ports/{port:int}/log")]
    public IActionResult GetLog(int port) => Ok(new { log = _hoster.GetLog(port) });

    /// <summary>Server-sent stream of host stdout/stderr plus state-change notifications.</summary>
    [HttpGet("/api/hoster/stream")]
    public async Task Stream(CancellationToken cancellationToken)
    {
        Response.Headers.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Connection = "keep-alive";

        // Bounded so a stalled client cannot grow memory without limit: when full, the oldest message is dropped.
        var channel = System.Threading.Channels.Channel.CreateBounded<string>(new System.Threading.Channels.BoundedChannelOptions(1000)
        {
            FullMode = System.Threading.Channels.BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });

        // HosterManager serializes each message once; every connected client just queues the same string.
        void OnMessage(string json) => channel.Writer.TryWrite(json);

        _hoster.MessageReceived += OnMessage;

        try
        {
            // Push an initial state hint so the client syncs immediately.
            await Response.WriteAsync($"data: {JsonSerializer.Serialize(new { type = "state" })}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);

            while (await channel.Reader.WaitToReadAsync(cancellationToken))
            {
                await WriteBatchAsync(channel.Reader, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _hoster.MessageReceived -= OnMessage;
        }
    }

    /// <summary>Writes every queued message, then flushes once for the whole batch.</summary>
    private async Task WriteBatchAsync(System.Threading.Channels.ChannelReader<string> reader, CancellationToken cancellationToken)
    {
        while (reader.TryRead(out string? message))
            await Response.WriteAsync($"data: {message}\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }

    /// <summary>Lists sub-directories under a path for the server-side folder browser.</summary>
    private static string DriveLabel(DriveInfo drive)
    {
        var letter = drive.Name.TrimEnd('\\');
        string label;
        try { label = drive.VolumeLabel; } catch { label = string.Empty; }
        return string.IsNullOrWhiteSpace(label) ? letter : $"{letter} ({label})";
    }

    /// <summary>Lists sub-directories under a path for the server-side folder browser.</summary>
    [HttpGet("/api/hoster/fs")]
    public IActionResult Browse([FromQuery] string? path)
    {
        var listing = new FsListing();

        // No path: return the drives as roots.
        if (string.IsNullOrWhiteSpace(path))
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady) continue;
                    listing.Directories.Add(new FsEntry
                    {
                        Name = DriveLabel(drive),
                        FullPath = drive.RootDirectory.FullName
                    });
                }
                catch
                {
                }
            }

            return Ok(listing);
        }

        try
        {
            var dir = new DirectoryInfo(path);
            if (!dir.Exists)
            {
                listing.Path = path;
                listing.Error = $"Directory not found: {path}";
                return Ok(listing);
            }

            listing.Path = dir.FullName;
            listing.Parent = dir.Parent?.FullName;
            listing.AtDriveRoot = dir.Parent is null;

            foreach (var sub in dir.GetDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                // Skip hidden/system directories to keep the list readable.
                if ((sub.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                    continue;

                listing.Directories.Add(new FsEntry { Name = sub.Name, FullPath = sub.FullName });
            }
        }
        catch (Exception ex)
        {
            listing.Path = path;
            listing.Error = ex.Message;
        }

        return Ok(listing);
    }
}
