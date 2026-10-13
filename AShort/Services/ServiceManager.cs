using System.ServiceProcess;
using Microsoft.Win32;

namespace AShort.Services;

/// <summary>
/// Reads and controls the AutomationService Windows service.
/// Install/uninstall are privileged operations performed by an elevated
/// AShort instance (see <see cref="ServiceCli"/>).
/// </summary>
public static class ServiceManager
{
    public const string ServiceName = "AutomationService";

    public record ServiceInfo(
        bool Installed,
        ServiceControllerStatus? Status,
        string? ImagePath,
        string? Account,
        string? StartType);

    public static bool IsInstalled() => Query().Installed;

    public static ServiceControllerStatus? GetStatus() => Query().Status;

    public static ServiceInfo Query()
    {
        bool installed;
        try
        {
            installed = ServiceController.GetServices()
                .Any(s => string.Equals(s.ServiceName, ServiceName, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            installed = false;
        }

        ServiceControllerStatus? status = null;
        string? imagePath = null;
        string? account = null;
        string? startType = null;

        if (installed)
        {
            try
            {
                using var controller = new ServiceController(ServiceName);
                status = controller.Status;
            }
            catch
            {
                // Status unavailable; leave null.
            }

            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(
                    $@"SYSTEM\CurrentControlSet\Services\{ServiceName}");
                if (key is not null)
                {
                    imagePath = key.GetValue("ImagePath") as string;
                    account = key.GetValue("ObjectName") as string;
                    startType = key.GetValue("Start") switch
                    {
                        2 => "Automatic",
                        3 => "Manual",
                        4 => "Disabled",
                        _ => null
                    };
                }
            }
            catch
            {
                // Registry read is best effort.
            }
        }

        return new ServiceInfo(installed, status, imagePath, account, startType);
    }

    public static void Start()
    {
        using var controller = new ServiceController(ServiceName);
        if (controller.Status != ServiceControllerStatus.Running)
        {
            controller.Start();
            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
        }
    }

    public static void Stop()
    {
        using var controller = new ServiceController(ServiceName);
        if (controller.Status != ServiceControllerStatus.Stopped)
        {
            controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
        }
    }

    public static void Restart()
    {
        using var controller = new ServiceController(ServiceName);
        if (controller.Status != ServiceControllerStatus.Stopped)
        {
            controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
        }
        controller.Start();
        controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
    }
}
