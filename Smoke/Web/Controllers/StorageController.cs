using System.IO;
using Smoke.Data;
using Smoke.Machine;
using Smoke.Services;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public sealed record EmptyRequest(string? Key);

/// <summary>
/// Disk usage on this PC: how much room each volume has, the folders that quietly grow, and emptying the ones that
/// are safe to empty. Sizes come from walking the folders here (sharing-aware, so a link or a placeholder is not
/// counted as new space), not
/// from a tool that reports file length. Emptying is one explicit click per folder, every action is logged with what
/// it held before and after, and a folder Windows owns says so instead of offering a button.
/// </summary>
[ApiController]
public class StorageController : ControllerBase
{
    /// <summary>A measured size is reused for this long; the refresh button is what pays for a new walk.</summary>
    private const int CacheMinutes = 30;

    /// <summary>How long one page load may spend measuring when nothing is cached yet.</summary>
    private static readonly TimeSpan FirstLook = TimeSpan.FromSeconds(20);

    /// <summary>How long the refresh button may spend: enough for a full walk of the folders on the list.</summary>
    private static readonly TimeSpan FreshScan = TimeSpan.FromMinutes(3);

    [HttpGet("/api/storage")]
    public IActionResult Overview() => Guard(() => Build(force: false));

    [HttpPost("/api/storage/refresh")]
    public IActionResult Refresh() => Guard(() => Build(force: true));

    /// <summary>The folders inside one, biggest first: how the answer is found when it is not on the list.</summary>
    [HttpGet("/api/storage/folders")]
    public IActionResult Folders([FromQuery] string? path, [FromQuery] int? take) => Guard(() =>
    {
        var folder = (path ?? string.Empty).Trim();
        if (folder.Length == 0) folder = @"C:\";

        var items = DiskUsage.Children(folder, Math.Clamp(take ?? 15, 1, 50), DateTime.UtcNow.AddSeconds(30));
        var parent = Directory.GetParent(folder)?.FullName;
        return new
        {
            path = folder,
            parent,
            items = items.Select(f => new
            {
                name = f.Name,
                path = f.Path,
                bytes = f.Bytes,
                files = f.Files,
                shared = f.Shared,
                complete = f.Complete,
            }),
        };
    });

    /// <summary>
    /// Empties one folder from the list. The answer carries the size before and after, measured the same way, so the
    /// page can show what was actually freed rather than what was promised.
    /// </summary>
    [HttpPost("/api/storage/empty")]
    public IActionResult EmptyFolder([FromBody] EmptyRequest request) => Guard(() =>
    {
        var key = (request.Key ?? string.Empty).Trim();
        if (key.Length == 0) throw new InvalidOperationException("Name the folder to empty.");

        var target = DiskUsage.Known().FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
        if (target.Key is null) throw new InvalidOperationException($"There is nothing to empty under the name '{key}'.");

        var result = DiskUsage.Clear(key, Skip(key));
        var freed = Math.Max(0, result.BeforeBytes - result.AfterBytes);
        DiskStore.Log($"{target.Title} emptied",
            $"{Megabytes(result.BeforeBytes)} -> {Megabytes(result.AfterBytes)} ({Megabytes(freed)} freed)");

        var sizes = DiskStore.Read();
        var items = sizes?.Items ?? new Dictionary<string, DiskStore.Item>();
        items[key] = new DiskStore.Item(result.AfterBytes, 0, sizes?.Items.GetValueOrDefault(key)?.Shared ?? false, true);
        DiskStore.Write(items);

        return new
        {
            key,
            beforeBytes = result.BeforeBytes,
            afterBytes = result.AfterBytes,
            freedBytes = freed,
            filesRemoved = result.FilesRemoved,
            note = result.Note,
        };
    });

    [HttpGet("/api/storage/changes")]
    public IActionResult Changes() => Guard(() => new { items = DiskStore.Changes(50) });

    private static object Build(bool force)
    {
        var volumes = DiskUsage.Volumes();
        var cached = DiskStore.Read();
        var usable = !force && cached is not null && DateTime.Now - cached.MeasuredAt < TimeSpan.FromMinutes(CacheMinutes);
        var deadline = DateTime.UtcNow + (force ? FreshScan : FirstLook);

        var items = new Dictionary<string, DiskStore.Item>();
        var targets = new List<object>();

        foreach (var target in DiskUsage.Known())
        {
            DiskStore.Item? measured = null;
            if (usable && cached!.Items.TryGetValue(target.Key, out var known)) measured = known;

            // The first look stops at its budget: whatever is left is sized next time, rather than holding the page.
            if (measured is null && DateTime.UtcNow < deadline && Directory.Exists(target.Path))
            {
                var found = DiskUsage.Measure(target.Path, deadline, Skip(target.Key));
                measured = new DiskStore.Item(found.Bytes, found.Files, found.Shared, found.Complete);
            }

            measured ??= new DiskStore.Item(0, 0, false, false);
            items[target.Key] = measured;

            targets.Add(new
            {
                key = target.Key,
                title = target.Title,
                path = target.Path,
                what = target.What,
                clearable = target.Clearable,
                note = target.Note,
                bytes = measured.Bytes,
                files = measured.Files,
                shared = measured.Shared,
                complete = measured.Complete,
            });
        }

        DiskStore.Write(items);
        var at = DiskStore.Read()?.MeasuredAt ?? DateTime.Now;
        var total = volumes.Sum(v => v.TotalBytes);
        var free = volumes.Sum(v => v.FreeBytes);

        return new
        {
            measuredAt = at,
            volumes = volumes.Select(v => new { name = v.Name, label = v.Label, fileSystem = v.FileSystem, kind = v.Kind, totalBytes = v.TotalBytes, freeBytes = v.FreeBytes }),
            totalBytes = total,
            freeBytes = free,
            targets,
            changes = DiskStore.Changes(20),
        };
    }

    /// <summary>
    /// The one subtree that must not be counted: the sandbox layers describe a whole Windows per session but hold none
    /// of it, so a plain walk reports hundreds of gigabytes that are not on the disk.
    /// </summary>
    private static Func<string, bool>? Skip(string key) =>
        key == "containers" ? DiskUsage.IsSandboxLayerFiles : null;

    private static string Megabytes(long bytes) => $"{bytes / 1048576.0:0.#} MB";

    private IActionResult Guard(Func<object> action)
    {
        try { return Ok(action()); }
        catch (Exception ex) { return BadRequest(new { error = new { message = ExceptionFormat.Flatten(ex) } }); }
    }
}
