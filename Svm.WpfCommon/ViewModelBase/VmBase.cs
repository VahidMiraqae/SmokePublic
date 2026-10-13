using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace Svm.WpfCommon.ViewModelBase;

public abstract class VmBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected VmBase()
    {
        ConfigureCommands();
    }

    protected void On<T>(ref T field, T value, [CallerMemberName] string propName = null, Action action = null)
    {
        var changed = !object.Equals(field, value);
        field = value;
        if (changed)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
            action?.Invoke();
        }
    }

    protected void On(string propName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
    }

    protected void RunAsync(Action action)
    {
        Application.Current.Dispatcher.InvokeAsync(action);
    }

    protected void RunByUI(Action action) => Application.Current.Dispatcher.Invoke(action);

    protected virtual void ConfigureCommands()
    {

    }
}
