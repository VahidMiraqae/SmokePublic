using Svm.Common.WinrarInCSharp;
using System.Diagnostics;
using System.IO;

namespace FastToobar.Buttons;

public class SqlMr
{
    //public static async Task MakeMr()
    //{
    //    var workingDirectory = @"C:\Users\Vahid\Desktop\notes\V2\sources\RTProSql";

    //    var stdout = await GetGitStatusResult(workingDirectory);

    //    var parsed = GitStatusParser.Parse(stdout);

    //    var paths = parsed.Sections.Values.SelectMany(a => a.Select(b => b.Path)).ToList();

    //    var destDirectory = @"C:\Users\Vahid\Desktop\SQL Changes";

    //    EnsureSqlChangesDirectoryExists(destDirectory);

    //    IncludeSqlLogFile(destDirectory);

    //    CopyNewAndChangedFiles(workingDirectory, paths, destDirectory);

    //    await MakeRarFile(destDirectory);
    //}

    static async Task<string> GetGitStatusResult(string workingDirectory)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = "status",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory
        };

        using var proc = new Process { StartInfo = psi };
        proc.Start();

        // Read asynchronously to avoid deadlocks on large output
        string stdout = await proc.StandardOutput.ReadToEndAsync();
        string stderr = await proc.StandardError.ReadToEndAsync();

        proc.WaitForExit();
        return stdout;
    }

    static void IncludeSqlLogFile(string destDirectory)
    {
        var sqlLogFileName = "log.sql";
        var logFilePath = Path.Combine(Path.GetDirectoryName(destDirectory), sqlLogFileName);
        if (!File.Exists(logFilePath))
        {
            File.WriteAllText(logFilePath, "");
        }

        if (new FileInfo(logFilePath).Length > 0 && !string.IsNullOrWhiteSpace(File.ReadAllText(logFilePath)))
        {
            File.Copy(logFilePath, Path.Combine(destDirectory, sqlLogFileName));
        }
    }

    static void EnsureSqlChangesDirectoryExists(string destDirectory)
    {
        if (Directory.Exists(destDirectory))
        {
            Directory.Delete(destDirectory, true);
        }
        Directory.CreateDirectory(destDirectory);
    }

    static void CopyNewAndChangedFiles(string workingDirectory, List<string> paths, string destDirectory)
    {
        foreach (var item in paths)
        {
            var filePath = Path.Combine(workingDirectory, item.Replace('/', Path.DirectorySeparatorChar));
            var fileName = Path.GetFileName(filePath);
            var destFilePath = Path.Combine(destDirectory, fileName);
            File.Copy(filePath, destFilePath);
        }
    }

    static async Task MakeRarFile(string destDirectory)
    {
        string rarExe = @"C:\Program Files\WinRAR\rar.exe";
        string sourceFolder = destDirectory;
        string outArchive = Path.Combine(destDirectory, "sql.rar");
        string password = null; // or "MySecret"

        // Ensure directories exist
        Directory.CreateDirectory(Path.GetDirectoryName(outArchive));

        var win = new WinRarAgent(rarExe);
        int exitCode = await win.CreateArchiveAsync(outArchive, sourceFolder, password);
        Console.WriteLine($"WinRAR returned exit code {exitCode}");
    }
}
