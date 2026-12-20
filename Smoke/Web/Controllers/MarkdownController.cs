using System.IO;
using Smoke.Markdown;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public sealed record MarkdownPathRequest(string? Path);
public sealed record MarkdownWriteRequest(string? Path, string? Content);
public sealed record MarkdownBrowseEntry(string Name, string FullPath);
public sealed record MarkdownBrowseListing(
    string? Path, string? Parent, List<MarkdownBrowseEntry> Directories, List<MarkdownBrowseEntry> Files);

/// <summary>Markdown preview: remembered files, plus read and save of their content.</summary>
[ApiController]
public class MarkdownController : ControllerBase
{
    private readonly MarkdownFileStore _store;

    public MarkdownController(MarkdownFileStore store) => _store = store;

    [HttpGet("/api/markdown/links")]
    public IActionResult Links() => Ok(new { links = _store.GetLinks() });

    [HttpPost("/api/markdown/links")]
    public IActionResult AddLink([FromBody] MarkdownPathRequest request) =>
        Guard(() =>
        {
            _store.AddLink(request.Path ?? string.Empty);
            return new { links = _store.GetLinks() };
        });

    [HttpDelete("/api/markdown/links")]
    public IActionResult RemoveLink([FromQuery] string path) =>
        Guard(() =>
        {
            _store.RemoveLink(path);
            return new { links = _store.GetLinks() };
        });

    [HttpGet("/api/markdown/file")]
    public IActionResult Read([FromQuery] string path) =>
        Guard(() => new { path, content = _store.Read(path) });

    [HttpPut("/api/markdown/file")]
    public IActionResult Write([FromBody] MarkdownWriteRequest request) =>
        Guard(() =>
        {
            _store.Write(request.Path ?? string.Empty, request.Content ?? string.Empty);
            return new { ok = true };
        });

    /// <summary>Lists drives (no path) or the sub-folders and .md files of a folder, for the file picker.</summary>
    [HttpGet("/api/markdown/browse")]
    public IActionResult Browse([FromQuery] string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                var drives = DriveInfo.GetDrives()
                    .Where(d => { try { return d.IsReady; } catch { return false; } })
                    .Select(d => new MarkdownBrowseEntry(d.Name, d.RootDirectory.FullName))
                    .ToList();
                return Ok(new MarkdownBrowseListing(null, null, drives, new List<MarkdownBrowseEntry>()));
            }

            var dir = new DirectoryInfo(path);
            if (!dir.Exists) throw new DirectoryNotFoundException($"Directory not found: {path}");

            static bool Visible(FileSystemInfo i) =>
                (i.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0;

            var dirs = dir.GetDirectories().Where(Visible)
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .Select(d => new MarkdownBrowseEntry(d.Name, d.FullName)).ToList();
            var files = dir.GetFiles("*.md").Where(Visible)
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Select(f => new MarkdownBrowseEntry(f.Name, f.FullName)).ToList();
            return Ok(new MarkdownBrowseListing(dir.FullName, dir.Parent?.FullName, dirs, files));
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
    }

    private IActionResult Guard(Func<object> action)
    {
        try
        {
            return Ok(action());
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
    }
}