using System.Windows;

namespace Svm.WpfCommon.Attached;

public static class FocusBehavior
{
    public static readonly DependencyProperty InitialFocusElementProperty =
        DependencyProperty.RegisterAttached(
            "InitialFocusElement",
            typeof(string),
            typeof(FocusBehavior),
            new PropertyMetadata(null, OnInitialFocusElementChanged));

    public static void SetInitialFocusElement(DependencyObject obj, string value)
    {
        obj.SetValue(InitialFocusElementProperty, value);
    }

    public static string GetInitialFocusElement(DependencyObject obj)
    {
        return (string)obj.GetValue(InitialFocusElementProperty);
    }

    private static void OnInitialFocusElementChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var element = d as FrameworkElement;
        if (element != null)
        {
            element.Loaded += (sender, args) =>
            {
                var target = element.FindName(e.NewValue as string) as UIElement;
                target?.Focus();
            };
        }
    }
}