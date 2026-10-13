namespace Svm.WpfCommon.Attached;

using System.Windows;
using System.Windows.Input;

public static class LoadedEventBehavior
{
    // Dependency Property for ICommand
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.RegisterAttached(
            "Command",
            typeof(ICommand),
            typeof(LoadedEventBehavior),
            new PropertyMetadata(null, OnCommandChanged));

    // Getter
    public static ICommand GetCommand(DependencyObject obj)
    {
        return (ICommand)obj.GetValue(CommandProperty);
    }

    // Setter
    public static void SetCommand(DependencyObject obj, ICommand value)
    {
        obj.SetValue(CommandProperty, value);
    }

    // Command parameter property (optional)
    public static readonly DependencyProperty CommandParameterProperty =
        DependencyProperty.RegisterAttached(
            "CommandParameter",
            typeof(object),
            typeof(LoadedEventBehavior),
            new PropertyMetadata(null));

    public static object GetCommandParameter(DependencyObject obj)
    {
        return obj.GetValue(CommandParameterProperty);
    }

    public static void SetCommandParameter(DependencyObject obj, object value)
    {
        obj.SetValue(CommandParameterProperty, value);
    }

    // Handler for when command property changes
    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var element = d as FrameworkElement;
        if (element == null) return;

        // Remove old handler if exists
        if (e.OldValue != null)
            element.Loaded -= OnElementLoaded;

        // Add new handler
        if (e.NewValue != null)
            element.Loaded += OnElementLoaded;
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        var element = sender as DependencyObject;
        if (element == null) return;

        var command = GetCommand(element);
        var parameter = GetCommandParameter(element);

        if (command != null && command.CanExecute(parameter))
            command.Execute(parameter);
    }
}