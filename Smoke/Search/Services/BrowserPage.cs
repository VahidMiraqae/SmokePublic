using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Smoke.Services;

namespace Smoke.Search.Services
{
    /// <summary>
    /// Drives a local browser over the DevTools protocol: opens a page and reads a value out of the
    /// rendered dom. This is how the search works, because a plain HTTP GET gets a JavaScript stub from
    /// Google and a bare --dump-dom run gets its captcha page. Only the browser's own protocol is used,
    /// so no extra package is needed.
    /// </summary>
    public static class BrowserPage
    {
        /// <summary>
        /// Opens the page, waits until the address contains the marker and the page has loaded, then returns
        /// what the script evaluates to there. An empty string means it did not work.
        /// </summary>
        public static async Task<string> EvaluateAsync(string url, string marker, string script, TimeSpan budget, CancellationToken cancellation)
        {
            string? browser = BrowserLocator.Find();
            if (browser is null) return string.Empty;

            // A fresh profile folder: a second chrome.exe joins the instance that is already running and does nothing.
            string profile = Path.Combine(Path.GetTempPath(), "smoke-search-" + Guid.NewGuid().ToString("N"));
            var start = new ProcessStartInfo(browser)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
            };
            foreach (string argument in BrowserArguments(profile)) start.ArgumentList.Add(argument);

            using var process = new Process { StartInfo = start };
            using var timeout = new CancellationTokenSource(budget);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, timeout.Token);
            try
            {
                if (!process.Start()) return string.Empty;
                string devtools = await DevToolsSocketAsync(process, linked.Token).ConfigureAwait(false);
                if (devtools.Length == 0) return string.Empty;

                int next = 0;
                using var browserSocket = new ClientWebSocket();
                await browserSocket.ConnectAsync(new Uri(devtools), linked.Token).ConfigureAwait(false);
                string targetId = await TargetIdAsync(browserSocket, ++next, linked.Token).ConfigureAwait(false);
                if (targetId.Length == 0) return string.Empty;

                using var page = new ClientWebSocket();
                await page.ConnectAsync(new Uri(devtools.Split("/devtools/")[0] + "/devtools/page/" + targetId), linked.Token).ConfigureAwait(false);

                await AskAsync(page, ++next, "Page.enable", null, linked.Token).ConfigureAwait(false);
                // Google answers a page that admits being automated with its captcha, so the flag is removed
                // before any script of the page runs.
                await AskAsync(page, ++next, "Page.addScriptToEvaluateOnNewDocument",
                    new { source = "Object.defineProperty(navigator, 'webdriver', { get: () => undefined });" }, linked.Token).ConfigureAwait(false);
                await AskAsync(page, ++next, "Page.navigate", new { url }, linked.Token).ConfigureAwait(false);

                // The first page is about:blank, so ask for its state until the results are really there.
                const string stateScript = "document.readyState + '|' + location.href + '|' + document.querySelectorAll('#search h3, #rhs h3, div.g h3').length";
                for (int attempt = 0; attempt < 40 && !linked.Token.IsCancellationRequested; attempt++)
                {
                    string state = await ScriptAsync(page, ++next, stateScript, linked.Token).ConfigureAwait(false);
                    string[] parts = state.Split('|');
                    if (parts.Length == 3 && parts[1].Contains(marker)
                        && parts[0] == "complete" && int.TryParse(parts[2], out int found) && found > 0)
                        break;
                    await Task.Delay(TimeSpan.FromMilliseconds(400), linked.Token).ConfigureAwait(false);
                }

                return await ScriptAsync(page, ++next, script, linked.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or WebSocketException
                        or FormatException or JsonException or IOException or InvalidOperationException)
            {
                ErrorLog.WriteOnce("search browser", ex);
                return string.Empty;
            }
            finally
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
                try { Directory.Delete(profile, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// Waits for the browser to write its DevTools address to the log. --remote-debugging-port=0 lets
        /// the browser choose a free port, so nothing has to be reserved in advance.
        /// </summary>
        private static async Task<string> DevToolsSocketAsync(Process process, CancellationToken cancellation)
        {
            while (!cancellation.IsCancellationRequested)
            {
                string? line = await process.StandardError.ReadLineAsync(cancellation).ConfigureAwait(false);
                if (line is null) continue;
                int start = line.IndexOf("ws://", StringComparison.Ordinal);
                if (start >= 0) return line[start..].Trim();
            }

            return string.Empty;
        }

        /// <summary>Asks the browser for a page to work in; a headless browser has none in its list yet.</summary>
        private static async Task<string> TargetIdAsync(ClientWebSocket socket, int id, CancellationToken cancellation)
        {
            JsonElement created = await AskAsync(socket, id, "Target.createTarget", new { url = "about:blank" }, cancellation).ConfigureAwait(false);
            return created.ValueKind == JsonValueKind.Object && created.TryGetProperty("targetId", out JsonElement target)
                ? target.GetString() ?? string.Empty
                : string.Empty;
        }

        private static IEnumerable<string> BrowserArguments(string profile) =>
        [
            // The automation flag is what keeps Google from answering with its captcha page.
            "--headless=new",
            "--disable-blink-features=AutomationControlled",
            // The browser picks a free port, and only this process connects to it. --remote-allow-origins
            // is deliberately left out: with it, any other program or any web page on this machine could
            // drive this browser while the search runs.
            "--remote-debugging-port=0",
            "--disable-gpu",
            "--disable-background-networking",
            "--disable-crash-reporter",
            "--disable-extensions",
            "--disable-sync",
            "--no-first-run",
            "--no-default-browser-check",
            "--metrics-recording-only",
            "--mute-audio",
            "--window-size=1366,900",
            $"--user-data-dir={profile}",
            $"--user-agent={GoogleSearch.UserAgent}",
            "about:blank",
        ];

        /// <summary>Sends one command and waits for the answer with the same id, ignoring what the page reports.</summary>
        private static async Task<JsonElement> AskAsync(ClientWebSocket socket, int id, string method, object? @params, CancellationToken cancellation)
        {
            string payload = JsonSerializer.Serialize(new { id, method, @params });
            await socket.SendAsync(Encoding.UTF8.GetBytes(payload), WebSocketMessageType.Text, true, cancellation).ConfigureAwait(false);

            var buffer = new byte[64 * 1024];
            var body = new StringBuilder();
            while (true)
            {
                WebSocketReceiveResult part = await socket.ReceiveAsync(buffer, cancellation).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) return default;
                body.Append(Encoding.UTF8.GetString(buffer, 0, part.Count));
                if (!part.EndOfMessage) continue;

                using JsonDocument answer = JsonDocument.Parse(body.ToString());
                body.Clear();
                if (answer.RootElement.TryGetProperty("id", out JsonElement answerId) && answerId.GetInt32() == id)
                    return answer.RootElement.TryGetProperty("result", out JsonElement result) ? result.Clone() : default;
            }
        }

        /// <summary>Evaluates the expression in the page and returns its text, or empty when the page refused.</summary>
        private static async Task<string> ScriptAsync(ClientWebSocket socket, int id, string expression, CancellationToken cancellation)
        {
            JsonElement answer = await AskAsync(socket, id, "Runtime.evaluate",
                new { expression, returnByValue = true, awaitPromise = true }, cancellation).ConfigureAwait(false);
            if (answer.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return string.Empty;
            if (answer.TryGetProperty("exceptionDetails", out _)) return string.Empty;
            if (!answer.TryGetProperty("result", out JsonElement value)) return string.Empty;
            return value.TryGetProperty("value", out JsonElement text) ? text.ToString() : string.Empty;
        }
    }
}
