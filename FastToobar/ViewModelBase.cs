//using System.ComponentModel;
//using System.Runtime.CompilerServices;

//namespace FastToobar;

//public class ViewModelBase : INotifyPropertyChanged
//{
//    public event PropertyChangedEventHandler? PropertyChanged;
//    private Dictionary<string, object> _ = [];

//    protected T Get<T>([CallerMemberName] string p = "")
//    {
//        return (T)_.GetValueOrDefault(p, default(T));
//    }

//    protected void Set(object value, [CallerMemberName] string p = "")
//    {
//        _[p] = value;
//        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
//    }
//}
