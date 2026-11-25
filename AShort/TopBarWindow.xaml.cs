using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AShort.Services;
using Color = System.Windows.Media.Color;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;

namespace AShort;

/// <summary>
/// Narrow, borderless, always-on-top strip that shows the latest top-bar message.
/// Drag to move (position is remembered), double-click to open AShort, right-click for options.
/// </summary>
public partial class TopBarWindow : Window
{
    private readonly Action _openMain;

    private sealed record SavedPosition(double Left, double Top);

    private static string PositionPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AShort",
        "topbar.json");

    public TopBarWindow(Action openMain)
    {
        InitializeComponent();
        _openMain = openMain;

        Loaded += (_, _) =>
        {
            PlaceWindow();
            Refresh();
        };
        TopBarStore.Changed += OnStoreChanged;
        Closed += (_, _) => TopBarStore.Changed -= OnStoreChanged;
        LocationChanged += (_, _) => KeepOnTopEdge();

        Root.MouseLeftButtonDown += OnRootMouseDown;
        Root.ContextMenu = BuildMenu();
    }

    private void OnStoreChanged() => Dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        var items = TopBarStore.Snapshot();
        if (items.Count == 0)
        {
            Message.Text = "No messages";
            Dot.Fill = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            Badge.Visibility = Visibility.Collapsed;
            return;
        }

        var latest = items[^1];
        Message.Text = latest.Text;
        Dot.Fill = new SolidColorBrush(ColorFor(latest.Level));
        Count.Text = items.Count.ToString();
        Badge.Visibility = Visibility.Visible;
    }

    private static Color ColorFor(TopBarLevel level) => level switch
    {
        TopBarLevel.Success => Color.FromRgb(0x22, 0xC5, 0x5E),
        TopBarLevel.Warning => Color.FromRgb(0xF5, 0x9E, 0x0B),
        TopBarLevel.Alert => Color.FromRgb(0xEF, 0x44, 0x44),
        _ => Color.FromRgb(0x60, 0xA5, 0xFA)
    };

    private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _openMain();
            return;
        }

        DragMove();
        SavePosition();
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
        var maxLeft = minLeft + SystemParameters.VirtualScreenWidth - Width;

        Top = TopEdge;
        if (saved is null)
        {
            Left = (SystemParameters.WorkArea.Width - Width) / 2;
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
        catch
        {
            // Remembering the position is best effort.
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
        catch
        {
            return null;
        }
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(MenuItem("Open AShort", () => _openMain()));
        menu.Items.Add(MenuItem("Clear messages", TopBarStore.Clear));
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
