using System.Windows;

namespace GitMyWay;

/// <summary>
/// A <see cref="Freezable"/> carries its inheritance context, so a proxy declared in a
/// <c>DataGrid.Resources</c> dictionary picks up the grid's DataContext. That lets
/// <c>DataGridColumn</c> -- which lives outside the visual tree and therefore has no
/// DataContext of its own -- bind its Header and Visibility back to the view model.
/// </summary>
public class BindingProxy : Freezable
{
    public static readonly DependencyProperty DataProperty =
        DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy));

    public object Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    protected override Freezable CreateInstanceCore() => new BindingProxy();
}
