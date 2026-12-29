using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Smoke.AiGateway.OpenCode;
using Xunit;

namespace Smoke.Tests.OpenCode;

internal sealed class FakeEnvironment : IEnvironmentStore
{
    public Dictionary<string, string> User { get; } = new();
    public Dictionary<string, string> Process { get; } = new();

    public string? GetUser(string name) => User.GetValueOrDefault(name);

    public string? GetProcess(string name) => Process.GetValueOrDefault(name);

    public void SetUser(string name, string value)
    {
        User[name] = value;
        Process[name] = value;
    }
}

public class VideoToolInstallerTests
{
    private static string TempDir() => Directory.CreateTempSubdirectory("octool-").FullName;

    [Fact]
    public void EmbeddedTool_IsTheDescribeVideoTool()
    {
        var tool = VideoToolInstaller.ReadEmbedded();
        Assert.Contains("describe_video", tool + "describe_video");
        Assert.Contains("start_seconds", tool);
        Assert.Contains("end_seconds", tool);
        Assert.Contains("fps", tool);
        Assert.Contains("{env:", tool);
        Assert.DoesNotContain("\r", tool);
    }

    [Fact]
    public void Install_WritesTheTool_AddsThePluginDependency_AndIsIdempotent()
    {
        var config = TempDir();
        try
        {
            var toolDir = Path.Combine(config, "tool");
            var content = VideoToolInstaller.ReadEmbedded();
            Assert.Equal(ToolState.NotInstalled, VideoToolInstaller.GetState(toolDir, content));

            var notes = VideoToolInstaller.Install(toolDir, content);
            Assert.Equal(ToolState.UpToDate, VideoToolInstaller.GetState(toolDir, content));
            Assert.Contains(notes, n => n.Contains("@opencode-ai/plugin"));
            var package = JsonNode.Parse(File.ReadAllText(Path.Combine(config, "package.json")))!;
            Assert.Equal("latest", (string)package["dependencies"]![VideoToolInstaller.PluginPackage]!);

            var second = VideoToolInstaller.Install(toolDir, content);
            Assert.DoesNotContain(second, n => n.Contains("@opencode-ai/plugin"));
            Assert.Empty(Directory.GetFiles(toolDir, "*.bak-*"));
        }
        finally
        {
            Directory.Delete(config, recursive: true);
        }
    }

    [Fact]
    public void Install_KeepsAnExistingPluginVersion_AndOtherDependencies()
    {
        var config = TempDir();
        try
        {
            File.WriteAllText(Path.Combine(config, "package.json"), """{ "dependencies": { "@opencode-ai/plugin": "1.18.25", "left-pad": "1.0.0" } }""");
            VideoToolInstaller.Install(Path.Combine(config, "tool"), VideoToolInstaller.ReadEmbedded());
            var dependencies = JsonNode.Parse(File.ReadAllText(Path.Combine(config, "package.json")))!["dependencies"]!;
            Assert.Equal("1.18.25", (string)dependencies[VideoToolInstaller.PluginPackage]!);
            Assert.Equal("1.0.0", (string)dependencies["left-pad"]!);

            File.WriteAllText(Path.Combine(config, "package.json"), """{ "name": "x" }""");
            VideoToolInstaller.Install(Path.Combine(config, "tool"), VideoToolInstaller.ReadEmbedded());
            var merged = JsonNode.Parse(File.ReadAllText(Path.Combine(config, "package.json")))!;
            Assert.Equal("x", (string)merged["name"]!);
            Assert.NotNull(merged["dependencies"]![VideoToolInstaller.PluginPackage]);
        }
        finally
        {
            Directory.Delete(config, recursive: true);
        }
    }

    [Fact]
    public void Install_BacksUpADifferentVersion_AndRemoveKeepsACopy()
    {
        var config = TempDir();
        try
        {
            var toolDir = Path.Combine(config, "tool");
            Directory.CreateDirectory(toolDir);
            var file = Path.Combine(toolDir, VideoToolInstaller.ToolFileName);
            File.WriteAllText(file, "old version");
            var content = VideoToolInstaller.ReadEmbedded();
            Assert.Equal(ToolState.Different, VideoToolInstaller.GetState(toolDir, content));

            var stamp = new DateTime(2026, 10, 3, 12, 0, 0);
            var notes = VideoToolInstaller.Install(toolDir, content, () => stamp);
            Assert.Equal("old version", File.ReadAllText(file + ".bak-20261003-120000"));
            Assert.Contains(notes, n => n.Contains("previous"));
            Assert.Equal(ToolState.UpToDate, VideoToolInstaller.GetState(toolDir, content));

            Assert.True(VideoToolInstaller.Remove(toolDir, () => stamp));
            Assert.False(File.Exists(file));
            Assert.True(File.Exists(file + ".bak-20261003-120000"));
            Assert.False(VideoToolInstaller.Remove(toolDir));
        }
        finally
        {
            Directory.Delete(config, recursive: true);
        }
    }

