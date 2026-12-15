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
/// Drag the bar near a screen edge to dock it there (vertical on the left and right edges); drop it elsewhere to float.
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
    private const double CornerRadius = 6; // device-independent pixels
    private const double StripThickness = 29; // a horizontal bar's height
    private const double StripPadX = 8; // the strip's own padding: 4px at each end (see .tbs in TopBarStrip.jsx)
    private const double StripMinWidth = 60; // an empty bar stays wide enough to grab and drag
    private const double VerticalThickness = 34; // a vertical bar's width, with room for the icons at its sides
    private const double SnapDistance = 40; // device-independent pixels from a screen edge

    private enum DockEdge { Top, Bottom, Left, Right, Floating }

    private DockEdge _edge = DockEdge.Top;
    private bool _vertical; // true when docked left or right, or floating as a vertical bar
    private double _along; // docked: the position along the edge (Left for top and bottom, Top for left and right)

    private readonly Action _openMain;
    private readonly Action<string> _openRoute;
    private readonly DispatcherTimer _sweepTimer;
    private readonly ContextMenu _menu;
    private bool _pageReady;
    private bool _pushQueued;

    private sealed record SavedPosition(double Left, double Top, string? Edge = null, bool Vertical = false);

    private static string PositionPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Smoke",
        "topbar.json");

    public TopBarWindow(Action openMain, Action<string> openRoute)
    {
        InitializeComponent();
        _openMain = openMain;
        _openRoute = openRoute;

        // The bar is as long as the icons it holds, in both directions, so an empty bar is a narrow strip.
        MinWidth = Width = StripMinWidth;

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
        SourceInitialized += (_, _) => RoundCorners();
        SizeChanged += (_, _) => RoundCorners();

        _menu = BuildMenu();
    }

    private async Task InitWebAsync()
    {
        try
        {
            var dataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Smoke", "WebView2");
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
            initials = i.Initials,
            badge = i.Badge,
            updatedAt = i.UpdatedAt
        });
        WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "indicators", vertical = _vertical, items }));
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
                case "iconmenu":
                    OpenIconMenu(message.GetProperty("key").GetString() ?? string.Empty);
                    break;
                case "size":
                    FitToContent(message.GetProperty("width").GetDouble(), message.GetProperty("height").GetDouble());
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

    // The bar is as long as its strip in both directions, and stays where it is docked or on screen.
    private void FitToContent(double contentWidth, double contentHeight)
    {
        // A bar that sat flush with the right edge of the screen stays flush as icons come and go; otherwise its
        // left edge, which is what is stored, would leave it sliding away from that edge.
        var flushRight = _edge is DockEdge.Top or DockEdge.Bottom &&
            Left + Width >= SystemParameters.WorkArea.Right - 1;
        if (_vertical) Height = Math.Ceiling(contentHeight);
        else Width = Math.Ceiling(contentWidth) + StripPadX; // the strip reports the row, the bar also has its padding
        if (flushRight) _along = SystemParameters.WorkArea.Right - Width;
        Place();
    }

    // WebView2 is a child window and keeps the mouse, so WPF's DragMove never sees it. Instead, hand the
    // mouse to the window's title-bar drag loop, which moves the window until the button is released.
    private void StartDrag()
    {
        var handle = new WindowInteropHelper(this).Handle;
        ReleaseCapture();
        SendMessage(handle, WmNclButtonDown, HtCaption, IntPtr.Zero);
        SnapToEdge();
        SavePosition();
    }

    // WebView2 is a native child window, so a WPF clip cannot round it. A window region can.
    // A docked bar keeps the corners on its edge square; a floating bar rounds all four.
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
        if (_edge == DockEdge.Floating)
        {
            SetWindowRgn(handle, rounded, true); // the window owns the region from here on
            return;
        }

        // A rectangle covers the side on the edge, so that side stays square; the other corners are rounded.
        var flush = _edge switch
        {
            DockEdge.Top => CreateRectRgn(0, 0, width, height - radius),
            DockEdge.Bottom => CreateRectRgn(0, radius, width, height),
            DockEdge.Left => CreateRectRgn(0, 0, width - radius, height),
            _ => CreateRectRgn(radius, 0, width, height),
        };
        var region = CreateRectRgn(0, 0, 0, 0);
        CombineRgn(region, rounded, flush, RgnOr);
        DeleteObject(rounded);
        DeleteObject(flush);
        SetWindowRgn(handle, region, true); // the window owns the region from here on
    }

    // When the bar is dropped near a screen edge it docks there; dropped anywhere else it floats.
    private void SnapToEdge()
    {
        var area = SystemParameters.WorkArea;
        var nearest = new[]
        {
            (Edge: DockEdge.Left, Gap: Left - area.Left),
            (Edge: DockEdge.Right, Gap: area.Right - (Left + Width)),
            (Edge: DockEdge.Top, Gap: Top - area.Top),
            (Edge: DockEdge.Bottom, Gap: area.Bottom - (Top + Height)),
        }.MinBy(g => g.Gap);

        if (nearest.Gap <= SnapDistance)
        {
            _along = nearest.Edge is DockEdge.Top or DockEdge.Bottom ? Left : Top;
            Apply(nearest.Edge);
        }
        else
        {
            Apply(DockEdge.Floating);
        }
    }

    // Sets the edge and the size across it, then places the bar. The page redraws for the new direction and reports its size.
    private void Apply(DockEdge edge)
    {
        if (edge is DockEdge.Left or DockEdge.Right) _vertical = true;
        else if (edge is DockEdge.Top or DockEdge.Bottom) _vertical = false;
        _edge = edge;

        MinWidth = _vertical ? 0 : StripMinWidth;
        if (_vertical) Width = VerticalThickness;
        else Height = StripThickness;

        Place();
        RoundCorners();
        PushIndicators();
    }

    // Keeps a docked bar against its edge, and a floating bar on screen.
    private void Place()
    {
        var area = SystemParameters.WorkArea;
        switch (_edge)
        {
            case DockEdge.Top:
                Top = area.Top;
                Left = Within(_along, area.Left, area.Right - Width);
                break;
            case DockEdge.Bottom:
                Top = area.Bottom - Height;
                Left = Within(_along, area.Left, area.Right - Width);
                break;
            case DockEdge.Left:
                Left = area.Left;
                Top = Within(_along, area.Top, area.Bottom - Height);
                break;
            case DockEdge.Right:
                Left = area.Right - Width;
                Top = Within(_along, area.Top, area.Bottom - Height);
                break;
            default:
                var screenLeft = SystemParameters.VirtualScreenLeft;
                var screenTop = SystemParameters.VirtualScreenTop;
                Left = Within(Left, screenLeft, screenLeft + SystemParameters.VirtualScreenWidth - Width);
                Top = Within(Top, screenTop, screenTop + SystemParameters.VirtualScreenHeight - Height);
                break;
        }
    }

    private static double Within(double value, double min, double max) => Math.Max(min, Math.Min(value, max));

    private void PlaceWindow()
    {
        var saved = LoadPosition();
        var area = SystemParameters.WorkArea;
        if (saved is null)
        {
            _along = area.Left + (area.Width - Width) / 2;
            Apply(DockEdge.Top);
            return;
        }

        // Saved positions from before docking existed have no edge: they were on the top edge.
        var edge = Enum.TryParse<DockEdge>(saved.Edge, out var parsed) ? parsed : DockEdge.Top;
        _vertical = saved.Vertical;
        _along = edge is DockEdge.Top or DockEdge.Bottom ? saved.Left : saved.Top;
        Left = saved.Left;
        Top = saved.Top;
        Apply(edge);
    }

    private void SavePosition()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PositionPath)!);
            File.WriteAllText(PositionPath, JsonSerializer.Serialize(new SavedPosition(Left, Top, _edge.ToString(), _vertical)));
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

    // Right-click on one icon: its own menu, where the icon can be hidden. Hiding is remembered by key, so the
    // section that owns the icon keeps sending it and only the dock stops showing it (Settings gives it back).
    // A one-off message icon has a key that never returns, so it is dismissed instead of hidden.
    private void OpenIconMenu(string key)
    {
        var item = TopBarStore.Find(key);
        var label = item?.Label ?? "";
        if (label.Length > 24) label = label[..24] + "\u2026";
        var menu = new ContextMenu();
        if (TopBarStore.IsMessageKey(key))
            menu.Items.Add(MenuItem("Dismiss", () => TopBarStore.Remove(key)));
        else
            menu.Items.Add(MenuItem(label.Length > 0 ? $"Hide {label}" : "Hide this icon", () => TopBarStore.HideIcon(key)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem("Open Smoke", () => _openMain()));
        menu.Items.Add(MenuItem("Clear all", TopBarStore.Clear));
        menu.IsOpen = true;
    }

    private static MenuItem MenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }
}
