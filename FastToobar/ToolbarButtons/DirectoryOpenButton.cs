using System.Diagnostics;

namespace FastToobar.ToolbarButtons;

public class DirectoryOpenButton : FastButton
{
    public string DirectoryPath { get; set { On(ref field, value); } }

    public DirectoryOpenButton()
    {
        Action = new AsyncRelayCommand<object?>(Action1);
    }

    private async Task Action1(object obj)
    {
        Process.Start("explorer", DirectoryPath);
    }
}
