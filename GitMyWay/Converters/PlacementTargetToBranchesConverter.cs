using GitMyWay.ViewModels;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;

namespace GitMyWay.Converters;

/// <summary>
/// The branch context menu is shared by the pinned quick-list (a <see cref="ListView"/>, which
/// supports real multi-select) and the branch tree (a <see cref="TreeView"/>, which -- like WPF's
/// TreeView in general -- only ever has one <see cref="TreeView.SelectedItem"/>). This converter
/// lets every menu item bind its CommandParameter the same way regardless of which control raised
/// the context menu, always producing the flat List&lt;GitBranch&gt; the branch commands expect.
/// </summary>
public class PlacementTargetToBranchesConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            ListView listView => listView.SelectedItems.OfType<GitBranch>().ToList(),
            TreeView { SelectedItem: BranchTreeLeaf leaf } => new List<GitBranch> { leaf.Branch },
            _ => new List<GitBranch>(),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
