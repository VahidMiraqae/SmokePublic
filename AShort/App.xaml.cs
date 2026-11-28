using System.IO;
using System.Threading;
using System.Windows;
using AShort.Services;
using AShort.Web;

namespace AShort;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "AShort.SingleInstance";

    private Mutex? _singleInstanceMutex;
    private MainWindow? _mainWindow;
    private WebHost? _webHost;
    private string? _startupError;
    private bool _ownsMutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Elevated helper mode: run a privileged service operation and exit.
        var cliArg = e.Args.FirstOrDefault(ServiceCli.IsServiceCliArg);
        if (cliArg is not null)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var exitCode = ServiceCli.Execute(cliArg);
            Environment.Exit(exitCode);
            return;
        }

        ProtocolRegistration.Register();

        var protocolArg = e.Args.FirstOrDefault(a =>
            a.StartsWith($"{ToastService.ProtocolScheme}://", StringComparison.OrdinalIgnoreCase));

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isNewInstance);

        _ownsMutex = isNewInstance;

        if (!isNewInstance)
        {
            // Another instance owns the API. Still allow opening a message window.
            if (protocolArg != null)
            {
                var messageId = ExtractMessageId(protocolArg);
                if (!string.IsNullOrWhiteSpace(messageId))
                {
                    var window = new MessageWindow(messageId);
                    window.Closed += (_, _) => Shutdown();
                    window.Show();
                    return;
                }
            }

            Shutdown();
            return;
        }

        // First instance: start the embedded web host.
        _ = System.Threading.Tasks.Task.Run(AShort.Services.ToastStore.Cleanup);

        _webHost = new WebHost();
        try
        {
            await _webHost.StartAsync();
        }
        catch (Exception ex)
        {
            _startupError =
                $"The AShort API could not start on {WebHost.BaseUrl}. " +
                $"Another program may already be using port {WebHost.Port}. " +
                $"Details: {ex.Message}";
            WriteErrorLog(ex);
        }

        AShort.Data.ClipboardHistory.Start();
        AShort.Data.TodoReminders.Start();
        AShort.Data.PrayerIndicators.Start();

        // Start in the tray: the window stays hidden until opened from the tray icon.
        _mainWindow = new MainWindow();

        if (_startupError is not null)
        {
            _mainWindow.NotifyError(_startupError);
        }

        TopBar = new TopBarWindow(() => _mainWindow?.ShowFromTray(), OpenRoute);
        TopBar.Show();
    }

    public TopBarWindow? TopBar { get; private set; }

    public void ShowTopBar() => TopBar?.Show();

    // Opens an AShort web page for a top bar indicator that has a route.
    private static void OpenRoute(string route) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WebHost.BaseUrl + route) { UseShellExecute = true });

    private static void WriteErrorLog(Exception ex)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(AppContext.BaseDirectory, "error.log"),
                $"{DateTime.Now:O}: AShort web host failed to start: {ex}\n");
        }
        catch
        {
            // Logging is best effort.
        }
    }

    private static string? ExtractMessageId(string protocolUri)
    {
        const string marker = "?id=";
        var index = protocolUri.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return null;
        var value = protocolUri[(index + marker.Length)..].Trim();
        return ToastStore.IsValidId(value) ? value : null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_webHost is not null)
        {
            try { _webHost.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            catch (Exception ex) { WriteErrorLog(ex); }
        }

        if (_ownsMutex) _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
