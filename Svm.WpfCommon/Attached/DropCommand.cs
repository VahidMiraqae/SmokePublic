namespace Svm.WpfCommon.Attached;

using System.Windows;
using System.Windows.Input;

public class DropCommand
{
    // Dependency property for ICommand
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.RegisterAttached(
            "Command",
            typeof(ICommand),
            typeof(DropCommand),
            new PropertyMetadata(null, OnCommandChanged));

    // Dependency property for CommandParameter
    public static readonly DependencyProperty CommandParameterProperty =
        DependencyProperty.RegisterAttached(
            "CommandParameter",
            typeof(object),
            typeof(DropCommand),
            new PropertyMetadata(null));

    // Dependency property for AllowedEffects (optional)
    public static readonly DependencyProperty AllowedEffectsProperty =
        DependencyProperty.RegisterAttached(
            "AllowedEffects",
            typeof(DragDropEffects),
            typeof(DropCommand),
            new PropertyMetadata(DragDropEffects.Copy | DragDropEffects.Move));

    // Get/Set methods for Command
    public static void SetCommand(DependencyObject obj, ICommand value)
    {
        obj.SetValue(CommandProperty, value);
    }

    public static ICommand GetCommand(DependencyObject obj)
    {
        return (ICommand)obj.GetValue(CommandProperty);
    }

    // Get/Set methods for CommandParameter
    public static void SetCommandParameter(DependencyObject obj, object value)
    {
        obj.SetValue(CommandParameterProperty, value);
    }

    public static object GetCommandParameter(DependencyObject obj)
    {
        return obj.GetValue(CommandParameterProperty);
    }

    // Get/Set methods for AllowedEffects
    public static void SetAllowedEffects(DependencyObject obj, DragDropEffects value)
    {
        obj.SetValue(AllowedEffectsProperty, value);
    }

    public static DragDropEffects GetAllowedEffects(DependencyObject obj)
    {
        return (DragDropEffects)obj.GetValue(AllowedEffectsProperty);
    }

    // Event handler when command property changes
    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var uiElement = d as UIElement;
        if (uiElement == null) return;

        if (e.OldValue != null)
        {
            // Unsubscribe from events
            uiElement.DragEnter -= OnDragEnter;
            uiElement.DragOver -= OnDragOver;
            uiElement.Drop -= OnDrop;
        }

        if (e.NewValue != null)
        {
            // Subscribe to events
            uiElement.AllowDrop = true;
            uiElement.DragEnter += OnDragEnter;
            uiElement.DragOver += OnDragOver;
            uiElement.Drop += OnDrop;
        }
    }

    private static void OnDragEnter(object sender, DragEventArgs e)
    {
        var element = sender as UIElement;
        if (element == null) return;

        var command = GetCommand(element);
        var parameter = GetCommandParameter(element);
        var allowedEffects = GetAllowedEffects(element);

        // Check if command can execute
        if (command != null && command.CanExecute(parameter))
        {
            e.Effects = allowedEffects;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        var element = sender as UIElement;
        if (element == null) return;

        var command = GetCommand(element);
        var parameter = GetCommandParameter(element);
        var allowedEffects = GetAllowedEffects(element);

        // Check if command can execute
        if (command != null && command.CanExecute(parameter))
        {
            e.Effects = allowedEffects;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private static void OnDrop(object sender, DragEventArgs e)
    {
        var element = sender as UIElement;
        if (element == null) return;

        var command = GetCommand(element);

        if (command != null && command.CanExecute(e.Data))
        {
            // Execute command with drag data as parameter
            command.Execute(e.Data);
        }

        e.Handled = true;
    }
}