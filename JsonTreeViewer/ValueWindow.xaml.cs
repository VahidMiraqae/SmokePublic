using System.Windows;
using System.Windows.Input;
using JsonTreeViewer.Models;
using JsonTreeViewer.ViewModels;

namespace JsonTreeViewer;

/// <summary>
/// Shows a single value in a large window. Leaf values can be edited and saved;
/// closing the window (or pressing Esc / Cancel) discards any changes.
/// </summary>
public partial class ValueWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly JsonNode _node;

    public ValueWindow(MainViewModel viewModel, JsonNode node, Window owner)
    {
        InitializeComponent();

        _viewModel = viewModel;
        _node = node;

        Owner = owner;
        KeyText.Text = node.Path;
        ValueText.Text = node.IsLeaf ? node.Value ?? "null" : node.Display;

        // Containers have no editable scalar value.
        ValueText.IsReadOnly = !node.IsLeaf;

        // Esc discards the edit.
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };

        Loaded += (_, _) =>
        {
            ValueText.Focus();
            ValueText.CaretIndex = 0;
        };
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (_node.IsLeaf)
        {
            _viewModel.ApplyValueEdit(_node, ValueText.Text);
        }

        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
