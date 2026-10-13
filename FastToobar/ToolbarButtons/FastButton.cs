using Svm.WpfCommon.ViewModelBase;

namespace FastToobar.ToolbarButtons;

public class FastButton : VmBase
{
    public string Name { get; set { On(ref field, value); } }
    public AsyncRelayCommandBase Action { get; set; }
}
