using System.Diagnostics;
using System.IO;

namespace AShort.Hoster.Services
{
    public class GitInfoProvider : IGitInfoProvider
    {
        public (string Branch, string Commit, string Message)? GetInfo(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return null;

            string branch = RunGit(directory!, "rev-parse --abbrev-ref HEAD")?.Trim() ?? string.Empty;
            string commit = RunGit(directory!, "rev-parse --short HEAD")?.Trim() ?? string.Empty;
            string message = FirstNonEmptyLine(RunGit(directory!, "log -1 --format=%B"));

            if (string.IsNullOrEmpty(branch) && string.IsNullOrEmpty(commit) && string.IsNullOrEmpty(message))
                return null;

            return (branch, commit, message);
        }

        private static string FirstNonEmptyLine(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            foreach (string line in text.Replace("\r", string.Empty).Split('\n'))
                if (!string.IsNullOrWhiteSpace(line))
                    return line.Trim();

            return string.Empty;
        }

        private static string? RunGit(string directory, string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo("git", $"-C \"{directory}\" {arguments}")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using var process = Process.Start(psi);
                if (process == null) return null;

                string stdout = process.StandardOutput.ReadToEnd();
                process.StandardError.ReadToEnd();
                if (!process.WaitForExit(5000))
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    return null;
                }

                return process.ExitCode == 0 ? stdout : null;
            }
            catch
            {
                return null;
            }
        }
    }
}
