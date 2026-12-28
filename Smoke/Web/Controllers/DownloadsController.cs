using System.Diagnostics;
using System.IO;
using Microsoft.AspNetCore.Mvc;
using Smoke.Downloads;

namespace Smoke.Web.Controllers;

public sealed record NewDownloadRequest(string? Url, string? Folder, string? FileName);

/// <summary>The Downloads page. It writes files on this PC, so it is not a section that can be shared on the LAN.</summary>
[ApiController]
[Route("/api/downloads")]
public sealed class DownloadsController(DownloadManager downloads) : ControllerBase
{
    [HttpGet]
    public IActionResult List() => Ok(new { items = downloads.List(), folder = DefaultFolder() });

    [HttpPost]
    public IActionResult Add([FromBody] NewDownloadRequest request)
    {
        try { return Ok(new { item = downloads.Add(request.Url ?? "", request.Folder ?? "", request.FileName) }); }
        catch (ArgumentException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    [HttpPost("{id}/pause")]
    public Task<IActionResult> Pause(string id) => On(() => downloads.PauseAsync(id));

    [HttpPost("{id}/resume")]
    public Task<IActionResult> Resume(string id) => On(() => { downloads.Resume(id); return Task.CompletedTask; });

    /// <summary>Opens the folder on this PC's desktop, with the file selected once it is finished. Never opens the file itself.</summary>
    [HttpPost("{id}/reveal")]
    public Task<IActionResult> Reveal(string id) => On(() =>
    {
        var path = downloads.PathOf(id);
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.Arguments = System.IO.File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\"";
        Process.Start(start)?.Dispose();
        return Task.CompletedTask;
    });

    [HttpDelete("{id}")]
    public Task<IActionResult> Remove(string id) => On(() => downloads.RemoveAsync(id));

    [HttpDelete("completed")]
    public IActionResult ClearCompleted()
    {
        downloads.ClearCompleted();
        return Ok(new { ok = true });
    }

    private async Task<IActionResult> On(Func<Task> action)
    {
        try { await action(); return Ok(new { ok = true }); }
        catch (KeyNotFoundException ex) { return NotFound(new { error = new { message = ex.Message } }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    private static string DefaultFolder()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folder = Path.Combine(profile, "Downloads");
        return Directory.Exists(folder) ? folder : profile;
    }
}
