using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Svm.WpfCommon.Attached;

public static class TextChangedBehavior
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached("Command", typeof(ICommand), typeof(TextChangedBehavior), new PropertyMetadata(null, OnCommandChanged));

    public static readonly DependencyProperty CommandParameterProperty = DependencyProperty.RegisterAttached("CommandParameter", typeof(object), typeof(TextChangedBehavior), new PropertyMetadata(null));

    public static ICommand GetCommand(DependencyObject d) => (ICommand)d.GetValue(CommandProperty);
    public static void SetCommand(DependencyObject d, ICommand value) => d.SetValue(CommandProperty, value);

    public static object GetCommandParameter(DependencyObject d) => d.GetValue(CommandParameterProperty);
    public static void SetCommandParameter(DependencyObject d, object value) => d.SetValue(CommandParameterProperty, value);

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBox ctb1)
        {
            if (e.OldValue is not null)
            {
                ctb1.TextChanged -= OnTextChanged;
            }
            if (e.NewValue is not null)
            {
                ctb1.TextChanged += OnTextChanged;
                System.Timers.Timer _textChangeTimer;
                _textChangeTimer = new System.Timers.Timer();
                _textChangeTimer.AutoReset = false;
                _textChangeTimer.Elapsed += (a, b) => fa(d);
                timers.Add(d, _textChangeTimer);
            }
        }
    }

    private static void fa(object? sender)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dp = sender as DependencyObject;
            var command = GetCommand(dp);
            var parameter = GetCommandParameter(dp);

            if (command != null && command.CanExecute(parameter))
            {
                command.Execute(parameter);
            }

        });
    }

    private static Dictionary<object, System.Timers.Timer> timers = [];
    private static void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is FrameworkElement dp)
        {
            if (sender is TextBox tb && !tb.IsKeyboardFocused)
            {
                return;
            }
            var binding1 = dp.GetBindingExpression(CommandProperty);
            if (binding1 is BindingExpression bindingExpression)
            {
                var binding = bindingExpression.ParentBinding;
                int delay = binding.Delay;
                if (delay > 0)
                {
                    timers[dp].Interval = delay;
                    timers[dp].Stop();
                    timers[dp].Start();
                    return;
                }
            }
            else if (binding1 is not null)
            {
                fa(dp);
            }
        }
    }
}
