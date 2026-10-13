namespace Svm.WpfCommon.Attached;

using System.Windows;
using System.Windows.Input;

public static class EnterKeyCommandBehavior
{
    public static readonly DependencyProperty EnterCommandProperty =
        DependencyProperty.RegisterAttached(
            "EnterCommand",
            typeof(ICommand),
            typeof(EnterKeyCommandBehavior),
            new PropertyMetadata(null, OnEnterCommandChanged));

    public static void SetEnterCommand(DependencyObject obj, ICommand value)
    {
        obj.SetValue(EnterCommandProperty, value);
    }

    public static ICommand GetEnterCommand(DependencyObject obj)
    {
        return (ICommand)obj.GetValue(EnterCommandProperty);
    }

    private static void OnEnterCommandChanged(DependencyObject d,
        DependencyPropertyChangedEventArgs e)
    {
        var element = d as UIElement;
        if (element != null)
        {
            element.KeyDown += (sender, args) =>
            {
                if (args.Key == Key.Enter)
                {
                    var command = GetEnterCommand(element);
                    if (command?.CanExecute(null) == true)
                    {
                        command.Execute(null);
                    }
                }
            };
        }
    }
}