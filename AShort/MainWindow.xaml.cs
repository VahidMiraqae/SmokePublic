using System.ComponentModel;
using System.Windows;
using System.Windows.Forms;
using AShort.ViewModels;

namespace AShort;

public partial class MainWindow : Window
{
    private readonly NotifyIcon _trayIcon;
    private readonly MainWindowViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainWindowViewModel();
        DataContext = _vm;

        _trayIcon = new NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            Text = "AShort",
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowFromTray());
        menu.Items.Add("Open UI", null, (_, _) => _vm.OpenUiCommand.Execute(null));
        menu.Items.Add("Show top bar", null, (_, _) => ((App)System.Windows.Application.Current).ShowTopBar());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => _vm.ExitCommand.Execute(null));
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => ShowFromTray();
    }

    /// <summary>
    /// Surfaces a startup problem to the user without blocking the tray app.
    /// </summary>
    public void NotifyError(string message)
    {
        _vm.StartupError = message;
        _trayIcon.ShowBalloonTip(10000, "AShort", message, ToolTipIcon.Warning);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Hide to tray instead of closing.
        e.Cancel = true;
        Hide();
        base.OnClosing(e);
    }

    internal void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }
}
