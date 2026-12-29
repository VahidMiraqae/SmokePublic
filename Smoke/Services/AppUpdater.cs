using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Smoke.Services;

public sealed record UpdateInfo(string Current, string? Latest, bool Available, string? ReleaseUrl);

/// <summary>One published release, for the release notes list in Settings.</summary>
public sealed record ReleaseNote(string Version, string? Title, string Body, string Url, string? PublishedAt);

/// <summary>
/// Checks the public SmokeReleases repo for a newer Smoke, downloads its zip, verifies the SHA256 from
/// SHA256SUMS.txt, and replaces Smoke.exe after this process exits. A small PowerShell helper waits for
/// the exit, swaps the file, and starts Smoke again.
/// </summary>
public static partial class AppUpdater
{
    private const string Repo = "VahidMiraqae/SmokePublic";
    private const string AssetPrefix = "Smoke-win-x64-";
    private const string ChecksumName = "SHA256SUMS.txt";
    private const string ExeName = "Smoke.exe";
    // The dock icon shown while a newer release exists (SmokePublic issue #22). Owner "app" is internal.
    private const string IndicatorKey = "app.update";
    private static string? _indicatorShown;
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(1);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static UpdateInfo? _cached;
    private static DateTime _cachedAt;
    private static int _installing;

    // A build whose owner updates it by hand has no releases to update from. Smoke says so in
    // AppUpdater.SmokeOnly.cs; SmokePublic has no implementation of that hook, so the call below is removed
    // there and its users keep the check.
    private static bool updatesDisabled;
    static partial void DisableUpdates();

    /// <summary>False where Smoke is updated by hand: no check, no release notes, no install.</summary>
    public static bool UpdatesEnabled => !updatesDisabled;

