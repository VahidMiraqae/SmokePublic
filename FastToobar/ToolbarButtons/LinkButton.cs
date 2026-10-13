using System.Diagnostics;

namespace FastToobar.ToolbarButtons;

public class LinkButton : FastButton
{
    public string Link { get ; set {On(ref field, value);} }
    public LinkButton()
    {
        Action = new AsyncRelayCommand<object?>(Action1);
    }
    private async Task Action1(object parameter)
    {
        Process.Start("explorer", Link);
    }
}
