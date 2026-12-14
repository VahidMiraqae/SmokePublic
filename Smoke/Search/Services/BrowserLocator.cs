using System;
using System.IO;
using System.Linq;

namespace Smoke.Search.Services
{
    /// <summary>
    /// Finds a browser that can render a search page. The search needs one: Google answers a plain
    /// HTTP GET with a JavaScript stub, and it answers the default headless user agent with a captcha.
    /// SMOKE_BROWSER_PATH wins, then the Chromium that Playwright installed, then Chrome and Edge.
    /// </summary>
    public static class BrowserLocator
    {
        public static string? Find()
        {
            string? configured = Environment.GetEnvironmentVariable("SMOKE_BROWSER_PATH");
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;

            string? playwright = FindPlaywrightChromium();
            if (playwright is not null) return playwright;

            foreach (string path in StandardPaths())
                if (File.Exists(path)) return path;

            return null;
        }

        /// <summary>The newest chromium-&lt;number&gt; folder that Playwright downloaded.</summary>
        private static string? FindPlaywrightChromium()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ms-playwright");
            if (!Directory.Exists(root)) return null;

            try
            {
                return Directory.GetDirectories(root, "chromium-*")
                    .OrderByDescending(dir => Number(dir))
                    .Select(dir => Path.Combine(dir, "chrome-win64", "chrome.exe"))
                    .Concat(Directory.GetDirectories(root, "chromium-*")
                        .OrderByDescending(dir => Number(dir))
                        .Select(dir => Path.Combine(dir, "chrome-win", "chrome.exe")))
                    .FirstOrDefault(File.Exists);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static int Number(string directory) =>
            int.TryParse(Path.GetFileName(directory).Split('-').LastOrDefault(), out int value) ? value : 0;

        private static string[] StandardPaths()
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            return
            [
                Path.Combine(programFiles, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(programFilesX86, "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(programFilesX86, "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(programFiles, "Microsoft", "Edge", "Application", "msedge.exe"),
            ];
        }
    }
}
