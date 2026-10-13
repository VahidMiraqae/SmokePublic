namespace Svm.WpfCommon.Attached;

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

public static class SpinBehavior
{
    public static readonly DependencyProperty IsSpinningProperty =
        DependencyProperty.RegisterAttached(
            "IsSpinning",
            typeof(bool),
            typeof(SpinBehavior),
            new PropertyMetadata(false, OnIsSpinningChanged));

    public static bool GetIsSpinning(DependencyObject obj)
    {
        return (bool)obj.GetValue(IsSpinningProperty);
    }

    public static void SetIsSpinning(DependencyObject obj, bool value)
    {
        obj.SetValue(IsSpinningProperty, value);
    }

    private static void OnIsSpinningChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var element = d as FrameworkElement;
        if (element == null) return;

        var isSpinning = (bool)e.NewValue;

        if (isSpinning)
        {
            StartSpinning(element);
        }
        else
        {
            StopSpinningAndReset(element);
        }
    }

    private static void StartSpinning(FrameworkElement element)
    {
        // Ensure transform exists
        if (element.RenderTransform == null || element.RenderTransform is not RotateTransform)
        {
            element.RenderTransform = new RotateTransform();
            element.RenderTransformOrigin = new Point(0.5, 0.5);
        }

        var animation = new DoubleAnimation
        {
            From = 0,
            To = 360,
            Duration = new Duration(System.TimeSpan.FromSeconds(1)),
            RepeatBehavior = RepeatBehavior.Forever
        };

        element.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, animation);
    }

    private static void StopSpinningAndReset(FrameworkElement element)
    {
        if (element.RenderTransform == null) return;

        element.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, null);

        if (element.RenderTransform is RotateTransform rotateTransform)
        {
            rotateTransform.Angle = 0;
        }
    }
}


public static class VisibilityBehavior
{
    // Using DependencyProperty as the backing store for IsVisible.  
    public static readonly DependencyProperty IsVisibleProperty =
        DependencyProperty.RegisterAttached(
            "IsVisible",
            typeof(bool),
            typeof(VisibilityBehavior),
            new PropertyMetadata(true, OnIsVisibleChanged));

    // Getter
    public static bool GetIsVisible(DependencyObject obj)
    {
        return (bool)obj.GetValue(IsVisibleProperty);
    }

    // Setter
    public static void SetIsVisible(DependencyObject obj, bool value)
    {
        obj.SetValue(IsVisibleProperty, value);
    }

    // Property changed callback
    private static void OnIsVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var element = d as FrameworkElement;
        if (element == null) return;

        var isVisible = (bool)e.NewValue;
        element.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
    }
}