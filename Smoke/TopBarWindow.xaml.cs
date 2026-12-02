using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Smoke.Services;
using Smoke.Web;
using Microsoft.Web.WebView2.Core;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;

namespace Smoke;

/// <summary>
/// Narrow, borderless, always-on-top strip. The icons are drawn by the web page at /topbar (WebView2),
/// so they use the same components as the web UI. Drag the bar sideways from any blank area.
/// Click an icon to open its page (this also marks it seen). Right-click anywhere on the bar for its options.
/// </summary>
public partial class TopBarWindow : Window
{
    private const uint WmNclButtonDown = 0x00A1;
    private const IntPtr HtCaption = 2;
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(15);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern int CombineRgn(IntPtr dest, IntPtr src1, IntPtr src2, int mode);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    private const int RgnOr = 2;
    private const double CornerRadius = 6; // device-independent pixels, bottom corners only

    private readonly Action _openMain;
    private readonly Action<string> _openRoute;
    private readonly DispatcherTimer _sweepTimer;
    private readonly ContextMenu _menu;
    private bool _pageReady;
    private bool _pushQueued;

    private sealed record SavedPosition(double Left, double Top);

    private static string PositionPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AShort",
        "topbar.json");

    public TopBarWindow(Action openMain, Action<string> openRoute)
    {
        InitializeComponent();
        _openMain = openMain;
        _openRoute = openRoute;

        // The bar is never narrower than an eighth of the primary screen.
        MinWidth = Width = Math.Round(SystemParameters.PrimaryScreenWidth / 8);

        Loaded += async (_, _) =>
        {
            PlaceWindow();
            await InitWebAsync();
        };
        TopBarStore.Changed += OnStoreChanged;
        _sweepTimer = new DispatcherTimer { Interval = SweepInterval };
        _sweepTimer.Tick += (_, _) => TopBarStore.Sweep();
        // The sweep and the pushes run only while the bar is visible; Show restarts the sweep and pushes once.
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue)
            {
                _sweepTimer.Start();
                PushIndicators();
            }
            else _sweepTimer.Stop();
        };
        Closed += (_, _) =>
        {
            TopBarStore.Changed -= OnStoreChanged;
            _sweepTimer.Stop();
        };
        LocationChanged += (_, _) => KeepOnTopEdge();
        SourceInitialized += (_, _) => RoundCorners();
        SizeChanged += (_, _) => RoundCorners();

        _menu = BuildMenu();
    }

    private async Task InitWebAsync()
    {
        try
        {
            var dataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AShort", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, dataFolder);
            await WebView.EnsureCoreWebView2Async(environment);

            WebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x11, 0x18, 0x27);
            WebView.CoreWebView2.WebMessageReceived += OnWebMessage;

            // The page comes from the local host, but a document cached by an earlier build can outlive
            // the update and keep drawing the old design long after the bundle it names is gone.
            // The files are local and tiny, so start each launch with an empty HTTP cache.
            try { await WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache); }
            catch (Exception ex) { ErrorLog.Write("top bar cache", ex); }

            WebView.CoreWebView2.Navigate(WebHost.BaseUrl + "/topbar");
        }
        catch (Exception ex)
        {
            // Without WebView2 the bar shows only its grip. The rest of Smoke keeps working.
            ErrorLog.Write("top bar web view", ex);
        }
    }

    // Many store changes in one dispatcher turn cause one push. While hidden, nothing is pushed; Show pushes once.
    private void OnStoreChanged()
    {
        if (_pushQueued) return;
        _pushQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _pushQueued = false;
            if (IsVisible) PushIndicators();
        });
    }

    // Sends the current indicators to the page. The page sorts them and draws the icons.
    private void PushIndicators()
    {
        if (!_pageReady || WebView.CoreWebView2 is null) return;

        var items = TopBarStore.Snapshot().Select(i => new
        {
            key = i.Key,
            label = i.Label,
            detail = i.Detail,
            shape = i.Shape.ToString(),
            severity = i.Severity.ToString(),
            motion = i.Motion.ToString(),
            icon = i.Icon,
            progress = i.Progress,
            progressBands = i.ProgressBands?.Select(b => new { upTo = b.UpTo, severity = b.Severity.ToString() }),
            tint = i.Tint,
            iconStroke = i.IconStroke,
            value = i.Value,
            badge = i.Badge,
            updatedAt = i.UpdatedAt
        });
        WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "indicators", items }));
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var message = document.RootElement;
            switch (message.GetProperty("type").GetString())
            {
                case "ready":
                    // The page is listening now; send what it needs to draw.
                    _pageReady = true;
                    PushIndicators();
                    break;
                case "icon":
                    OpenIndicator(message.GetProperty("key").GetString() ?? string.Empty);
                    break;
                case "dismiss":
                    TopBarStore.Remove(message.GetProperty("key").GetString() ?? string.Empty);
                    break;
                case "size":
                    FitToContent(message.GetProperty("width").GetDouble());
                    break;
                case "drag":
                    StartDrag();
                    break;
                case "menu":
                    _menu.IsOpen = true;
                    break;
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("top bar message", ex);
        }
    }

    private void OpenIndicator(string key)
    {
        var item = TopBarStore.Find(key);
        TopBarStore.Acknowledge(key);
        if (!string.IsNullOrEmpty(item?.Route)) _openRoute(item.Route);
    }

    // The window is as wide as the strip (never below MinWidth), and stays on screen.
    private void FitToContent(double contentWidth)
    {
        Width = Math.Ceiling(contentWidth);
        var maxLeft = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width;
        if (Left > maxLeft) Left = Math.Max(SystemParameters.VirtualScreenLeft, maxLeft);
    }

    // WebView2 is a child window and keeps the mouse, so WPF's DragMove never sees it. Instead, hand the
    // mouse to the window's title-bar drag loop, which moves the window until the button is released.
    private void StartDrag()
    {
        var handle = new WindowInteropHelper(this).Handle;
        ReleaseCapture();
        SendMessage(handle, WmNclButtonDown, HtCaption, IntPtr.Zero);
        SavePosition();
    }

    // WebView2 is a native child window, so a WPF clip cannot round it. A window region can.
    // Only the bottom corners are rounded: a rounded rectangle united with a rectangle covering the top part.
    private void RoundCorners()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || PresentationSource.FromVisual(this) is not { } source) return;

        var scale = source.CompositionTarget.TransformToDevice;
        var width = (int)Math.Round(ActualWidth * scale.M11);
        var height = (int)Math.Round(ActualHeight * scale.M22);
        var diameter = (int)Math.Round(CornerRadius * scale.M11) * 2;
        var radius = diameter / 2;

        var rounded = CreateRoundRectRgn(0, 0, width, height, diameter, diameter);
        var top = CreateRectRgn(0, 0, width, height - radius);
        var region = CreateRectRgn(0, 0, 0, 0);
        CombineRgn(region, rounded, top, RgnOr);
        DeleteObject(rounded);
        DeleteObject(top);
        SetWindowRgn(handle, region, true); // the window owns the region from here on
    }

    // The top bar only moves sideways: its top is always the top edge of the screen.
    private static double TopEdge => SystemParameters.VirtualScreenTop;

    private void KeepOnTopEdge()
    {
        if (Math.Abs(Top - TopEdge) > 0.5) Top = TopEdge;
    }

    private void PlaceWindow()
    {
        var saved = LoadPosition();
        var minLeft = SystemParameters.VirtualScreenLeft;
        var maxLeft = minLeft + SystemParameters.VirtualScreenWidth - ActualWidth;

        Top = TopEdge;
        if (saved is null)
        {
            Left = (SystemParameters.WorkArea.Width - ActualWidth) / 2;
            return;
        }

        Left = Math.Clamp(saved.Left, minLeft, Math.Max(minLeft, maxLeft));
    }

    private void SavePosition()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PositionPath)!);
            File.WriteAllText(PositionPath, JsonSerializer.Serialize(new SavedPosition(Left, Top)));
        }
        catch (Exception ex)
        {
            // Remembering the position is best effort; the bar still works without it.
            ErrorLog.Write("top bar position", ex);
        }
    }

    private static SavedPosition? LoadPosition()
    {
        try
        {
            return File.Exists(PositionPath)
                ? JsonSerializer.Deserialize<SavedPosition>(File.ReadAllText(PositionPath))
                : null;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("top bar position", ex);
            return null;
        }
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(MenuItem("Open Smoke", () => _openMain()));
        menu.Items.Add(MenuItem("Clear all", TopBarStore.Clear));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem("Hide", Hide));
        return menu;
    }

    private static MenuItem MenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }
}
