using CommunityToolkit.Mvvm.ComponentModel;
using Svm.Common.GitInCSharp;
using System.Windows;

namespace GitMyWay.Views;

/// <summary>
/// Lets the user write a real commit message and choose exactly which changed files to stage,
/// instead of the old one-click "stage everything, auto-generate the message" commit.
/// </summary>
public partial class CommitWindow : Window
{
    private readonly List<CommitFileItem> _items;
    private readonly string _previousMessage;

    public string Message => messageTxtBx.Text.Trim();
    public bool Amend => amendChkBx.IsChecked == true;
    public List<string> SelectedPaths => _items.Where(i => i.IsSelected).Select(i => i.Status.Path).ToList();

    public CommitWindow(IEnumerable<GitStatusShort> changes, string previousMessage)
    {
        InitializeComponent();
        _previousMessage = previousMessage;

        // Git reports staged and unstaged edits to the same path as two separate entries; staging
        // a path once covers both, so show it once (same dedup CopyChanges already relies on).
        _items = changes
            .GroupBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CommitFileItem(g.First()))
            .ToList();
        filesListBx.ItemsSource = _items;

        Loaded += (s, e) => messageTxtBx.Focus();
    }

    private void AmendChkBx_Checked(object sender, RoutedEventArgs e)
    {
        // Pre-fill with the commit being folded into, so amending just to add more changes
        // doesn't require retyping the message -- only when the box is still empty, so it never
        // clobbers something the user already typed.
        if (string.IsNullOrWhiteSpace(messageTxtBx.Text))
        {
            messageTxtBx.Text = _previousMessage;
        }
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
        if (string.IsNullOrWhiteSpace(Message))
        {
            messageTxtBlk.Text = "Enter a commit message";
            return;
        }
        if (SelectedPaths.Count == 0 && !Amend)
        {
            messageTxtBlk.Text = "Select at least one file, or check \"Amend previous commit\"";
            return;
        }
        DialogResult = true;
    }

    public class Result
    {
        public required string Message { get; init; }
        public required bool Amend { get; init; }
        public required List<string> SelectedPaths { get; init; }
    }

    /// <summary>Shows the dialog over the main window; null if cancelled.</summary>
    public static Result? Ask(IEnumerable<GitStatusShort> changes, string previousMessage)
    {
        var window = new CommitWindow(changes, previousMessage)
        {
            Owner = Application.Current.MainWindow
        };
        if (window.ShowDialog() != true) return null;

        return new Result
        {
            Message = window.Message,
            Amend = window.Amend,
            SelectedPaths = window.SelectedPaths
        };
    }
}

public partial class CommitFileItem : ObservableObject
{
    public GitStatusShort Status { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string Display => Status.OriginalPath is not null
        ? $"{GitStatusShort.MapStatusChar(Status.Status)}  {Status.Path}  (was {Status.OriginalPath})"
        : $"{GitStatusShort.MapStatusChar(Status.Status)}  {Status.Path}";

    public CommitFileItem(GitStatusShort status)
    {
        Status = status;
        IsSelected = true;
    }
}
