using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace AShort.Services;

/// <summary>
/// Runs privileged service operations inside an elevated AShort instance.
/// The non-elevated app relaunches itself with these arguments and waits for
/// the exit code.
/// </summary>
public static class ServiceCli
{
    public const string InstallArg = "--service-install";
    public const string UninstallArg = "--service-uninstall";
    public const string UpdateArg = "--service-update";
    public const string StartArg = "--service-start";
    public const string StopArg = "--service-stop";
    public const string RestartArg = "--service-restart";
    public const string DeleteDataArg = "--service-delete-data";

    private const string LogFileName = "service-cli.log";

    public static bool IsServiceCliArg(string arg) =>
        arg is InstallArg or UninstallArg or UpdateArg or StartArg or StopArg or RestartArg or DeleteDataArg;

    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>
    /// Relaunches AShort elevated with the given argument and waits for it to finish.
    /// Returns the exit code (0 = success).
    /// </summary>
    public static int RunElevated(string argument)
    {
        var exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine the AShort executable path.");

        var psi = new ProcessStartInfo(exePath, argument)
        {
            UseShellExecute = true,
            Verb = "runas"
        };

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to launch the elevated helper.");

        process.WaitForExit();
        return process.ExitCode;
    }

    // Per-user folder: the install folder may not be writable. The elevated helper runs as the
    // same user (UAC consent, not a different account), so both sides resolve the same path.
    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AShort", LogFileName);

    /// <summary>Reads and clears the last error written by an elevated run.</summary>
    public static string? ConsumeLastError()
    {
        try
        {
            var path = LogPath;
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path).Trim();
            File.Delete(path);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Executes a service operation in this (elevated) process.</summary>
    public static int Execute(string argument)
    {
        try
        {
            switch (argument)
            {
                case InstallArg:
                    var (account, password) = CredentialPrompt.Ask();
                    if (account is null)
                        return Fail("Install cancelled: no credentials provided.");
                    ServiceInstaller.Install(account, password!);
                    break;

                case UninstallArg:
                    ServiceInstaller.Uninstall();
                    break;

                case UpdateArg:
                    ServiceInstaller.Update();
                    break;

                case StartArg:
                    ServiceManager.Start();
                    break;

                case StopArg:
                    ServiceManager.Stop();
                    break;

                case RestartArg:
                    ServiceManager.Restart();
                    break;

                case DeleteDataArg:
                    ServiceInstaller.DeleteData();
                    break;
            }

            return 0;
        }
        catch (Exception ex)
        {
            return Fail(Flatten(ex));
        }
    }

    /// <summary>Joins an exception and all its inner exceptions into one line.</summary>
    public static string Flatten(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (!string.IsNullOrWhiteSpace(e.Message)) parts.Add(e.Message.Trim());
        }
        return string.Join(" -> ", parts);
    }

    private static int Fail(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.WriteAllText(LogPath, message);
        }
        catch
        {
            // Best effort.
        }

        return 1;
    }
}
