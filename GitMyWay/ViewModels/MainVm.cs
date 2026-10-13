using CommunityToolkit.Mvvm.ComponentModel;
using Svm.Common.JiraInCSharp;
using Svm.Common.JiraInCSharp.ApiObjects;
using System.ComponentModel;
using System.Windows;

namespace GitMyWay.ViewModels;

public partial class MainVm : AppVm
{
    private TaskLoginVm _taskLoginVm;
    private TaskMainVm? _taskMainVm;

    public MainVm()
    {
        if (DesignerProperties.GetIsInDesignMode(new DependencyObject()))
        {
            TaskLoginVm = new(this);
            RepoCollection = new(this);
            TaskMainVm = new TaskMainVm(new JiraApiCaller("https://google.com", "Vahid", "23452"), this);
            TaskMainVm.DisplayTasks = [
                new() {
                    Summary = "Some interesting title",
                    IssuePageUrl = "http://google.com",
                    Status = new IssueStatus() { Name = "Dead" },
                    Assignee = new JiraUser() { DisplayName = "Vahid" },
                    Key = "SLWEB-11929"
                },
                new() {
                    Summary = "Another not that much interesting task",
                    IssuePageUrl = "http://soft98.ir",
                    Status = new IssueStatus() { Name = "So Good" },
                    Assignee = new JiraUser() { DisplayName = "Kamran" },
                    Key = "SLWEB-10523"
                }
                ];
            RepoCollection = new GitRepoCollectionVm(this);
        }
        else
        {
            TaskLoginVm = new(this);
            RepoCollection = new(this);
            TaskViewModel = TaskLoginVm;
        }
    }

    [ObservableProperty]
    public partial bool IsJiraConfiged { get; set; }

    [ObservableProperty]
    public partial TaskBaseVm TaskViewModel { get; set; }

    [ObservableProperty]
    public partial GitRepoCollectionVm RepoCollection { get; set; }

    // Hand-written: both setters swap the active task view and the Jira flag, unconditionally.
    public TaskLoginVm TaskLoginVm
    {
        get => _taskLoginVm;
        set
        {
            SetProperty(ref _taskLoginVm, value);
            TaskViewModel = value;
            IsJiraConfiged = false;
        }
    }

    public TaskMainVm? TaskMainVm
    {
        get => _taskMainVm;
        set
        {
            SetProperty(ref _taskMainVm, value);
            TaskViewModel = value;
            IsJiraConfiged = true;
        }
    }

    public AppConfigurations Configs { get; private set; } = new();

    public async Task LoadConfig()
    {
        Configs = AppConfigurations.Load(this);
        await TaskLoginVm.Login();
        RepoCollection.Start();
    }

    public void SaveConfig()
    {
        AppConfigurations.Save(this);
    }
}
