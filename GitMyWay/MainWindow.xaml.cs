using GitMyWay.ViewModels;
using System.ComponentModel;
using System.Windows;

namespace GitMyWay;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private MainVm _mainVm;

    public MainWindow()
    {
        _mainVm = new MainVm();
        DataContext = _mainVm;

        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

        //InitializeComponent();
        //taskUrl.Text = "https://it.rentaltracker.net/browse/SLWEB-11804";
        //httpHandler = new HttpClientHandler()
        //{
        //    AllowAutoRedirect = true,
        //    UseCookies = true
        //};
        //client = new HttpClient(httpHandler);
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.ExceptionObject.ToString());
    }

    private async void Button_Click(object sender, RoutedEventArgs e)
    {
        //await _mainVm.Get();
    }

    private void Button_Click_1(object sender, RoutedEventArgs e)
    {
        _mainVm.SaveConfig();
    }

    private async void Button_Click_3(object sender, RoutedEventArgs e)
    {
        //await _mainVm.RunGitCommands();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await _mainVm.LoadConfig();
    }

    private async void Window_Activated(object sender, EventArgs e)
    {
        if (_mainVm.TaskMainVm is not null)
        {
            await _mainVm.TaskMainVm.Refresh();
        }

        // Repos.OfType<GitRepoVm>(), not RepoCollection.SelectedRepo -- that getter has a side
        // effect (selecting the "+" tab is what inserts a new repo tab), so merely reading it here
        // to refresh "whatever's currently selected" could silently insert an unwanted tab if the
        // "+" tab happens to be the one showing when the window is activated. Refreshing every open
        // repo tab instead sidesteps that landmine entirely and keeps every tab current, not just
        // whichever one is visible right now.
        foreach (var repo in _mainVm.RepoCollection.Repos.OfType<GitRepoVm>())
        {
            repo.RefreshRepository();
        }
    }

    // Fires after the window's XAML (Width/Height/WindowStartupLocation from MainWindow.xaml) has
    // already been applied by LoadComponent, but before the window is shown -- overriding those
    // values here restores the previous bounds with no visible flicker/jump.
    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var configs = AppConfigurations.Load(_mainVm);
        ApplyWindowBounds(configs);
    }

    private void ApplyWindowBounds(AppConfigurations configs)
    {
        if (configs.WindowWidth is double w && configs.WindowHeight is double h && w > 0 && h > 0)
        {
            Width = w;
            Height = h;
        }

        if (configs.WindowLeft is double left && configs.WindowTop is double top &&
            IsOnAnyScreen(left, top, Width, Height))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }

        if (configs.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    // A saved position from a monitor that's no longer connected (laptop undocked, resolution
    // changed) must not put the window off-screen where the user can't reach it to move it back.
    private static bool IsOnAnyScreen(double left, double top, double width, double height)
    {
        var rect = new Rect(left, top, width, height);
        var virtualScreen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        rect.Intersect(virtualScreen);
        return rect.Width > 0 && rect.Height > 0;
    }

    // Mutating mainVm.Configs directly (rather than a live view model) matches how other
    // no-live-source fields are persisted -- see AppConfigurations.Save's window-bounds comment.
    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _mainVm.Configs.WindowLeft = bounds.Left;
        _mainVm.Configs.WindowTop = bounds.Top;
        _mainVm.Configs.WindowWidth = bounds.Width;
        _mainVm.Configs.WindowHeight = bounds.Height;
        _mainVm.Configs.WindowMaximized = WindowState == WindowState.Maximized;
        _mainVm.SaveConfig();
    }
}
