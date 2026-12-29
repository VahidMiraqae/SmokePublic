using System.Diagnostics;
using System.IO;

namespace Smoke.AiGateway.OpenCode;

/// <summary>
/// Finds ffmpeg on this PC: the configured FFMPEG_PATH first, then PATH, then where winget puts it.
/// The video tool needs it to cut segments, and the OpenCode tab can install it through winget.
/// </summary>
public static class FfmpegLocator
{
    public const string EnvironmentVariable = "FFMPEG_PATH";
    public const string WingetId = "Gyan.FFmpeg";

    public static string? Find(IEnvironmentStore env, string? pathVariable = null, string? localAppData = null)
    {
        var configured = env.Get(EnvironmentVariable);
        if (configured != null && File.Exists(configured)) return configured;

        var exeName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        foreach (var dir in (pathVariable ?? Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim().Trim('"'), exeName);
            if (File.Exists(candidate)) return candidate;
        }

        return FindWingetInstall(localAppData ?? Environment.GetEnvironmentVariable("LOCALAPPDATA"));
    }

    public static string? FindWingetInstall(string? localAppData)
    {
        if (string.IsNullOrWhiteSpace(localAppData)) return null;

        var link = Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "ffmpeg.exe");
        if (File.Exists(link)) return link;

        var packages = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
        if (!Directory.Exists(packages)) return null;
        foreach (var package in Directory.GetDirectories(packages, WingetId + "*"))
        {
            foreach (var inner in Directory.GetDirectories(package))
            {
                var candidate = Path.Combine(inner, "bin", "ffmpeg.exe");
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    public static async Task<int> InstallWithWingetAsync(Action<string> log, CancellationToken cancel)
    {
        var start = new ProcessStartInfo("winget", $"install --id {WingetId} -e --accept-package-agreements --accept-source-agreements --disable-interactivity")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("winget could not be started");
        void Forward(string? line)
        {
            if (line == null) return;
            var text = line.Trim();
            if (text.Length == 0 || text.All(c => c is '-' or '\\' or '|' or '/')) return;
            log(text);
        }
        process.OutputDataReceived += (_, e) => Forward(e.Data);
        process.ErrorDataReceived += (_, e) => Forward(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancel);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        return process.ExitCode;
    }
}
