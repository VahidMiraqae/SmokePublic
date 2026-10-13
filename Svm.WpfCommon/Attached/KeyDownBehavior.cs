namespace Svm.WpfCommon.Attached;

using System.Windows;
using System.Windows.Input;

public static class KeyDownBehavior
{
    // Dependency property for command
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.RegisterAttached(
            "Command",
            typeof(ICommand),
            typeof(KeyDownBehavior),
            new PropertyMetadata(null, OnCommandChanged));

    // Dependency property for command parameter
    public static readonly DependencyProperty CommandParameterProperty =
        DependencyProperty.RegisterAttached(
            "CommandParameter",
            typeof(object),
            typeof(KeyDownBehavior),
            new PropertyMetadata(null));

    // Getter for Command
    public static ICommand GetCommand(DependencyObject obj)
    {
        return (ICommand)obj.GetValue(CommandProperty);
    }

    // Setter for Command
    public static void SetCommand(DependencyObject obj, ICommand value)
    {
        obj.SetValue(CommandProperty, value);
    }

    // Getter for CommandParameter
    public static object GetCommandParameter(DependencyObject obj)
    {
        return obj.GetValue(CommandParameterProperty);
    }

    // Setter for CommandParameter
    public static void SetCommandParameter(DependencyObject obj, object value)
    {
        obj.SetValue(CommandParameterProperty, value);
    }

    // Handle command changes
    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var element = d as FrameworkElement;
        if (element != null)
        {
            if (e.OldValue != null)
            {
                element.KeyDown -= OnMouseDoubleClick;
            }
            if (e.NewValue != null)
            {
                element.KeyDown += OnMouseDoubleClick;
            }
        }
    }

    // Handle double-click event
    private static void OnMouseDoubleClick(object sender, KeyEventArgs e)
    {
        var element = sender as FrameworkElement;
        if (element != null)
        {
            var command = GetCommand(element);
            var parameter = GetCommandParameter(element);

            if (command != null && command.CanExecute(parameter))
            {
                command.Execute(parameter);
            }
        }
    }
}
