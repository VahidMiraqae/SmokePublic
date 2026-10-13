using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using JsonTreeViewer.Models;
using JsonTreeViewer.ViewModels;

namespace JsonTreeViewer;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        if (DataContext is MainViewModel vm)
        {
            vm.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    /// <summary>Accepts a dragged file so the drop cursor shows.</summary>
    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Opens the JSON file dropped onto the window.</summary>
    private void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (DataContext is MainViewModel vm
            && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            vm.Load(files[0]);
        }

        e.Handled = true;
    }

    /// <summary>
    /// Double-clicking a type toggle flips every type toggle except the
    /// clicked one; a plain click keeps the default single-toggle behavior.
    /// </summary>
    private void OnTypeFilterDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not MainViewModel vm
            || sender is not CheckBox { DataContext: TypeFilterItem item })
        {
            return;
        }

        // A double-click toggles the clicked item twice (back to its original
        // state), so only the other toggles need to change.
        vm.ToggleOtherTypes(item);
    }

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.SelectedNode = e.NewValue as JsonNode;
        }
    }

    private void OnTreeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.SelectedNode is { } node)
        {
            vm.FilterText = node.Path;
            e.Handled = true;
        }
    }

    /// <summary>Wheel over the zoom box: down narrows the filter, up generalizes it.</summary>
    private void OnZoomNavWheel(object sender, MouseWheelEventArgs e)
    {
        if (DataContext is not MainViewModel vm || e.Delta == 0)
        {
            return;
        }

        if (e.Delta < 0)
        {
            vm.ZoomFilterIn();
        }
        else
        {
            vm.ZoomFilterOut();
        }

        e.Handled = true;
    }

    /// <summary>Wheel over the sibling box: down moves to the next sibling, up to the previous.</summary>
    private void OnSiblingNavWheel(object sender, MouseWheelEventArgs e)
    {
        if (DataContext is not MainViewModel vm || e.Delta == 0)
        {
            return;
        }

        vm.MoveToSibling(e.Delta < 0 ? 1 : -1);
        e.Handled = true;
    }

    /// <summary>Opens the selected value in a large read-only window on double-click.</summary>
    private void OnSelectedBarDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2 || DataContext is not MainViewModel vm)
        {
            return;
        }

        if (vm.ResolveSelectedNode() is not { } node)
        {
            return;
        }

        var window = new ValueWindow(vm, node, this);
        window.Show();
        e.Handled = true;
    }

    /// <summary>Scroll wheel adjusts the depth slider instead of scrolling the page.</summary>
    private void OnDepthSliderWheel(object sender, MouseWheelEventArgs e)
    {
        DepthSlider.Value = Math.Clamp(
            DepthSlider.Value + (e.Delta > 0 ? 1 : -1),
            DepthSlider.Minimum,
            DepthSlider.Maximum);
        e.Handled = true;
    }

    private void OnLeafDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.SelectedLeaf is { } leaf)
        {
            vm.FilterText = leaf.Path;
            e.Handled = true;
        }
    }

    /// <summary>Scrolls the mirrored selection into view when it changes in the other view.</summary>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        if (e.PropertyName == nameof(MainViewModel.SelectedLeaf) && vm.SelectedLeaf is { } leaf)
        {
            Dispatcher.BeginInvoke(
                new Action(() => LeafList.ScrollIntoView(leaf)),
                DispatcherPriority.Background);
        }
        else if (e.PropertyName == nameof(MainViewModel.SelectedNode) && vm.SelectedNode is { } node)
        {
            Dispatcher.BeginInvoke(
                new Action(() => GetTreeViewItem(JsonTree, node)?.BringIntoView()),
                DispatcherPriority.Background);
        }
    }

    /// <summary>Opens the kebab context menu when its toggle is clicked.</summary>
    private void OnKebabChecked(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { ContextMenu: { } menu } toggle)
        {
            menu.PlacementTarget = toggle;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }

    /// <summary>Resets the kebab toggle when its menu closes.</summary>
    private void OnKebabMenuClosed(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu { PlacementTarget: ToggleButton toggle })
        {
            toggle.IsChecked = false;
        }
    }

    private void OnKebabUnchecked(object sender, RoutedEventArgs e)
    {
        // The menu closing unchecks the toggle; nothing else to do.
    }

    /// <summary>Selects the double-clicked form item's path in the tree and list views.</summary>
    private void OnFormPathDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2
            || sender is not FrameworkElement { DataContext: FormField field }
            || DataContext is not MainViewModel vm)
        {
            return;
        }

        vm.SelectPath(field.Path);
        e.Handled = true;
    }

    /// <summary>Switches a form field's name label into edit mode on double-click.</summary>
    private void OnFormNameDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2 || sender is not FrameworkElement { DataContext: FormField field })
        {
            return;
        }

        field.IsNameEditing = true;
        e.Handled = true;
    }

    /// <summary>Focuses and selects the name editor whenever it becomes visible.</summary>
    private void OnFormNameEditorVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is TextBox box)
        {
            box.Focus();
            box.SelectAll();
        }
    }

    /// <summary>Commits the name when the editor loses focus.</summary>
    private void OnFormNameEditorDone(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FormField field })
        {
            field.IsNameEditing = false;
        }
    }

    /// <summary>Enter commits the name; Escape reverts it.</summary>
    private void OnFormNameEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FormField field })
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            field.IsNameEditing = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            // Restore the node's name and leave edit mode.
            field.DisplayName = field.Name;
            field.IsNameEditing = false;
            e.Handled = true;
        }
    }

    /// <summary>Selects the right-clicked tree item so the context menu targets it.</summary>
    private void OnTreePreviewRightClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<TreeViewItem>(source) is { } item)
        {
            item.IsSelected = true;
        }
    }

    /// <summary>Selects the right-clicked list item so the context menu targets it.</summary>
    private void OnLeafPreviewRightClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<ListViewItem>(source) is { } item)
        {
            item.IsSelected = true;
        }
    }

    /// <summary>Walks up the visual tree looking for an ancestor of the given type.</summary>
    private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>Finds the generated TreeViewItem container for the given data item.</summary>
    private static TreeViewItem? GetTreeViewItem(ItemsControl parent, object item)
    {
        if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem container)
        {
            return container;
        }

        foreach (var child in parent.Items)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(child) is not TreeViewItem childContainer)
            {
                continue;
            }

            var result = GetTreeViewItem(childContainer, item);
            if (result is not null)
            {
                return result;
            }
        }

        return null;
    }
}
