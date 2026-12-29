using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using Smoke.AiGateway.OpenCode;
using Xunit;

namespace Smoke.Tests.OpenCode;

public class ImageToolInstallerTests
{
    private static string TempDir() => Directory.CreateTempSubdirectory("ocimg-").FullName;

    [Fact]
    public void EmbeddedImageTool_IsTheGenerateImageTool()
    {
        var tool = VideoToolInstaller.ReadEmbedded(VideoToolInstaller.ImageToolFileName);
        Assert.Contains("images/generations", tool);
        Assert.Contains("b64_json", tool);
        Assert.Contains("local-image", tool);
        Assert.Contains("{env:", tool);
        Assert.DoesNotContain("\r", tool);
        Assert.NotEqual(VideoToolInstaller.ReadEmbedded(), tool);
    }

    [Fact]
    public void ImageTool_InstallsNextToTheVideoTool_WithoutTouchingIt()
    {
        var config = TempDir();
        try
        {
            var toolDir = Path.Combine(config, "tool");
            VideoToolInstaller.Install(toolDir, VideoToolInstaller.ReadEmbedded());
            var video = File.ReadAllText(Path.Combine(toolDir, VideoToolInstaller.ToolFileName));

            var image = VideoToolInstaller.ReadEmbedded(VideoToolInstaller.ImageToolFileName);
            Assert.Equal(ToolState.NotInstalled, VideoToolInstaller.GetState(toolDir, image, VideoToolInstaller.ImageToolFileName));
            VideoToolInstaller.Install(toolDir, image, fileName: VideoToolInstaller.ImageToolFileName);

            Assert.Equal(ToolState.UpToDate, VideoToolInstaller.GetState(toolDir, image, VideoToolInstaller.ImageToolFileName));
            Assert.Equal(ToolState.UpToDate, VideoToolInstaller.GetState(toolDir, VideoToolInstaller.ReadEmbedded()));
            Assert.Equal(video, File.ReadAllText(Path.Combine(toolDir, VideoToolInstaller.ToolFileName)));
            Assert.Equal(new[] { "describe_video.ts", "generate_image.ts" }, Directory.GetFiles(toolDir).Select(Path.GetFileName).OrderBy(n => n).ToArray());
        }
        finally
        {
            Directory.Delete(config, recursive: true);
        }
    }

    [Fact]
    public void ImageTool_BacksUpItsOwnFile_AndRemoveOnlyTouchesIt()
    {
        var config = TempDir();
        try
        {
            var toolDir = Path.Combine(config, "tool");
            Directory.CreateDirectory(toolDir);
            var file = Path.Combine(toolDir, VideoToolInstaller.ImageToolFileName);
            File.WriteAllText(file, "old image tool");
            File.WriteAllText(Path.Combine(toolDir, VideoToolInstaller.ToolFileName), "video tool");
            var image = VideoToolInstaller.ReadEmbedded(VideoToolInstaller.ImageToolFileName);
            Assert.Equal(ToolState.Different, VideoToolInstaller.GetState(toolDir, image, VideoToolInstaller.ImageToolFileName));

            var stamp = new DateTime(2026, 10, 4, 9, 30, 0);
            var notes = VideoToolInstaller.Install(toolDir, image, () => stamp, VideoToolInstaller.ImageToolFileName);
            Assert.Equal("old image tool", File.ReadAllText(file + ".bak-20261004-093000"));
            Assert.Contains(notes, n => n.Contains("generate_image.ts"));

            Assert.True(VideoToolInstaller.Remove(toolDir, () => stamp, VideoToolInstaller.ImageToolFileName));
            Assert.False(File.Exists(file));
            Assert.Equal("video tool", File.ReadAllText(Path.Combine(toolDir, VideoToolInstaller.ToolFileName)));
            Assert.False(VideoToolInstaller.Remove(toolDir, null, VideoToolInstaller.ImageToolFileName));
        }
        finally
        {
            Directory.Delete(config, recursive: true);
        }
    }
}

public class ImageServerTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = new();
        public List<Uri> Urls { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Bodies.Add(body);
            Urls.Add(request.RequestUri!);
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string PngReply()
    {
        var png = new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6 };
        return $$"""{ "data": [ { "b64_json": "{{Convert.ToBase64String(png)}}" } ] }""";
    }

    [Fact]
    public async Task TestImage_SendsTheImageModelAndAcceptsAPng()
    {
        var handler = new StubHandler((_, _) => Json(HttpStatusCode.OK, PngReply()));
        var result = await new OpenCodeServer(new HttpClient(handler)).TestImageAsync(new OpenCodeSettings(), "secret");

        Assert.True(result.Passed, result.Message);
        Assert.Contains("256x256", result.Message);
        Assert.Equal("http://192.168.1.31:4000/v1/images/generations", handler.Urls[0].ToString());
        Assert.Contains("\"model\":\"local-image\"", handler.Bodies[0]);
        Assert.Contains("\"size\":\"256x256\"", handler.Bodies[0]);
        Assert.Contains("\"response_format\":\"b64_json\"", handler.Bodies[0]);
    }

    [Fact]
    public async Task TestImage_ReportsAMissingModelWithAHint()
    {
        var handler = new StubHandler((_, _) => Json(HttpStatusCode.BadRequest, """{"error":"model local-image not found"}"""));
        var result = await new OpenCodeServer(new HttpClient(handler)).TestImageAsync(new OpenCodeSettings(), "k");
        Assert.False(result.Passed);
        Assert.Contains("HTTP 400", result.Message);
        Assert.Contains("local-image", result.Message);
        Assert.Contains("may not have", result.Message);
    }

    [Theory]
    [InlineData("""{ "data": [] }""", "no image data")]
    [InlineData("""{ "data": [ { "b64_json": "AAAAAAAAAAAAAAAA" } ] }""", "not a PNG")]
    [InlineData("""{ "data": [ { "b64_json": "***not base64***" } ] }""", "could not be read")]
    [InlineData("not json", "could not be read")]
    public async Task TestImage_RejectsReplyBodiesThatAreNotAPng(string body, string expected)
    {
        var handler = new StubHandler((_, _) => Json(HttpStatusCode.OK, body));
        var result = await new OpenCodeServer(new HttpClient(handler)).TestImageAsync(new OpenCodeSettings(), "k");
        Assert.False(result.Passed);
        Assert.Contains(expected, result.Message);
    }
}
