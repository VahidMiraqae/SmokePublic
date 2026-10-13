using System.Windows;

namespace GitMyWay.Views;

/// <summary>
/// Small modal prompt for a single line of text. Used by the branch context menu's
/// New and Rename commands.
/// </summary>
public partial class TextPromptWindow : Window
{
    private readonly bool _allowEmpty;

    public string Value => valueTxtBx.Text.Trim();

    public TextPromptWindow(string title, string caption, string initialValue = "", bool allowEmpty = false)
    {
        InitializeComponent();
        Title = title;
        // captionLbl is a plain TextBlock, not a Label -- a Label's Content, when given a raw
        // string, is rendered through AccessText, which treats a single underscore as a mnemonic
        // marker (swallowed from display, next character underlined instead of shown literally).
        // Every caller here interpolates a real branch name or commit message into this caption
        // (e.g. "New name for 'feature/outofrepair_parameter'"), and underscores are extremely
        // common in both -- a Label would have silently corrupted the displayed text.
        captionLbl.Text = caption;
        valueTxtBx.Text = initialValue;
        _allowEmpty = allowEmpty;
        Loaded += (s, e) =>
        {
            valueTxtBx.SelectAll();
            valueTxtBx.Focus();
        };
    }

    /// <summary>Shows the prompt over the main window and returns the entered text, or null if
    /// cancelled. An empty confirmed value is only possible when allowEmpty is set (e.g. Stash's
    /// optional message) -- New/Rename branch require non-empty and don't pass it.</summary>
    public static string? Ask(string title, string caption, string initialValue = "", bool allowEmpty = false)
    {
        var window = new TextPromptWindow(title, caption, initialValue, allowEmpty)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowDialog() == true ? window.Value : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!_allowEmpty && string.IsNullOrWhiteSpace(Value))
        {
            messageTxtBlk.Text = "Enter a value";
            return;
        }
        DialogResult = true;
    }
}
