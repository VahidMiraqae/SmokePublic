using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace GitMyWay;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    // Held for the app's whole lifetime (never disposed) -- a second launch sees createdNew=false
    // and exits instead of opening a second window against the same configs.json and repo tabs.
    private static Mutex? _singleInstanceMutex;

    public App()
    {
        // CommunityToolkit's AsyncRelayCommand lets exceptions escape, unlike the previous
        // Svm.WpfCommon command which swallowed them. Surface them instead of killing the app.
        // Cmd.Run's own timeout no longer throws (see Svm.Common/WinCmd/Cmd.cs -- a timeout is
        // reported the same way as any other command failure, via a failed CommandResult), but
        // this stays as a last-resort net for whatever else escapes.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstanceMutex = new Mutex(true, "GitMyWay-SingleInstance-9F3B1E2A-6C4D-4A1B-9E7A-2B3C4D5E6F70", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("Git My Way is already running.", "Git My Way", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ShowError(e.Exception);
        e.Handled = true;
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        var exception = e.Exception;
        e.SetObserved();
        Dispatcher.InvokeAsync(() => ShowError(exception));
    }

    private static void ShowError(Exception exception)
    {
        MessageBox.Show(exception.ToString(), "Git My Way", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
