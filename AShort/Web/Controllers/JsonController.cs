using System.IO;
using AShort.Json;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public sealed record JsonPathRequest(string? Path);
public sealed record JsonWriteRequest(string? Path, string? Content);
public sealed record JsonValueRequest(string? Path, System.Text.Json.JsonElement[]? Keys, System.Text.Json.JsonElement Value);
public sealed record JsonPinsRequest(string? Path, System.Text.Json.Nodes.JsonNode? Pins);
public sealed record JsonBrowseEntry(string Name, string FullPath);
public sealed record JsonBrowseListing(
    string? Path, string? Parent, List<JsonBrowseEntry> Directories, List<JsonBrowseEntry> Files);

/// <summary>JSON viewer: remembered files, plus read and save of their content.</summary>
[ApiController]
public class JsonController : ControllerBase
{
    private readonly JsonFileStore _store;

    public JsonController(JsonFileStore store) => _store = store;

    [HttpGet("/api/json/links")]
    public IActionResult Links() => Ok(new { links = _store.GetLinks() });

    [HttpPost("/api/json/links")]
    public IActionResult AddLink([FromBody] JsonPathRequest request) =>
        Guard(() =>
        {
            _store.AddLink(request.Path ?? string.Empty);
            return new { links = _store.GetLinks() };
        });

    [HttpDelete("/api/json/links")]
    public IActionResult RemoveLink([FromQuery] string path) =>
        Guard(() =>
        {
            _store.RemoveLink(path);
            return new { links = _store.GetLinks() };
        });

    [HttpGet("/api/json/file")]
    public IActionResult Read([FromQuery] string path) =>
        Guard(() => new { path, content = _store.Read(path) });

    [HttpPut("/api/json/file")]
    public IActionResult Write([FromBody] JsonWriteRequest request) =>
        Guard(() =>
        {
            _store.Write(request.Path ?? string.Empty, request.Content ?? string.Empty);
            return new { ok = true };
        });

    [HttpPut("/api/json/value")]
    public IActionResult SetValue([FromBody] JsonValueRequest request) =>
        Guard(() =>
        {
            _store.SetValue(request.Path ?? string.Empty, request.Keys ?? Array.Empty<System.Text.Json.JsonElement>(), request.Value);
            return new { ok = true };
        });

    [HttpGet("/api/json/pins")]
    public IActionResult Pins([FromQuery] string path) =>
        Guard(() => new { pins = _store.GetPins(path) });

    [HttpPut("/api/json/pins")]
    public IActionResult SetPins([FromBody] JsonPinsRequest request) =>
        Guard(() =>
        {
            _store.SetPins(request.Path ?? string.Empty,
                request.Pins ?? throw new InvalidOperationException("Pins are required."));
            return new { ok = true };
        });

    /// <summary>Lists drives (no path) or the sub-folders and .json files of a folder, for the file picker.</summary>
    [HttpGet("/api/json/browse")]
    public IActionResult Browse([FromQuery] string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                var drives = DriveInfo.GetDrives()
                    .Where(d => { try { return d.IsReady; } catch { return false; } })
                    .Select(d => new JsonBrowseEntry(d.Name, d.RootDirectory.FullName))
                    .ToList();
                return Ok(new JsonBrowseListing(null, null, drives, new List<JsonBrowseEntry>()));
            }

            var dir = new DirectoryInfo(path);
            if (!dir.Exists) throw new DirectoryNotFoundException($"Directory not found: {path}");

            static bool Visible(FileSystemInfo i) =>
                (i.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0;

            var dirs = dir.GetDirectories().Where(Visible)
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .Select(d => new JsonBrowseEntry(d.Name, d.FullName)).ToList();
            var files = dir.GetFiles("*.json").Where(Visible)
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Select(f => new JsonBrowseEntry(f.Name, f.FullName)).ToList();
            return Ok(new JsonBrowseListing(dir.FullName, dir.Parent?.FullName, dirs, files));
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
