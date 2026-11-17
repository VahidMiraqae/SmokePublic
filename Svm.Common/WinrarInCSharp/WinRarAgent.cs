using System.Diagnostics;

namespace Svm.Common.WinrarInCSharp;

public class WinRarAgent(string rarExePath)
{
    public static WinRarAgent? Create(string rarExePath)
    {
        if (File.Exists(rarExePath))
        {
            return new WinRarAgent(rarExePath);
        }
        return null;
    }
    /// <summary>
    /// Create a RAR archive by calling WinRAR's rar.exe.
    /// </summary>
    /// <param name="rarExePath">Full path to rar.exe (e.g. C:\Program Files\WinRAR\rar.exe).</param>
    /// <param name="archivePath">Full output archive path (e.g. C:\out\archive.rar).</param>
    /// <param name="sourceFolder">Folder whose contents will be archived (archive contents will be the files/folders inside this folder).</param>
    /// <param name="password">Optional password, null/empty for none.</param>
    /// <returns>Exit code from rar.exe. Check stderr for errors.</returns>
    public async Task<int> CreateArchiveAsync(string archivePath, string sourceFolder, string? password = null)
    {
        if (string.IsNullOrWhiteSpace(archivePath)) throw new ArgumentNullException(nameof(archivePath));
        if (string.IsNullOrWhiteSpace(sourceFolder)) throw new ArgumentNullException(nameof(sourceFolder));

        // Ensure we archive the contents of the folder, not the folder itself:
        // use sourceFolder\* as the input path
        string filesArgument = $"{QuotePath(PathCombineEnsureTrailingWildcard(sourceFolder))}";

        // Build arguments:
        // a - add, -r recurse, -m5 max compression, -ep1 exclude base folder from stored paths
        string args = $"a -r -m5 -ep1 {QuotePath(archivePath)} {filesArgument}";

        if (!string.IsNullOrEmpty(password))
        {
            // no space between -p and password
            args += $" -p{EscapeArg(password)}";
        }

        var psi = new ProcessStartInfo
        {
            FileName = rarExePath,
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            // WorkingDirectory optional; using sourceFolder sometimes helps with relative paths
            WorkingDirectory = sourceFolder
        };

        using var proc = new Process { StartInfo = psi };

        proc.Start();
        string stdout = await proc.StandardOutput.ReadToEndAsync();
        string stderr = await proc.StandardError.ReadToEndAsync();
        proc.WaitForExit();

        // For debugging/logging you can inspect stdout/stderr
        Console.WriteLine("WinRAR stdout:");
        Console.WriteLine(stdout);
        if (!string.IsNullOrEmpty(stderr))
        {
            Console.Error.WriteLine("WinRAR stderr:");
            Console.Error.WriteLine(stderr);
        }

        return proc.ExitCode;
    }

    private static string QuotePath(string path)
    {
        return $"\"{path}\"";
    }

    private static string EscapeArg(string arg)
    {
        // Basic escaping for switches like -p; avoid quotes inside password argument.
        return arg.Replace("\"", "\\\"");
    }

    private static string PathCombineEnsureTrailingWildcard(string folder)
    {
        // If folder already ends with \* or /*, keep it, else append \*
        if (string.IsNullOrEmpty(folder)) return "*";
        if (folder.EndsWith("*")) return folder;
        // Remove any trailing directory separators then append \*
        string trimmed = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed + Path.DirectorySeparatorChar + "*";
    }
}