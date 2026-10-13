using System.Diagnostics;

namespace FastToobar.ToolbarButtons;

public class FileOpenButton : FastButton
{
    public string Path { get; set { On(ref field, value); } }

    public FileOpenButton()
    {
        Action = new AsyncRelayCommand<object?>(Action1);
    }

    private async Task Action1(object? obj)
    {
        Process.Start("explorer", Path);
    }
}

public class CommandButton : FastButton
{
    public string Args { get; set { On(ref field, value); } }
    public string Filename { get; set { On(ref field, value); } }
    public bool Wait { get; set { On(ref field, value); } }

    public CommandButton()
    {
        Wait = true;
        Action = new AsyncRelayCommand<object?>(Action1);
    }

    private async Task Action1(object? obj)
    {
        var psi = new ProcessStartInfo();
        psi.FileName = Filename;
        psi.Arguments = Args;
        psi.CreateNoWindow = true;
        var s = Process.Start(psi);
        if (Wait)
        {
            await s.WaitForExitAsync();
        }
    }
}

public class DisplayButton : FastButton
{
    public DisplayButton()
    {
        Action = new AsyncRelayCommand<object>(Action1);
    }

    private async Task Action1(object? arg)
    {

    }
}