using FastToobar.ToolbarButtons;
using Svm.WpfCommon.ViewModelBase;

namespace FastToobar;

public class MainViewModel : VmBase
{
    public MainViewModel()
    {
        Buttons = [
            new TimerButton(),
            new DirectoryOpenButton(){ Name = "Vahid", DirectoryPath = @"D:\vahid"},
            new DirectoryOpenButton(){ Name = "Sql Trunk", DirectoryPath = @"Q:\Desktop Resource\SQL\RTProSL\Trunk"},
            new FileOpenButton(){ Name = "SSMS", Path = @"D:\vahid\source\SSMS\SSMS.ssmssln"},
            new FileOpenButton(){ Name = "Project", Path = @"D:\vahid\source\RTProDevTools - Slim\RTProDevTools.sln"},
            new FileOpenButton(){ Name = "Fast", Path = @"D:\vahid\source\Fast\Fast.slnx"},
            new FileOpenButton(){ Name = "Notes", Path = @"D:\vahid\notes.md"},
            new LinkButton(){ Name = "COP", Link = "https://it.rentaltracker.net/browse/SLWEB-9308"},
            new LinkButton(){ Name = "COM", Link = "https://it.rentaltracker.net/browse/SLWEB-5353"},
            new LinkButton(){ Name = "Task", Link = "https://it.rentaltracker.net/secure/Dashboard.jspa"},
            new LinkButton(){ Name = "MR", Link = "https://gitlab.npgnasr.com/dashboard/projects"},
            new LinkButton(){ Name = "153", Link = "http://192.168.1.153"},
            new CommandButton() { Name = "Sql Project",
                Filename = """"C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\IDE\devenv.exe"""",
                Args = """"D:\vahid\source\TrunkMirror"""",
                Wait = false
            },
            new CommandButton() { Name = "↓ Trunk",
                Filename = """robocopy""",
                Args = """
                        "Q:\Desktop Resource\SQL\RTProSL\Trunk" "D:\vahid\source\TrunkMirror" /E"
                        """
            },
            new CommandButton() { Name = "↓ UI",
                Filename = """robocopy""",
                Args = """
                        "Q:\Releases\Production\wwwroot" "C:\Users\Vahid\source\repos\RTProSLWeb\RTProSL.Presentation\wwwroot" /mir /XD "_content"
                        """
            },
            new CommandButton() { Name = "↓ UI PV",
                Filename = """robocopy""",
                Args = """
                        "Q:\ReleasesPV\Production\wwwroot" "C:\Users\Vahid\source\repos\RTProSLWeb\RTProSL.Presentation\wwwroot" /mir
                        """
            },
            new DisplayButton() { Name = CodeReviewer() }
        ];
    }
    public List<FastButton> Buttons { get; set; }

    private string CodeReviewer()
    {
        var list = new List<string>() { "Vahid", "Iman", "Kamran" };
        var start = new DateTime(2025, 12, 20);
        var m = (int)((DateTime.Now - start).TotalDays / 7);
        return list[m % 3];
    }
}
