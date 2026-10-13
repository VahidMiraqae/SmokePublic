namespace Svm.WpfCommon.ViewModelBase;

public interface ITab
{
    object Header { get; set; }
    bool Visible { get; set; }
    bool IsEnabled { get; set; }
}
