using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Smoke.AiGateway.OpenCode;

public sealed record ServerCheck(bool Ok, IReadOnlyList<string> Lines);

public sealed record VideoTestResult(bool Passed, string Message);

public sealed record ImageTestResult(bool Passed, string Message);

/// <summary>
/// Talks to the gateway the same way opencode would: the liveliness probe, the model list with the
/// key, one chat completion, one video question and one image request. Each test answers honestly
/// with what the server said, so a failure names the status code and the body instead of hiding it.
/// </summary>
public sealed class OpenCodeServer(HttpClient http)
{
    public async Task<ServerCheck> CheckAsync(OpenCodeSettings s, string key, CancellationToken cancel = default)
    {
        var lines = new List<string>();
        var ok = true;

        try
        {
            using var live = await http.GetAsync($"{s.RootUrl}/health/liveliness", cancel);
            lines.Add($"/health/liveliness  HTTP {(int)live.StatusCode}");
            ok &= live.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            lines.Add($"{s.Host}:{s.Port} is not reachable ({e.Message}). Is this machine on the same LAN?");
            return new ServerCheck(false, lines);
        }

        using var models = new HttpRequestMessage(HttpMethod.Get, $"{s.BaseUrl}/models");
        models.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await http.SendAsync(models, cancel);
        lines.Add($"/v1/models          HTTP {(int)response.StatusCode}  ({(response.IsSuccessStatusCode ? "key accepted" : "key rejected")})");
        ok &= response.IsSuccessStatusCode;
        return new ServerCheck(ok, lines);
    }

    public async Task<string> TestCompletionAsync(OpenCodeSettings s, string key, CancellationToken cancel = default)
    {
        var body = new JsonObject
        {
            ["model"] = s.ModelId,
            ["max_tokens"] = 256,
            ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false },
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "Reply with one word: ok" }),
        };
        var (status, text) = await PostChatAsync(s, key, body, cancel);
        if (status != 200) return $"HTTP {status}: {Trim(text)}";
        return $"HTTP 200, reply: {FirstAnswer(text) ?? "(empty)"}";
    }

    public async Task<VideoTestResult> TestVideoAsync(OpenCodeSettings s, string key, string ffmpeg, CancellationToken cancel = default)
    {
        var scratch = Directory.CreateTempSubdirectory("smoke-video-");
        try
        {
            var clip = Path.Combine(scratch.FullName, "test.mp4");
            var start = new ProcessStartInfo(ffmpeg)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var arg in new[]
                     {
                         "-hide_banner", "-loglevel", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=640x360:rate=5:duration=3",
                         "-c:v", "libx264", "-pix_fmt", "yuv420p", clip,
                     })
            {
                start.ArgumentList.Add(arg);
            }

            using (var process = Process.Start(start) ?? throw new InvalidOperationException("ffmpeg could not be started"))
            {
                var errors = await process.StandardError.ReadToEndAsync(cancel);
                await process.WaitForExitAsync(cancel);
                if (process.ExitCode != 0 || !File.Exists(clip)) return new VideoTestResult(false, $"ffmpeg could not create the test clip: {Trim(errors)}");
            }

            var data = Convert.ToBase64String(await File.ReadAllBytesAsync(clip, cancel));
            var body = new JsonObject
            {
                ["model"] = s.ModelId,
                ["max_tokens"] = 200,
                ["temperature"] = 0,
                ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false },
                ["messages"] = new JsonArray(new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonArray(
                        new JsonObject { ["type"] = "text", ["text"] = "Describe this video in one short sentence." },
                        new JsonObject { ["type"] = "video_url", ["video_url"] = new JsonObject { ["url"] = "data:video/mp4;base64," + data } }),
                }),
            };
            var timer = Stopwatch.StartNew();
            var (status, text) = await PostChatAsync(s, key, body, cancel);
            if (status != 200) return new VideoTestResult(false, $"the server rejected the video (HTTP {status}): {Trim(text)}");
            var answer = FirstAnswer(text);
            var tokens = JsonNode.Parse(text)?["usage"]?["prompt_tokens"]?.ToString();
            return string.IsNullOrWhiteSpace(answer)
                ? new VideoTestResult(false, "the server returned no answer for the video")
                : new VideoTestResult(true, $"video accepted: {tokens} prompt tokens, {timer.Elapsed.TotalSeconds:0.0}s, reply: {answer}");
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    public async Task<ImageTestResult> TestImageAsync(OpenCodeSettings s, string key, string size = "256x256", CancellationToken cancel = default)
    {
        var body = new JsonObject
        {
            ["model"] = s.ImageModelId,
            ["prompt"] = "a red cube on a white table, studio photo",
            ["n"] = 1,
            ["size"] = size,
            ["response_format"] = "b64_json",
        };
        var timer = Stopwatch.StartNew();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{s.BaseUrl}/images/generations")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await http.SendAsync(request, cancel);
        var text = await response.Content.ReadAsStringAsync(cancel);
        if (!response.IsSuccessStatusCode)
        {
            var hint = (int)response.StatusCode == 400 && text.Contains("model", StringComparison.OrdinalIgnoreCase)
                ? " (the gateway may not have the " + s.ImageModelId + " model)"
                : "";
            return new ImageTestResult(false, $"the server rejected the request (HTTP {(int)response.StatusCode}){hint}: {Trim(text)}");
        }

        try
        {
            var encoded = JsonNode.Parse(text)?["data"]?.AsArray().FirstOrDefault()?["b64_json"]?.GetValue<string>();
            if (string.IsNullOrEmpty(encoded)) return new ImageTestResult(false, "the server returned no image data");
            var bytes = Convert.FromBase64String(encoded);
            var isPng = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G';
            return isPng
                ? new ImageTestResult(true, $"{size} image generated: {bytes.Length / 1024} KB PNG in {timer.Elapsed.TotalSeconds:0.0}s")
                : new ImageTestResult(false, "the server returned data that is not a PNG image");
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException)
        {
            return new ImageTestResult(false, "the reply could not be read: " + e.Message);
        }
    }

    private async Task<(int Status, string Body)> PostChatAsync(OpenCodeSettings s, string key, JsonObject body, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{s.BaseUrl}/chat/completions")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await http.SendAsync(request, cancel);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancel));
    }

    private static string? FirstAnswer(string json)
    {
        try
        {
            return JsonNode.Parse(json)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>()?.Trim();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Trim(string text) => text.Length <= 300 ? text : text[..300] + "...";
}
