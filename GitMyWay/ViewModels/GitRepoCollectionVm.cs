using System.Collections.ObjectModel;

namespace GitMyWay.ViewModels;

public partial class GitRepoCollectionVm : AppVm
{
    private MainVm mainVm;
    private GitRepoVmBase? _selectedRepo;

    public GitRepoCollectionVm(MainVm mainVm)
    {
        this.mainVm = mainVm;
    }

    // Hand-written: the getter has a side effect -- selecting the "+" tab (a NewGitRepoVm)
    // is what inserts a new repo tab. [ObservableProperty] cannot express that.
    public GitRepoVmBase SelectedRepo
    {
        get => RepoSelected(_selectedRepo);
        set => SetProperty(ref _selectedRepo, value);
    }

    private GitRepoVmBase RepoSelected(GitRepoVmBase? repoBase)
    {
        if (repoBase is NewGitRepoVm)
        {
            var f = Repos.Count;
            var m = new GitRepoVm(mainVm)
            {
                Name = "New Repo"
            };
            Repos.Insert(f - 1, m);
            return m;
        }
        else if (repoBase is GitRepoVm gitRepoVm)
        {
            gitRepoVm.RefreshRepository();
        }
        return repoBase;
    }

    public ObservableCollection<GitRepoVmBase> Repos { get; set; } = [];

    internal void Start()
    {
        var configs = mainVm.Configs;
        foreach (var config in configs.Repos)
        {
            var m = new GitRepoVm(mainVm);
            Repos.Add(m);
            m.Start(config);
        }
        Repos.Add(new NewGitRepoVm(mainVm));
    }
}
