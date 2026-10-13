using Svm.Common.GitInCSharp;
using System.Windows;

namespace GitMyWay.Views;

/// <summary>
/// Lets the user pick exactly which changed files to permanently discard, reusing CommitWindow's
/// file-checklist shape (and its CommitFileItem) -- discard is destructive and irreversible, so
/// there is no single "discard everything" click, same reasoning as Commit's own file picker.
/// </summary>
public partial class DiscardWindow : Window
{
    private readonly List<CommitFileItem> _items;

    public List<string> SelectedPaths => _items.Where(i => i.IsSelected).Select(i => i.Status.Path).ToList();

    public DiscardWindow(IEnumerable<GitStatusShort> changes)
    {
        InitializeComponent();

        // Same dedup as CommitWindow -- a path can appear as both a staged and an unstaged entry;
        // the actual staged-vs-unstaged distinction is worked out again from GitBranch.Changes at
        // discard time (GitRepoVm.Commands.DiscardChanges), not from whichever entry survives here.
        _items = changes
            .GroupBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CommitFileItem(g.First()))
            .ToList();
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
    public static Result? Ask(IEnumerable<GitStatusShort> changes)
    {
        var window = new DiscardWindow(changes)
        {
            Owner = Application.Current.MainWindow
        };
        if (window.ShowDialog() != true) return null;

        return new Result { SelectedPaths = window.SelectedPaths };
    }
}
