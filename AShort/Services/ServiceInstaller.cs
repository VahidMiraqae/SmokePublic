using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.ServiceProcess;

namespace AShort.Services;

/// <summary>
/// Installs, removes, and updates the AutomationService Windows service.
/// These operations are privileged and are expected to run inside an
/// elevated AShort instance (see <see cref="ServiceCli"/>).
/// </summary>
public static class ServiceInstaller
{
    public const string ServiceName = "AutomationService";
    public const string DisplayName = "Automation Service";

    /// <summary>Binaries shipped next to AShort (published by publish.ps1).</summary>
    /// <remarks>
    /// Uses the real executable directory, not AppContext.BaseDirectory: in a
    /// single-file publish the latter points to a temporary extraction folder,
    /// so the sibling AutomationService folder would not be found.
    /// </remarks>
    public static string SourceDir => Path.Combine(AppDirectory, "AutomationService");

    private static string AppDirectory =>
        Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    /// <summary>Stable install location, decoupled from the publish folder.</summary>
    public static string ServiceDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "AShort", "AutomationService");

    public static bool IsInstalled()
    {
        try
        {
            return ServiceController.GetServices()
                .Any(s => string.Equals(s.ServiceName, ServiceName, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    public static void Install(string account, string password)
    {
        if (!Directory.Exists(SourceDir))
            throw new InvalidOperationException(
                $"Service binaries not found at '{SourceDir}'. Publish AShort (which now includes AutomationService) first.");

        LsaRights.GrantLogonAsService(account);

        if (IsInstalled())
        {
            TryStop();
            RunSc($"delete {ServiceName}");
        }

        CopyDirectory(SourceDir, ServiceDir);

        var exePath = Path.Combine(ServiceDir, "AutomationService.exe");
        var binPath = $"\"{exePath}\" --contentRoot \"{ServiceDir}\"";
        var accountRef = account.Contains('\\') ? account : $".\\{account}";

        RunSc($"create {ServiceName} binPath= \"{binPath}\" start= auto obj= \"{accountRef}\" password= \"{password}\" DisplayName= \"{DisplayName}\"");

        // Allow the interactive user to start/stop without elevation.
        GrantServiceControl(CurrentUserAccount());

        Start();
    }

    public static void Update()
    {
        if (!IsInstalled())
            throw new InvalidOperationException("The Automation Service is not installed.");

        TryStop();
        CopyDirectory(SourceDir, ServiceDir);
        Start();
    }

    /// <summary>
    /// Removes the service registration and binaries, but preserves the data
    /// (automation.db and logs). Use <see cref="DeleteData"/> to remove data.
    /// </summary>
    public static void Uninstall()
    {
        if (IsInstalled())
        {
            TryStop();
            RunSc($"delete {ServiceName}");
        }

        DeleteBinaries(ServiceDir);
    }

    /// <summary>Permanently deletes the service's data (database and logs).</summary>
    public static void DeleteData()
    {
        try
        {
            if (Directory.Exists(ServiceDir)) Directory.Delete(ServiceDir, true);
        }
        catch
        {
            // Leftover files are harmless.
        }
    }

    /// <summary>
    /// Deletes everything under the service folder except the preserved data
    /// (SQLite database files and the logs directory).
    /// </summary>
    private static void DeleteBinaries(string dir)
    {
        if (!Directory.Exists(dir)) return;

        foreach (var file in Directory.GetFiles(dir))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith("automation.db", StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Delete(file); } catch { }
        }

        foreach (var sub in Directory.GetDirectories(dir))
        {
            if (string.Equals(Path.GetFileName(sub), "logs", StringComparison.OrdinalIgnoreCase)) continue;
            try { Directory.Delete(sub, true); } catch { }
        }
    }

    public static void Start()
    {
        using var c = new ServiceController(ServiceName);
        if (c.Status != ServiceControllerStatus.Running)
        {
            c.Start();
            c.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
        }
    }

    public static void Stop()
    {
        using var c = new ServiceController(ServiceName);
        if (c.Status != ServiceControllerStatus.Stopped)
        {
            c.Stop();
            c.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
        }
    }

    private static string CurrentUserAccount() =>
        $"{Environment.UserDomainName}\\{Environment.UserName}";

    /// <summary>
    /// Adds an ACE granting the account SERVICE_START / SERVICE_STOP (and the
    /// query rights needed to wait on status) to the service's DACL, preserving
    /// the existing entries.
    /// </summary>
    private static void GrantServiceControl(string account)
    {
        var sid = ((SecurityIdentifier)new NTAccount(account)
            .Translate(typeof(SecurityIdentifier))).Value;

        // CC = query status, LC = query config, RP = start, WP = stop.
        var ace = $"(A;;CCLCRPWP;;;{sid})";

        var sddl = RunCapture("sc.exe", $"sdshow {ServiceName}").Trim();
        if (string.IsNullOrWhiteSpace(sddl)) return;
        if (sddl.Contains(ace, StringComparison.OrdinalIgnoreCase)) return;

        var saclIndex = sddl.IndexOf("S:", StringComparison.Ordinal);
        var newSddl = saclIndex >= 0
            ? sddl.Insert(saclIndex, ace)
            : sddl + ace;

        RunSc($"sdset {ServiceName} \"{newSddl}\"");
    }

    private static void TryStop()
    {
        try { Stop(); } catch { /* best effort */ }
    }

    private static void RunSc(string arguments) => Run("sc.exe", arguments);

    private static void Run(string file, string arguments)
    {
        var stdout = RunCapture(file, arguments, out var stderr, out var exitCode);
        if (exitCode != 0)
            throw new InvalidOperationException($"{file} failed ({exitCode}): {stdout} {stderr}".Trim());
    }

    private static string RunCapture(string file, string arguments) =>
        RunCapture(file, arguments, out _, out _);

    private static string RunCapture(string file, string arguments, out string stderr, out int exitCode)
    {
        var psi = new ProcessStartInfo(file, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start {file}.");

        var stdout = process.StandardOutput.ReadToEnd();
        stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        exitCode = process.ExitCode;
        return stdout;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(dir.Replace(source, destination));

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(file, file.Replace(source, destination), overwrite: true);
    }
}
