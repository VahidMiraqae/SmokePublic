using CommunityToolkit.Mvvm.Input;
using GitMyWay.Views;
using Svm.Common.JiraInCSharp;
using System.Windows;

namespace GitMyWay.ViewModels;

public partial class TaskLoginVm : TaskBaseVm
{
    public TaskLoginVm(MainVm mainVm) : base(mainVm)
    {
    }

    [RelayCommand]
    private async Task LoginJira(object arg1, CancellationToken token)
    {
        var m = new JiraLoginWindow(this, mainVm);
        m.Owner = Application.Current.MainWindow;
        m.ShowDialog();
    }

    internal async Task Login()
    {
        var configs = mainVm.Configs;
        if (configs.IsJiraConfiged)
        {
            await LoginInternal(configs.JiraUsername, configs.JiraPassword, false);
        }
        else
        {
            JiraStopped();
        }
    }

    public async Task Login(string username, string password)
    {
        await LoginInternal(username, password, true);
    }

    private async Task LoginInternal(string username, string password, bool reset)
    {
        var m = await JiraApiCaller.Create(mainVm.Configs.JiraHost, username, password);

        if (m.IsOk)
        {
            await JiraWorks(m);
        }
        else
        {
            JiraStopped();
        }
    }
}
