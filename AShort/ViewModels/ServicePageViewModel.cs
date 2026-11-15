using System.ComponentModel;
using System.ServiceProcess;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using AShort.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AShort.ViewModels;

public partial class ServicePageViewModel : ObservableObject
{
    private readonly DispatcherTimer _timer;

    [ObservableProperty]
    private bool _isInstalled;

    [ObservableProperty]
    private string _statusText = "Unknown";

    [ObservableProperty]
    private string _detailText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMessageError))]
    private string _message = string.Empty;

    public bool IsMessageError =>
        Message.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
        Message.StartsWith("Could not", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _runAtStartup;

    private bool _loadingStartup;

    public ServicePageViewModel()
    {
        _loadingStartup = true;
        RunAtStartup = StartupRegistration.IsEnabled();
        _loadingStartup = false;

        RefreshState();

        // Keep the displayed state live (covers external changes and slow starts).
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => { if (!IsBusy) RefreshState(); };
        _timer.Start();
    }

    partial void OnRunAtStartupChanged(bool value)
    {
        if (_loadingStartup) return;

        try
        {
            StartupRegistration.SetEnabled(value);
            Message = value
                ? "AShort will run when you sign in to Windows."
                : "AShort will no longer run at Windows startup.";
        }
        catch (Exception ex)
        {
            Message = "Could not update the startup setting: " + ServiceCli.Flatten(ex);
            _loadingStartup = true;
            RunAtStartup = StartupRegistration.IsEnabled();
            _loadingStartup = false;
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        RefreshState();
        Message = "Status refreshed.";
    }

    [RelayCommand]
    private Task Install() => RunElevatedAsync(ServiceCli.InstallArg, "Installing...");

    [RelayCommand]
    private async Task Uninstall()
    {
        if (IsInstalled &&
            System.Windows.MessageBox.Show(
                "Uninstall the Automation Service?\n\nYour jobs, history, and logs are kept. " +
                "Use 'Delete Data' to remove them.",
                "AShort", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        await RunElevatedAsync(ServiceCli.UninstallArg, "Uninstalling...");
    }

    [RelayCommand]
    private async Task DeleteData()
    {
        if (IsInstalled)
        {
            System.Windows.MessageBox.Show(
                "Uninstall the service before deleting its data.",
                "AShort", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (System.Windows.MessageBox.Show(
                "Permanently delete the service's data (all jobs, history, and logs)?\n\n" +
                "This cannot be undone. The service must be uninstalled first.",
                "AShort", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        await RunElevatedAsync(ServiceCli.DeleteDataArg, "Deleting data...");
    }

    [RelayCommand]
    private Task UpdateService() => RunElevatedAsync(ServiceCli.UpdateArg, "Updating...");

    [RelayCommand]
    private Task Start() => RunControlAsync(ServiceManager.Start, ServiceCli.StartArg, "Starting...");

    [RelayCommand]
    private Task Stop() => RunControlAsync(ServiceManager.Stop, ServiceCli.StopArg, "Stopping...");

    [RelayCommand]
    private Task Restart() => RunControlAsync(ServiceManager.Restart, ServiceCli.RestartArg, "Restarting...");

    private async Task RunElevatedAsync(string argument, string progress)
    {
        if (IsBusy) return;
        IsBusy = true;
        Message = progress + " (approve the UAC prompt if it appears)";
        try
        {
            var exitCode = await Task.Run(() => ServiceCli.RunElevated(argument));
            if (exitCode == 0)
            {
                Message = "Operation completed.";
            }
            else
            {
                Message = "Operation failed.";
                System.Windows.MessageBox.Show(
                    ServiceCli.ConsumeLastError() ?? $"The operation failed (exit code {exitCode}).",
                    "AShort", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            Message = "Operation failed: " + ServiceCli.Flatten(ex);
            System.Windows.MessageBox.Show(ServiceCli.Flatten(ex), "AShort", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsBusy = false;
            RefreshState();
        }
    }

    private async Task RunControlAsync(Action action, string elevatedArg, string progress)
    {
        if (IsBusy) return;

        if (!IsInstalled)
        {
            Message = "The service is not installed.";
            RefreshState();
            return;
        }

        IsBusy = true;
        Message = progress;
        try
        {
            await Task.Run(action);
            Message = "Operation completed.";
        }
        catch (Exception ex) when (IsAccessDenied(ex))
        {
            // Not permitted as the normal user: retry elevated (UAC).
            IsBusy = false;
            await RunElevatedAsync(elevatedArg, progress);
            return;
        }
        catch (Exception ex)
        {
            Message = "Operation failed: " + ServiceCli.Flatten(ex);
            System.Windows.MessageBox.Show(ServiceCli.Flatten(ex), "AShort", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsBusy = false;
            RefreshState();
        }
    }

    private static bool IsAccessDenied(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is Win32Exception w32 && w32.NativeErrorCode == 5) return true;
            if (e is UnauthorizedAccessException) return true;
            if (e.Message.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void RefreshState()
    {
        var info = ServiceManager.Query();
        IsInstalled = info.Installed;

        if (!info.Installed)
        {
            StatusText = "Not installed";
            DetailText = "Use Install to set up the Automation Service.";
            return;
        }

        StatusText = info.Status?.ToString() ?? "Unknown";

        var parts = new List<string>();
        if (info.StartType is not null) parts.Add($"Start: {info.StartType}");
        if (!string.IsNullOrWhiteSpace(info.Account)) parts.Add($"Account: {info.Account}");
        if (!string.IsNullOrWhiteSpace(info.ImagePath)) parts.Add($"Path: {info.ImagePath}");
        DetailText = string.Join("\n", parts);
    }
}
