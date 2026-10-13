using GitMyWay.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace GitMyWay;

internal class GitRepoTabTemplateSelector : DataTemplateSelector
{
    public DataTemplate Tab { get; set; }

    public override DataTemplate SelectTemplate(object item, DependencyObject container)
    {
        if (item is GitRepoVm vm)
        {
            return Tab;
        }
        return base.SelectTemplate(item, container);
    }
}
