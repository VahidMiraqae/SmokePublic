using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows;

namespace GitMyWay.Views;

/// <summary>
/// Lets the user pick exactly which untracked files/directories to permanently delete, same
/// checklist shape as DiscardWindow/CommitWindow -- deleting untracked files is irreversible
/// (unlike Discard, which restores from HEAD), so there is no single "clean everything" click.
/// </summary>
public partial class CleanWindow : Window
{
    private readonly List<CleanFileItem> _items;

    public List<string> SelectedPaths => _items.Where(i => i.IsSelected).Select(i => i.Path).ToList();

    public CleanWindow(IEnumerable<string> paths)
    {
        InitializeComponent();
        _items = paths.Select(p => new CleanFileItem(p)).ToList();
        filesListBx.ItemsSource = _items;
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.IsSelected = true;
    }

    private void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.IsSelected = false;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedPaths.Count == 0)
        {
            messageTxtBlk.Text = "Select at least one file";
            return;
        }
        DialogResult = true;
    }

    public class Result
    {
        public required List<string> SelectedPaths { get; init; }
    }

    /// <summary>Shows the dialog over the main window; null if cancelled.</summary>
    public static Result? Ask(IEnumerable<string> paths)
    {
        var window = new CleanWindow(paths)
        {
            Owner = Application.Current.MainWindow
        };
        if (window.ShowDialog() != true) return null;

        return new Result { SelectedPaths = window.SelectedPaths };
    }
}

public partial class CleanFileItem : ObservableObject
{
    public string Path { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public CleanFileItem(string path)
    {
        Path = path;
        IsSelected = true;
    }
}
