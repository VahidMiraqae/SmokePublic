using System.IO;
using System.Threading;
using System.Windows;
using Smoke.Services;
using Smoke.Web;

namespace Smoke;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "Smoke.SingleInstance";
    // Passed to the new process after a workspace switch. It waits for the old process to release the single-instance mutex.
    private const string RestartArg = "--restart";

    private Mutex? _singleInstanceMutex;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private WebHost? _webHost;
    private string? _startupError;
    private bool _ownsMutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // First: moves the data and settings of the old AShort name before any store, WebView2 or Automation code runs.
        Smoke.Data.LegacyNameMigration.Run();

        ProtocolRegistration.Register();

        // Point an existing "start with Windows" entry at this exe, so it survives the rename or a moved install.
        if (StartupRegistration.IsEnabled()) StartupRegistration.SetEnabled(true);

        var protocolArg = e.Args.FirstOrDefault(a =>
            a.StartsWith($"{ToastService.ProtocolScheme}://", StringComparison.OrdinalIgnoreCase));
        var protocolRoute = protocolArg is null ? null : RouteForToast(protocolArg);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isNewInstance);
        if (!isNewInstance && e.Args.Contains(RestartArg))
        {
            try { isNewInstance = _singleInstanceMutex.WaitOne(TimeSpan.FromSeconds(30)); }
            catch (AbandonedMutexException) { isNewInstance = true; }
        }

        _ownsMutex = isNewInstance;

        if (!isNewInstance)
        {
            // Another instance owns the API. A toast click only opens the page it belongs to in the browser.
            if (protocolRoute is not null) OpenRoute(protocolRoute);
            Shutdown();
            return;
        }

        // First instance: start the embedded web host.
        _ = System.Threading.Tasks.Task.Run(Smoke.Services.ToastStore.Cleanup);
        _ = System.Threading.Tasks.Task.Run(Smoke.Services.ExtractionCleanup.Run);

        _webHost = new WebHost();
        try
        {
            await _webHost.StartAsync();
        }
        catch (Exception ex)
        {
            _startupError =
                $"The Smoke API could not start on {WebHost.BaseUrl}. " +
                $"Another program may already be using port {WebHost.Port}. " +
                $"Details: {ex.Message}";
            WriteErrorLog(ex);
        }

        Smoke.Data.ClipboardHistory.Start();
        Smoke.Data.TodoReminders.Start();
        Smoke.Data.PrayerIndicators.Start();
        Smoke.Data.UsageIndicators.Start();
        Smoke.Data.GitLabIndicators.Start();

        // Tray app: the tray icon and the top bar are the only entry points.
        CreateTray();

        if (_startupError is not null)
        {
            _trayIcon?.ShowBalloonTip(10000, "Smoke", _startupError, System.Windows.Forms.ToolTipIcon.Warning);
        }

        TopBar = new TopBarWindow(() => OpenRoute("/"), OpenRoute);
        TopBar.Show();

        // Started by a toast click: open the page the toast belongs to.
        if (protocolRoute is not null) OpenRoute(protocolRoute);
    }

    public TopBarWindow? TopBar { get; private set; }

    /// <summary>Starts a new Smoke process that takes over once this one has exited, then exits this one.</summary>
    public static void RestartSmoke()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
        {
            Arguments = RestartArg,
            UseShellExecute = true,
        });
        Current.Dispatcher.BeginInvoke(() => Current.Shutdown());
    }

    public void ShowTopBar() => TopBar?.Show();

    private void CreateTray()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            Text = "Smoke",
            Visible = true
        };

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Open UI", null, (_, _) => OpenRoute("/"));
        menu.Items.Add("Show dock", null, (_, _) => ShowTopBar());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => OpenRoute("/");
    }

    // Opens a Smoke web page for a top bar indicator that has a route.
    private static void OpenRoute(string route) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WebHost.BaseUrl + route) { UseShellExecute = true });

    private static void WriteErrorLog(Exception ex)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(AppContext.BaseDirectory, "error.log"),
                $"{DateTime.Now:O}: Smoke web host failed to start: {ex}\n");
        }
        catch
        {
            // Logging is best effort.
        }
    }

    // The UI page a toast belongs to, or null when the link has no valid message id.
    private static string? RouteForToast(string protocolUri)
    {
        var messageId = ExtractMessageId(protocolUri);
        return messageId is null ? null : ToastStore.Load(messageId)?.Route ?? "/";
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
        // Close the top bar window (its WebView2 processes go with it), then end everything Smoke started.
        try { TopBar?.Close(); } catch (Exception ex) { WriteErrorLog(ex); }
        try { _webHost?.StopHostedApps(); } catch (Exception ex) { WriteErrorLog(ex); }
        try { AutomationService.Services.TaskExecutor.KillAll(); } catch (Exception ex) { WriteErrorLog(ex); }

        if (_webHost is not null)
        {
            // Wait on a thread-pool thread: blocking the UI thread here can deadlock with the host's shutdown.
            try { System.Threading.Tasks.Task.Run(async () => await _webHost.DisposeAsync()).Wait(TimeSpan.FromSeconds(10)); }
            catch (Exception ex) { WriteErrorLog(ex); }
        }

        _trayIcon?.Dispose();
        if (_ownsMutex) _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);

        // Nothing else should keep the process alive once everything above is stopped.
        Environment.Exit(0);
    }
}
