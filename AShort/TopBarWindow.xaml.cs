using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AShort.Services;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Cursors = System.Windows.Input.Cursors;
using MenuItem = System.Windows.Controls.MenuItem;
using WpfPath = System.Windows.Shapes.Path;

namespace AShort;

/// <summary>
/// Narrow, borderless, always-on-top strip of indicator icons set by AShort and other apps.
/// Drag sideways to move (position is remembered), click an icon to open its page (this also marks it seen),
/// double-click the bar to open AShort, right-click for options.
/// </summary>
public partial class TopBarWindow : Window
{
    private const double IconSize = 14;
    private const int MaxVisible = 8;
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(15);

    private readonly Action _openMain;
    private readonly Action<string> _openRoute;
    private readonly DispatcherTimer _sweepTimer;

    // Icons on screen, by indicator key. An icon is updated in place, so unrelated changes do not restart its motion.
    private readonly Dictionary<string, RenderedIcon> _rendered = new();
    private Border? _overflow;

    private sealed class RenderedIcon
    {
        public RenderedIcon(TopBarIndicator item, Border element, WpfPath glyph)
        {
            Item = item;
            Element = element;
            Glyph = glyph;
        }

        public TopBarIndicator Item { get; set; }
        public Border Element { get; }
        public WpfPath Glyph { get; }
    }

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

        Loaded += (_, _) =>
        {
            PlaceWindow();
            Refresh();
        };
        TopBarStore.Changed += OnStoreChanged;
        _sweepTimer = new DispatcherTimer { Interval = SweepInterval };
        _sweepTimer.Tick += (_, _) => TopBarStore.Sweep();
        _sweepTimer.Start();
        Closed += (_, _) =>
        {
            TopBarStore.Changed -= OnStoreChanged;
            _sweepTimer.Stop();
        };
        LocationChanged += (_, _) => KeepOnTopEdge();

