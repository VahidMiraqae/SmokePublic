using GitMyWay.ViewModels;
using Svm.Common.GitInCSharp;
using System.Windows;

namespace GitMyWay.Views;

/// <summary>
/// Browses HEAD's reflog and lets the user Checkout (safe -- detached HEAD, just for looking
/// around) or Reset Branch Here (the actual recovery action) against any entry, including ones no
/// branch can currently reach. Unlike Commit/Discard/Clean's Ask() pattern, there is no single
/// final "Result" -- Checkout/Reset each act immediately against the real repo, so this is a
/// fire-and-forget Open() rather than a decision collected once and applied on close.
/// </summary>
public partial class ReflogWindow : Window
{
    private readonly GitRepo _repo;

    public ReflogWindow(GitRepo repo, IEnumerable<GitReflogEntry> entries)
    {
        InitializeComponent();
        _repo = repo;
        entriesListBx.ItemsSource = entries.ToList();
    }

    private async void Checkout_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GitReflogEntry entry) return;

        statusTxtBlk.Text = $"Checking out {entry.ShortId}...";
        var result = await Task.Run(() => _repo.Checkout(entry.Id));
        statusTxtBlk.Text = result.Succeeded
            ? $"Checked out {entry.ShortId} (detached HEAD) -- look around, then Reset Branch Here " +
              "on whichever entry you want to keep, or check out a real branch again to leave detached HEAD."
            : $"Checkout failed: {result.Message}";
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GitReflogEntry entry) return;

        if (MessageBox.Show(
                $"Move the current branch to {entry.ShortId} ('{entry.Message}')?\n\n" +
                "This discards any commits after it and any uncommitted changes in the working " +
                "tree. This cannot be undone from within the app.",
                "Reset Branch Here", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        statusTxtBlk.Text = $"Resetting to {entry.ShortId}...";
        var result = await Task.Run(() => _repo.ResetHard(entry.Id));
        statusTxtBlk.Text = result.Succeeded
            ? $"Branch reset to {entry.ShortId}."
            : $"Reset failed: {result.Message}";
    }

    /// <summary>Shows the dialog over the main window. No return value -- the caller just needs to
    /// refresh afterward regardless of what happened inside (Checkout/Reset, or neither).</summary>
    public static void Open(GitRepo repo, IEnumerable<GitReflogEntry> entries)
    {
        var window = new ReflogWindow(repo, entries)
        {
            Owner = Application.Current.MainWindow
        };
        window.ShowDialog();
    }
}
