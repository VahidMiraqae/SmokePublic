using CommunityToolkit.Mvvm.ComponentModel;

namespace GitMyWay.ViewModels;

public partial class GitRepoVmBase : AppVm
{
    protected MainVm mainVm;

    public GitRepoVmBase(MainVm mainVm)
    {
        this.mainVm = mainVm;
    }

    [ObservableProperty]
    public partial string Name { get; set; }
}
