using Svm.Common.JiraInCSharp;

namespace GitMyWay.ViewModels;

public abstract partial class TaskBaseVm : AppVm
{
    protected MainVm mainVm;

    public TaskBaseVm(MainVm mainVm)
    {
        this.mainVm = mainVm;
    }

    protected async Task JiraWorks(JiraApiCaller jac)
    {
        // Otherwise the old instance's tick loop keeps running (and periodically saving) in the
        // background forever -- MainVm.TaskMainVm's setter doesn't dispose the previous value.
        mainVm.TaskMainVm?.StopTicking();

        var f = new TaskMainVm(jac, mainVm);
        mainVm.TaskMainVm = f;
        await f.Refresh();
        mainVm.SaveConfig();
    }

    protected void JiraStopped()
    {
        mainVm.TaskMainVm?.StopTicking();
        mainVm.TaskLoginVm = new TaskLoginVm(mainVm);
    }
}
