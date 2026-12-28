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

        // Nothing may open the workspace database before the pending restore below has run, so this start logs its
        // failures to the file until the restore is over. Even a handover to an elevated process can log one.
        Smoke.Services.ErrorLog.PreferFile();

        // Smoke runs with administrator rights: a start without them hands over to an elevated process and this
        // one exits (AdminMode.SmokeOnly.cs; SmokePublic has no implementation of that hook).
        if (AdminMode.Start(e.Args))
        {
            Shutdown();
            return;
        }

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

        // A restore the Backup page armed, before any store, WebView2 or Automation code has the data folders open - it
        // replaces the workspace's files and databases, so it is only possible while nothing holds them. It also runs
        // before any name migration or the web host, which would otherwise have moved or opened those folders already.
        // It has to come after the handover above: RestartSmoke starts the new process while this one is still alive,
        // so until this process owns the mutex the old one still has the databases open and the renames a restore makes
        // would fail with a sharing violation.
        ApplyPendingRestore();

        // The folders on disk are now the ones this session will keep open, so the log can go back to the workspace
        // database; the failures written during the restore are read into it by the next one.
        Smoke.Services.ErrorLog.ResumeTable();

        // Moves the data and settings of the old AShort name before any store, WebView2 or Automation code runs - and
        // after the restore above, which brings back the marker that says this migration already ran.
        Smoke.Data.LegacyNameMigration.Run();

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
            WriteErrorLog("web host start", ex);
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

    /// <summary>
    /// Carries out the restore the Backup page armed for the workspace in use, if there is one. The marker is cleared
    /// before the work starts, so a copy that cannot be restored leaves restore-failed.json behind instead of making
    /// every later start try the same copy again; Smoke then carries on with whatever data is on disk.
    /// </summary>
    private static void ApplyPendingRestore()
    {
        // Everything here writes with the file only: the restore renames the very folder the workspace database sits in,
        // and a connection opened here would hold it.

        // A restore renames the workspace folders aside before the copy is written back into them, so a process killed or
        // the PC losing power in between leaves a workspace folder missing with its data in a .before-restore-* folder
        // beside it. That is repaired first, before another restore is attempted, so a half-empty workspace can never be
        // the one a new restore reads or overwrites.
        foreach (var root in new[] { Smoke.Data.DataWorkspaces.LocalRoot, Smoke.Data.DataWorkspaces.RoamingRoot })
            foreach (var line in Smoke.Storage.Snapshot.RecoverInterruptedRestores(root))
                ErrorLog.Write("PendingRestore", line);

        if (Smoke.Storage.PendingRestore.Peek() is not { } copy) return;

        Smoke.Storage.PendingRestore.Clear();
        try
        {
            var result = Smoke.Storage.Snapshot.Restore(copy,
                Smoke.Data.DataWorkspaces.LocalRoot, Smoke.Data.DataWorkspaces.RoamingRoot);

            ErrorLog.Write("PendingRestore",
                $"restored {result.CopyFolder}. The data it replaced is kept in " +
                $"{result.LocalAside ?? "(no local data was there)"} and {result.RoamingAside ?? "(no roaming data was there)"}.");
        }
        catch (Exception ex)
        {
            Smoke.Storage.PendingRestore.MarkFailed(copy);
            ErrorLog.Write("PendingRestore", ex);
        }
    }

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

    private static void WriteErrorLog(string source, Exception ex) => ErrorLog.Write(source, ex);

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
        try { TopBar?.Close(); } catch (Exception ex) { WriteErrorLog("shutdown: top bar", ex); }
        try { _webHost?.StopHostedApps(); } catch (Exception ex) { WriteErrorLog("shutdown: hosted apps", ex); }
        try { AutomationService.Services.TaskExecutor.KillAll(); } catch (Exception ex) { WriteErrorLog("shutdown: automation", ex); }

        if (_webHost is not null)
        {
            // Wait on a thread-pool thread: blocking the UI thread here can deadlock with the host's shutdown.
            try { System.Threading.Tasks.Task.Run(async () => await _webHost.DisposeAsync()).Wait(TimeSpan.FromSeconds(10)); }
            catch (Exception ex) { WriteErrorLog("shutdown: web host", ex); }
        }

        _trayIcon?.Dispose();
        Smoke.Services.ErrorLog.Close(); // nothing of ours may hold the workspace folder once the mutex is released
        if (_ownsMutex) _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);

        // Nothing else should keep the process alive once everything above is stopped.
        Environment.Exit(0);
    }
}