        Root.MouseLeftButtonDown += OnRootMouseDown;
        Root.ContextMenu = BuildMenu();
    }

    private void OnStoreChanged() => Dispatcher.BeginInvoke(Refresh);

    // Brings the icon row in line with the store. Most urgent first; icons beyond MaxVisible collapse into "+n".
    private void Refresh()
    {
        var all = TopBarStore.Snapshot().OrderByDescending(i => i.Severity).ToList();
        var visible = all.Take(MaxVisible).ToList();
        var keep = new HashSet<string>(visible.Select(i => i.Key));

        foreach (var key in _rendered.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            Icons.Children.Remove(_rendered[key].Element);
            _rendered.Remove(key);
        }

        for (var index = 0; index < visible.Count; index++)
        {
            var item = visible[index];
            if (!_rendered.TryGetValue(item.Key, out var icon))
            {
                icon = CreateIcon(item);
                _rendered[item.Key] = icon;
            }
            else if (icon.Item != item)
            {
                UpdateIcon(icon, item);
            }

            // Keep the row in urgency order. Every earlier icon is already in place, so index is a valid position.
            if (Icons.Children.IndexOf(icon.Element) != index)
            {
                Icons.Children.Remove(icon.Element);
                Icons.Children.Insert(index, icon.Element);
            }
        }

        if (_overflow is not null) Icons.Children.Remove(_overflow);
        _overflow = null;
        var hidden = all.Skip(MaxVisible).ToList();
        if (hidden.Count > 0)
        {
            _overflow = OverflowChip(hidden);
            Icons.Children.Add(_overflow);
        }
    }

    private static Border OverflowChip(List<TopBarIndicator> hidden) => new()
    {
        Height = 24,
        Margin = new Thickness(4, 0, 0, 0),
        Padding = new Thickness(4, 0, 4, 0),
        VerticalAlignment = VerticalAlignment.Center,
        ToolTip = string.Join("\n", hidden.Select(i => i.Label)),
        Child = new TextBlock
        {
            Text = $"+{hidden.Count}",
            Foreground = Brushes.White,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        }
    };

    private RenderedIcon CreateIcon(TopBarIndicator item)
    {
        var glyph = new WpfPath
        {
            Stretch = Stretch.Uniform,
            Width = IconSize,
            Height = IconSize
        };
        var button = new Border
        {
            Width = 20,
            Height = 24,
            Margin = new Thickness(1, 0, 1, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Tag = item.Key,
            Child = glyph
        };
        button.MouseLeftButtonDown += OnIconClick;

        var icon = new RenderedIcon(item, button, glyph);
        Paint(icon, item);
        Animate(button, item.Motion);
        Icons.Children.Add(button);
        return icon;
    }

    // Restarts the motion only when it actually changed, or when the owner sent a new Pulse or Blink.
    private static void UpdateIcon(RenderedIcon icon, TopBarIndicator item)
    {
        var old = icon.Item;
        var restart = old.Motion != item.Motion
            || (item.Motion != TopBarMotion.Steady && item.UpdatedAt != old.UpdatedAt);
        icon.Item = item;
        Paint(icon, item);
        if (restart) Animate(icon.Element, item.Motion);
    }

    private static void Paint(RenderedIcon icon, TopBarIndicator item)
    {
        if (!string.IsNullOrEmpty(item.Icon) && TryParseIcon(item.Icon, out var geometry))
        {
            // Owner icons are drawn on a 24 x 24 grid, scaled into the same box as the shapes.
            // Parse returns a frozen geometry, so scale a writable copy.
            var scaled = geometry.Clone();
            scaled.Transform = new ScaleTransform(IconSize / 24, IconSize / 24);
            icon.Glyph.Stretch = Stretch.None;
            icon.Glyph.Data = scaled;
        }
        else
        {
            icon.Glyph.Stretch = Stretch.Uniform;
            icon.Glyph.Data = Geometry.Parse(ShapeData(item.Shape));
        }
        icon.Glyph.Fill = new SolidColorBrush(ColorFor(item.Severity));
        icon.Element.ToolTip = string.IsNullOrWhiteSpace(item.Detail) ? item.Label : $"{item.Label}\n{item.Detail}";
    }

    private void OnIconClick(object sender, MouseButtonEventArgs e)
    {
        // Handled here so pressing an icon does not start a drag of the bar.
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string key }) return;

        var item = TopBarStore.Find(key);
        TopBarStore.Acknowledge(key);
        if (!string.IsNullOrEmpty(item?.Route)) _openRoute(item.Route);
    }

    // Pulse: about ten slow fades, then steady. Blink: fast fades until acknowledged. Steady: no motion.
    private static void Animate(UIElement element, TopBarMotion motion)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 1;
        if (motion == TopBarMotion.Steady) return;

        var blink = motion == TopBarMotion.Blink;
        var fade = new DoubleAnimation(1, 0.2, TimeSpan.FromMilliseconds(blink ? 500 : 800))
        {
            AutoReverse = true,
            RepeatBehavior = blink ? RepeatBehavior.Forever : new RepeatBehavior(10)
        };
        element.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // Owner-supplied path data. A bad string falls back to the shape rather than breaking the bar.
    private static bool TryParseIcon(string data, out Geometry geometry)
    {
        try
        {
            geometry = Geometry.Parse(data);
            return true;
        }
        catch (FormatException)
        {
            geometry = Geometry.Empty;
            return false;
        }
    }

    // Geometry in a 14x14 box. Shape tells the kind of indicator; colour tells how urgent it is.
    private static string ShapeData(TopBarShape shape) => shape switch
    {
        TopBarShape.Circle => "M 7,0 A 7,7 0 1 1 7,14 A 7,7 0 1 1 7,0 Z",
        TopBarShape.Triangle => "M 7,1 L 13,13 L 1,13 Z",
        TopBarShape.Square => "M 1,1 L 13,1 L 13,13 L 1,13 Z",
        TopBarShape.Diamond => "M 7,0 L 14,7 L 7,14 L 0,7 Z",
        TopBarShape.Hexagon => "M 7,0 L 13,3.5 L 13,10.5 L 7,14 L 1,10.5 L 1,3.5 Z",
        _ => "M 5,0 L 9,0 L 9,6 L 13,6 L 7,14 L 1,6 L 5,6 Z"
    };

    private static Color ColorFor(TopBarSeverity severity) => severity switch
    {
        TopBarSeverity.Ok => Color.FromRgb(0x22, 0xC5, 0x5E),
        TopBarSeverity.Warn => Color.FromRgb(0xF5, 0x9E, 0x0B),
        TopBarSeverity.Alert => Color.FromRgb(0xEF, 0x44, 0x44),
        TopBarSeverity.Neutral => Color.FromRgb(0x6B, 0x72, 0x80),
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
        menu.Items.Add(MenuItem("Open AShort", () => _openMain()));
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