    static AppUpdater()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("Smoke-Updater");
        DisableUpdates();
    }

    private sealed record Release(Version Version, string PageUrl, string? ZipName, string? ZipUrl, string? SumsUrl);

    /// <summary>Major.Minor.Build only, so 1.0.0.0 and 1.0.0 compare equal.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    private static Version CurrentVersion =>
        Normalize(typeof(AppUpdater).Assembly.GetName().Version ?? new Version(1, 0, 0));

    public static async Task<UpdateInfo> CheckAsync(bool force, CancellationToken ct = default)
    {
        if (!UpdatesEnabled) return new UpdateInfo(CurrentVersion.ToString(3), null, false, null);
        if (!force && _cached is not null && DateTime.UtcNow - _cachedAt < CacheFor) return _cached;

        var release = await FetchLatestAsync(ct);
        var current = CurrentVersion.ToString(3);
        var info = release is null
            ? new UpdateInfo(current, null, false, null)
            : new UpdateInfo(current, release.Version.ToString(3), release.Version > CurrentVersion, release.PageUrl);
        _cached = info;
        _cachedAt = DateTime.UtcNow;
        ShowIndicator(info);
        return info;
    }

    /// <summary>
    /// Keeps the dock in step with the check: an arrow while a newer release exists, gone when there is none.
    /// The UI asks for the update status whenever a page loads, so the icon appears by itself at startup.
    /// </summary>
    private static void ShowIndicator(UpdateInfo info)
    {
        var version = info.Available ? info.Latest : null;
        if (_indicatorShown == version) return;
        _indicatorShown = version;
        if (version is null)
        {
            TopBarStore.Remove(IndicatorKey);
            return;
        }

        TopBarStore.Set(new TopBarIndicator(
            Key: IndicatorKey,
            Owner: "app",
            Shape: TopBarShape.Arrow,
            Severity: TopBarSeverity.Info,
            Motion: TopBarMotion.Pulse,
            Label: $"Smoke {version} is available",
            Detail: $"You have {info.Current}. Update in Settings.",
            Route: "/settings",
            ExpiresAt: null,
            UpdatedAt: DateTime.Now));
    }

    /// <summary>Downloads and verifies the latest release, then schedules the swap. Returns the version being installed.</summary>
    public static async Task<string> InstallAsync(CancellationToken ct = default)
    {
        if (!UpdatesEnabled) throw new InvalidOperationException("This build is updated by hand, so Smoke does not install updates.");
        if (Interlocked.Exchange(ref _installing, 1) == 1)
            throw new InvalidOperationException("An update is already being installed.");

        var staging = Path.Combine(Path.GetTempPath(), "smoke-update-" + Guid.NewGuid().ToString("N"));
        try
        {
            var release = await FetchLatestAsync(ct);
            if (release is null || release.Version <= CurrentVersion)
                throw new InvalidOperationException("Smoke is already up to date.");
            if (release.ZipName is null || release.ZipUrl is null || release.SumsUrl is null)
                throw new InvalidOperationException("The latest release has no Windows download.");

            Directory.CreateDirectory(staging);
            var zipPath = Path.Combine(staging, release.ZipName);
            await DownloadAsync(release.ZipUrl, zipPath, ct);

            var sums = await Http.GetStringAsync(release.SumsUrl, ct);
            var expected = ExpectedHash(sums, release.ZipName)
                ?? throw new InvalidOperationException($"{ChecksumName} has no entry for {release.ZipName}.");
            await using (var zipStream = File.OpenRead(zipPath))
            {
                var actual = Convert.ToHexString(await SHA256.HashDataAsync(zipStream, ct));
                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The downloaded update failed its checksum. Nothing was installed.");
            }

            var newExe = Path.Combine(staging, ExeName);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var entry = zip.GetEntry(ExeName)
                    ?? throw new InvalidOperationException($"{release.ZipName} does not contain {ExeName}.");
                entry.ExtractToFile(newExe, overwrite: true);
            }

            var target = Environment.ProcessPath
                ?? throw new InvalidOperationException("Cannot find the running Smoke.exe.");
            var script = Path.Combine(staging, "install-update.ps1");
            await File.WriteAllTextAsync(script, BuildScript(Environment.ProcessId, newExe, target, staging), ct);
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            return release.Version.ToString(3);
        }
        catch
        {
            Interlocked.Exchange(ref _installing, 0);
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
            throw;
        }
    }

    private static async Task<Release?> FetchLatestAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var res = await Http.SendAsync(req, ct);
        if (res.StatusCode == HttpStatusCode.NotFound) return null;
        res.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var parsed))
            throw new InvalidOperationException($"Release tag '{tag}' is not a version number.");

        string? zipName = null, zipUrl = null, sumsUrl = null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            var url = asset.GetProperty("browser_download_url").GetString();
            if (name.StartsWith(AssetPrefix, StringComparison.Ordinal) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                zipName = name;
                zipUrl = url;
            }
            else if (name == ChecksumName)
            {
                sumsUrl = url;
            }
        }

        var pageUrl = root.TryGetProperty("html_url", out var page) ? page.GetString() ?? "" : "";
        return new Release(Normalize(parsed), pageUrl, zipName, zipUrl, sumsUrl);
    }

    /// <summary>
    /// The published releases, newest first, with the notes written on each one. Settings lists these under
    /// Updates, so a user can see what a version changes before or after installing it. A tag that is not a
    /// version number is skipped: it is not a Smoke release.
    /// </summary>
    public static async Task<IReadOnlyList<ReleaseNote>> NotesAsync(int take, CancellationToken ct = default)
    {
        if (!UpdatesEnabled) return Array.Empty<ReleaseNote>();
        using var req = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/repos/{Repo}/releases?per_page={Math.Clamp(take, 1, 20)}");
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var res = await Http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        var notes = new List<ReleaseNote>();
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            var tag = release.TryGetProperty("tag_name", out var tagEl) && tagEl.ValueKind == JsonValueKind.String
                ? tagEl.GetString() ?? "" : "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var parsed)) continue;
            notes.Add(new ReleaseNote(
                Normalize(parsed).ToString(3),
                release.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null,
                release.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString() ?? "" : "",
                release.TryGetProperty("html_url", out var page) && page.ValueKind == JsonValueKind.String ? page.GetString() ?? "" : "",
                release.TryGetProperty("published_at", out var published) && published.ValueKind == JsonValueKind.String ? published.GetString() : null));
        }
        return notes;
    }

    private static async Task DownloadAsync(string url, string path, CancellationToken ct)
    {
        using var res = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        await using var source = await res.Content.ReadAsStreamAsync(ct);
        await using var dest = File.Create(path);
        await source.CopyToAsync(dest, ct);
    }

    /// <summary>Finds the hash for a file in a "hash  filename" checksum list.</summary>
    private static string? ExpectedHash(string sums, string fileName)
    {
        foreach (var line in sums.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].TrimStart('*') == fileName) return parts[0];
        }
        return null;
    }

    private static string BuildScript(int pid, string newExe, string target, string staging)
    {
        static string Q(string s) => "'" + s.Replace("'", "''") + "'";
        return $$"""
        $ErrorActionPreference = 'Stop'
        $proc = Get-Process -Id {{pid}} -ErrorAction SilentlyContinue
        if ($proc) { $proc.WaitForExit(60000) | Out-Null }
        $target = {{Q(target)}}
        $new = {{Q(newExe)}}
        $backup = $target + '.old'
        $ok = $false
        for ($i = 0; $i -lt 120 -and -not $ok; $i++) {
            try {
                if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force }
                Move-Item -LiteralPath $target -Destination $backup -Force
                Move-Item -LiteralPath $new -Destination $target -Force
                $ok = $true
            }
            catch {
                if (-not (Test-Path -LiteralPath $target) -and (Test-Path -LiteralPath $backup)) {
                    Move-Item -LiteralPath $backup -Destination $target -Force
                }
                Start-Sleep -Milliseconds 500
            }
        }
        if (Test-Path -LiteralPath $target) {
            Start-Process -FilePath $target -WorkingDirectory (Split-Path -Parent $target) -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue }
        }
        Remove-Item -LiteralPath {{Q(staging)}} -Recurse -Force -ErrorAction SilentlyContinue
        """;
    }
}