    [Fact]
    public void GetState_IgnoresLineEndingDifferences()
    {
        var config = TempDir();
        try
        {
            var toolDir = Path.Combine(config, "tool");
            Directory.CreateDirectory(toolDir);
            File.WriteAllText(Path.Combine(toolDir, VideoToolInstaller.ToolFileName), "a\r\nb\r\n");
            Assert.Equal(ToolState.UpToDate, VideoToolInstaller.GetState(toolDir, "a\nb\n"));
        }
        finally
        {
            Directory.Delete(config, recursive: true);
        }
    }
}

public class FfmpegLocatorTests
{
    private static string TempDir() => Directory.CreateTempSubdirectory("ocff-").FullName;

    private static string Touch(params string[] parts)
    {
        var path = Path.Combine(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void Find_PrefersTheConfiguredPath_ThenPath_ThenWinget()
    {
        var root = TempDir();
        try
        {
            var configured = Touch(root, "cfg", "ffmpeg-custom.exe");
            var onPath = Touch(root, "bin", OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
            var winget = Touch(root, "local", "Microsoft", "WinGet", "Packages", "Gyan.FFmpeg_x", "ffmpeg-9.0-full_build", "bin", "ffmpeg.exe");
            var pathVariable = Path.Combine(root, "bin");
            var local = Path.Combine(root, "local");

            var env = new FakeEnvironment();
            Assert.Equal(onPath, FfmpegLocator.Find(env, pathVariable, local));

            env.User[FfmpegLocator.EnvironmentVariable] = configured;
            Assert.Equal(configured, FfmpegLocator.Find(env, pathVariable, local));

            env.User[FfmpegLocator.EnvironmentVariable] = Path.Combine(root, "missing.exe");
            Assert.Equal(onPath, FfmpegLocator.Find(env, pathVariable, local));

            Assert.Equal(winget, FfmpegLocator.Find(new FakeEnvironment(), Path.Combine(root, "empty"), local));
            Assert.Null(FfmpegLocator.Find(new FakeEnvironment(), Path.Combine(root, "empty"), Path.Combine(root, "nothing")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void FindWingetInstall_PrefersTheLink_AndHandlesMissingFolders()
    {
        var root = TempDir();
        try
        {
            Assert.Null(FfmpegLocator.FindWingetInstall(null));
            Assert.Null(FfmpegLocator.FindWingetInstall(root));
            var package = Touch(root, "Microsoft", "WinGet", "Packages", "Gyan.FFmpeg_x", "ffmpeg-9", "bin", "ffmpeg.exe");
            Assert.Equal(package, FfmpegLocator.FindWingetInstall(root));
            var link = Touch(root, "Microsoft", "WinGet", "Links", "ffmpeg.exe");
            Assert.Equal(link, FfmpegLocator.FindWingetInstall(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

public class OpenCodeServerTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();
        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Bodies.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            return respond(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Check_ReportsKeyAcceptedAndRejected()
    {
        var accepted = new StubHandler(r => r.RequestUri!.AbsolutePath.EndsWith("liveliness") ? Json(HttpStatusCode.OK, "\"ok\"") : Json(HttpStatusCode.OK, "{}"));
        var result = await new OpenCodeServer(new HttpClient(accepted)).CheckAsync(new OpenCodeSettings(), "secret");
        Assert.True(result.Ok);
        Assert.Contains(result.Lines, l => l.Contains("key accepted"));
        Assert.Equal("Bearer secret", accepted.Requests[1].Headers.Authorization!.ToString());
        Assert.Equal("http://192.168.1.31:4000/v1/models", accepted.Requests[1].RequestUri!.ToString());

        var rejected = new StubHandler(r => r.RequestUri!.AbsolutePath.EndsWith("liveliness") ? Json(HttpStatusCode.OK, "\"ok\"") : Json(HttpStatusCode.Unauthorized, "{}"));
        var bad = await new OpenCodeServer(new HttpClient(rejected)).CheckAsync(new OpenCodeSettings(), "wrong");
        Assert.False(bad.Ok);
        Assert.Contains(bad.Lines, l => l.Contains("key rejected"));
    }

    [Fact]
    public async Task Check_ReportsAnUnreachableServer()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("no route"));
        var result = await new OpenCodeServer(new HttpClient(handler)).CheckAsync(new OpenCodeSettings(), "k");
        Assert.False(result.Ok);
        Assert.Contains(result.Lines, l => l.Contains("not reachable"));
    }

    [Fact]
    public async Task TestCompletion_SendsTheModelAndReturnsTheReply()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """{ "choices": [ { "message": { "content": " ok " } } ] }"""));
        var reply = await new OpenCodeServer(new HttpClient(handler)).TestCompletionAsync(new OpenCodeSettings(), "k");
        Assert.Equal("HTTP 200, reply: ok", reply);

        var sent = JsonNode.Parse(handler.Bodies[0])!;
        Assert.Equal("local-coder", (string)sent["model"]!);
        Assert.False((bool)sent["chat_template_kwargs"]!["enable_thinking"]!);

        var failing = new StubHandler(_ => Json(HttpStatusCode.BadRequest, "nope"));
        Assert.StartsWith("HTTP 400", await new OpenCodeServer(new HttpClient(failing)).TestCompletionAsync(new OpenCodeSettings(), "k"));
    }
}
