using System.IO;
using System.Net.Http;
using Smoke.AiGateway.Core;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.OpenCode;

/// <summary>
/// The OpenCode tab's half of the AI gateway section: everything that happens on this PC, with no
/// SSH. It reads and writes opencode's config file, installs the tool plugins, keeps the key in the
/// user environment, finds or installs ffmpeg, and runs the same tests opencode's setup would run
/// against the gateway.
///
/// The provider address is built from the gateway settings' host, because the config must point at
/// the same server the dashboard watches. The port is the gateway's OpenAI-compatible port (LiteLLM),
/// not <see cref="GatewaySettings.Port"/>, which is the SSH port the dashboard connects with.
/// </summary>
public sealed class OpenCodeManager
{
    /// <summary>
    /// The port the gateway's OpenAI-compatible API listens on. GatewaySettings.Port is deliberately
    /// not used here: it is the SSH port, and an opencode provider pointing at it would fail every test.
    /// </summary>
    private const int GatewayHttpPort = 4000;

    private readonly GatewayManager _gateway;
    private readonly IEnvironmentStore _env;

    public OpenCodeManager(GatewayManager gateway, IEnvironmentStore? env = null)
    {
        _gateway = gateway;
        _env = env ?? new WindowsEnvironmentStore();
    }

    /// <summary>Where opencode reads its global config, the file the tab merges the provider into.</summary>
    public string ConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "opencode", "opencode.json");

    /// <summary>Where opencode loads tool plugins from; the tab installs the two tools there.</summary>
    public string ToolDir => VideoToolInstaller.DefaultToolDirectory();

    /// <summary>The provider settings for this PC: the gateway's host, the gateway's API port.</summary>
    public OpenCodeSettings Settings()
    {
        var cfg = _gateway.Settings;
        return new OpenCodeSettings { Host = cfg.Host, Port = GatewayHttpPort };
    }

    /// <summary>What the config file holds right now, for the tab's status panel.</summary>
    public OpenCodeStatus Status() => OpenCodeConfig.ReadStatus(ConfigPath, Settings());

    /// <summary>Whether the key the config references is set on this PC, in the user or the process environment.</summary>
    public bool IsKeySet() => _env.Get(Settings().ApiKeyVariable) != null;

    /// <summary>Where ffmpeg is on this PC, or null when it is not installed anywhere we look.</summary>
    public string? FindFfmpeg() => FfmpegLocator.Find(_env);

    /// <summary>Whether each embedded tool is missing, identical, or a different version in the tool folder.</summary>
    public IReadOnlyDictionary<string, string> ToolStates()
    {
        var dir = ToolDir;
        return new Dictionary<string, string>
        {
            ["video"] = ToolStateName(VideoToolInstaller.GetState(dir, VideoToolInstaller.ReadEmbedded(), VideoToolInstaller.ToolFileName)),
            ["image"] = ToolStateName(VideoToolInstaller.GetState(dir, VideoToolInstaller.ReadEmbedded(VideoToolInstaller.ImageToolFileName), VideoToolInstaller.ImageToolFileName)),
        };
    }

    /// <summary>The tool states as the page shows them: notInstalled, upToDate or different.</summary>
    public static string ToolStateName(ToolState state) => state switch
    {
        ToolState.UpToDate => "upToDate",
        ToolState.Different => "different",
        _ => "notInstalled",
    };

    /// <summary>
    /// Merges the provider into the config file, with the two switches the tab offers, and keeps a
    /// backup of whatever was there. An unreadable existing file is refused before anything is written.
    /// </summary>
    public (IReadOnlyList<string> Notes, string? Backup) Apply(bool imageInput, bool setAsDefault)
    {
        var settings = Settings() with { ImageInput = imageInput, SetAsDefault = setAsDefault };
        var problems = settings.Validate();
        if (problems.Count > 0) throw new OpenCodeConfigException(string.Join("; ", problems));

        var existing = File.Exists(ConfigPath) ? File.ReadAllText(ConfigPath) : null;
        var merged = OpenCodeConfig.Merge(existing, settings);
        var backup = OpenCodeConfig.WriteWithBackup(ConfigPath, merged.Json);
        return (merged.Notes, backup);
    }

    /// <summary>Stores the key in the user environment (and this process, so a test right now can use it).</summary>
    public string SetKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("The key value is required.");
        var name = Settings().ApiKeyVariable;
        _env.SetUser(name, value.Trim());
        return $"Stored {name} in the user environment and this process. Restart opencode so it picks the new key up.";
    }

    /// <summary>Installs or removes one tool plugin from the embedded copies, with backups either way.</summary>
    public IReadOnlyList<string> Tools(string tool, string action)
    {
        var fileName = tool switch
        {
            "video" => VideoToolInstaller.ToolFileName,
            "image" => VideoToolInstaller.ImageToolFileName,
            _ => throw new ArgumentException("the tool is either video or image."),
        };

        if (action == "install")
            return VideoToolInstaller.Install(ToolDir, VideoToolInstaller.ReadEmbedded(fileName), fileName: fileName);

        if (action == "remove")
        {
            var removed = VideoToolInstaller.Remove(ToolDir, fileName: fileName);
            return removed
                ? new[] { $"the {tool} tool was removed from {ToolDir}; a backup copy is kept beside it" }
                : new[] { $"the {tool} tool was not installed in {ToolDir}, so there was nothing to remove" };
        }

        throw new ArgumentException("the action is either install or remove.");
    }

    /// <summary>
    /// Installs ffmpeg through winget. Refuses when ffmpeg is already found: the point of the button
    /// is to fill a missing tool, not to reinstall one. The exit code is reported as it is, and the
    /// path is looked up again afterwards, because a fresh winget install is found without a PATH refresh.
    /// </summary>
    public async Task<(int ExitCode, string? Ffmpeg)> InstallFfmpegAsync(CancellationToken cancel)
    {
        var existing = FindFfmpeg();
        if (existing != null)
            throw new InvalidOperationException($"ffmpeg is already installed at {existing}; nothing was installed.");

        var exitCode = await FfmpegLocator.InstallWithWingetAsync(_ => { }, cancel);
        return (exitCode, FindFfmpeg());
    }

    /// <summary>
    /// Runs one of the tab's tests against the gateway. Every answer is honest about what stopped it:
    /// a missing key, a missing ffmpeg, or what the server itself replied.
    /// </summary>
    public async Task<(bool Ok, string Message)> TestAsync(string kind, CancellationToken cancel)
    {
        var settings = Settings();
        var problems = settings.Validate();
        if (problems.Count > 0) return (false, string.Join("; ", problems));

        var key = _env.Get(settings.ApiKeyVariable);
        if (key == null)
            return (false, $"the {settings.ApiKeyVariable} environment variable is not set on this PC, so the test cannot sign in. Set the key on the OpenCode tab first.");

        // The image test can legitimately take minutes on the server's CPU, so this client waits longer
        // than HttpClient's default; the page shows the wait as its own progress.
        var server = new OpenCodeServer(new HttpClient { Timeout = TimeSpan.FromMinutes(10) });
        try
        {
            switch (kind)
            {
                case "server":
                    var check = await server.CheckAsync(settings, key, cancel);
                    return (check.Ok, string.Join(Environment.NewLine, check.Lines));
                case "completion":
                    var reply = await server.TestCompletionAsync(settings, key, cancel);
                    return (reply.StartsWith("HTTP 200", StringComparison.Ordinal), reply);
                case "video":
                    var ffmpeg = FindFfmpeg();
                    if (ffmpeg == null)
                        return (false, "the video test needs ffmpeg, which is not installed on this PC. Install it from the OpenCode tab (or set FFMPEG_PATH) and try again.");
                    var video = await server.TestVideoAsync(settings, key, ffmpeg, cancel);
                    return (video.Passed, video.Message);
                case "image":
                    var image = await server.TestImageAsync(settings, key, cancel: cancel);
                    return (image.Passed, image.Message);
                default:
                    throw new ArgumentException("the test kind is server, completion, video or image.");
            }
        }
        catch (HttpRequestException ex)
        {
            return (false, $"the server could not be reached: {ex.Message}");
        }
    }
}
