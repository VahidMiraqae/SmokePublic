using CommunityToolkit.Mvvm.ComponentModel;
using Svm.Common;
using Svm.Common.GitInCSharp;
using System.Collections.ObjectModel;
using System.IO;

namespace GitMyWay.ViewModels;

public partial class GitRepoVm : GitRepoVmBase
{
    private GitRepo _repo;

    // Resolved once per RefreshRepository rather than on demand, so CanExecute checks (which WPF
    // calls very frequently) don't shell out to git on every requery.
    private GitRemoteInfo? _remoteInfo;

    /// <summary>Remembered per repo so the Create Merge Request prompt starts pre-filled next time.</summary>
    public string? LastMergeRequestTargetBranch { get; set; }

    /// <summary>User-chosen tab name. Null means "use the repository folder's name" -- Name keeps
    /// following RepositoryDir's folder name on every refresh until this is set.</summary>
    public string? CustomName { get; set; }

    // Folders the user has manually expanded, keyed by full "/"-joined path -- everything else
    // defaults to collapsed. This means a brand new GitRepoVm (i.e. a repo tab as the app first
    // loads it) always starts fully collapsed, since the set starts empty; expanding anything adds
    // it here and it stays expanded for the rest of the session (in memory only, not persisted
    // across an app restart) -- BuildFolderTree/BuildStashesNode/BuildTagsNode/
    // BuildRemoteBranchesNode all consult it every time they create a fresh node, which otherwise
    // happens on almost every command and would keep snapping every folder back to its default.
    private readonly HashSet<string> _expandedFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>See KeyFor/NotifyNodeSelected -- lets RefreshBranches re-select whatever leaf
    /// (branch, stash, tag, or remote-only branch) was selected before the tree got rebuilt.</summary>
    private string? _selectedNodeKey;

    public GitRepoVm(MainVm mainVm) : base(mainVm)
    {
        // Partial properties cannot carry initializers, so the former field initializers live here.
        // Branches must exist before Filter1 can run.
        OriginalBranches = [];
        BranchTree = [];
        PinnedBranchList = [];
        Commits = [];
        Stashes = [];
        Tags = [];
        RemoteBranches = [];
    }

    [ObservableProperty]
    public partial string PinCommandHeader { get; set; }

    public HashSet<string> PinnedBranches { get; set; } = [];

    [ObservableProperty]
    public partial string RepositoryDir { get; set; }

    [ObservableProperty]
    public partial GitBranch SelectedBranch { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<GitCommitLog> Commits { get; set; }

    /// <summary>Repo-wide, unlike Commits -- refreshed alongside the branch list rather than on
    /// SelectedBranch change, since a stash isn't attached to any one branch.</summary>
    [ObservableProperty]
    public partial ObservableCollection<GitStash> Stashes { get; set; }

    /// <summary>Repo-wide, same reasoning and refresh timing as Stashes -- a tag isn't attached to
    /// any one branch either.</summary>
    [ObservableProperty]
    public partial ObservableCollection<GitTag> Tags { get; set; }

    /// <summary>Remote-tracking branches with no local branch of their own -- a branch that
    /// already has a same-named local branch is deliberately excluded here, since it's already
    /// shown (with its own tracking info) among the real branches below.</summary>
    [ObservableProperty]
    public partial ObservableCollection<string> RemoteBranches { get; set; }

    [ObservableProperty]
    public partial string DeveloperName { get; set; }

    [ObservableProperty]
    public partial List<GitBranch> OriginalBranches { get; set; }

    /// <summary>Branches grouped into folders by "/" in their name (e.g. "feature/login" under a
    /// "feature" folder), rebuilt every refresh from the (possibly filtered) branch list.</summary>
    [ObservableProperty]
    public partial ObservableCollection<BranchTreeNode> BranchTree { get; set; }

    /// <summary>Flat quick-access list shown above the tree -- Pin no longer reorders branches
    /// within the tree itself, it just adds them here.</summary>
    [ObservableProperty]
    public partial ObservableCollection<GitBranch> PinnedBranchList { get; set; }

    [ObservableProperty]
    public partial string Filter { get; set; }

    public bool IsOk => _repo?.IsValid ?? false;

    /// <summary>Paused rebase/merge/cherry-pick/revert/bisect, re-checked on every branch refresh
    /// (i.e. after virtually every mutating command, including Abort/Continue/Skip themselves).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AbortOperationCommand))]
    [NotifyCanExecuteChangedFor(nameof(ContinueOperationCommand))]
    [NotifyCanExecuteChangedFor(nameof(SkipOperationCommand))]
    public partial GitOperationState OperationState { get; set; }

    /// <summary>Drives the in-progress banner's visibility in GitRepoBody.</summary>
    public bool IsInOperation => OperationState != GitOperationState.None;

    public string OperationLabel => OperationState switch
    {
        GitOperationState.Rebasing => "Rebase",
        GitOperationState.Merging => "Merge",
        GitOperationState.CherryPicking => "Cherry-pick",
        GitOperationState.Reverting => "Revert",
        GitOperationState.Bisecting => "Bisect",
        _ => "",
    };

    // Merge has no --continue/--skip of its own (resolve conflicts and Commit instead), and only
    // rebase supports skipping a step outright.
    public bool ShowContinueButton => OperationState is GitOperationState.Rebasing or GitOperationState.CherryPicking or GitOperationState.Reverting;
    public bool ShowSkipButton => OperationState == GitOperationState.Rebasing;

    partial void OnOperationStateChanged(GitOperationState value)
    {
        OnPropertyChanged(nameof(IsInOperation));
        OnPropertyChanged(nameof(OperationLabel));
        OnPropertyChanged(nameof(ShowContinueButton));
        OnPropertyChanged(nameof(ShowSkipButton));
    }

    partial void OnRepositoryDirChanged(string value) => RefreshRepository();

    partial void OnSelectedBranchChanged(GitBranch value) => RefreshCommits();

    partial void OnFilterChanged(string value) => Filter1();

    private void Filter1()
    {
        var filtered = string.IsNullOrWhiteSpace(Filter)
            ? OriginalBranches
            : OriginalBranches.Where(a => a.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase)).ToList();

        // Unlike Stashes/Tags, remote-only branch names ARE filtered by the same Filter box --
        // "search remote branches too" was the whole point of adding this. The node itself still
        // shows/hides based on the unfiltered RemoteBranches.Count, same as Stashes/Tags: a repo
        // with no remote-only branches at all should look exactly like it did before this existed,
        // rather than an empty "Remote" node appearing just because the filter matched nothing.
        var filteredRemote = string.IsNullOrWhiteSpace(Filter)
            ? RemoteBranches
            : RemoteBranches.Where(n => n.Contains(Filter, StringComparison.OrdinalIgnoreCase));

        // Stashes/Tags/Remote sit above the real branch tree, unsorted -- built separately and
        // prepended rather than fed through BuildBranchTree/SortTree, which only know about real
        // branch folders/leaves. Hidden entirely when empty, same as the boxes Stashes/Tags replaced.
        var tree = new ObservableCollection<BranchTreeNode>();
        if (Stashes.Count > 0) tree.Add(BuildStashesNode());
        if (Tags.Count > 0) tree.Add(BuildTagsNode());
        if (RemoteBranches.Count > 0) tree.Add(BuildRemoteBranchesNode(filteredRemote));
        foreach (var node in BuildBranchTree(filtered)) tree.Add(node);

        BranchTree = tree;
        PinnedBranchList = new ObservableCollection<GitBranch>(filtered.Where(a => a.IsPinned));
    }

    private StashesRootNode BuildStashesNode()
    {
        var node = new StashesRootNode
        {
            Name = "Stashes",
            Owner = this,
            IsExpanded = _expandedFolders.Contains(StashesRootNode.PersistenceKey),
        };
        foreach (var stash in Stashes)
        {
            node.Children.Add(new StashTreeLeaf { Name = stash.Message, Stash = stash, Owner = this });
        }
        return node;
    }

    private TagsRootNode BuildTagsNode()
    {
        var node = new TagsRootNode
        {
            Name = "Tags",
            Owner = this,
            IsExpanded = _expandedFolders.Contains(TagsRootNode.PersistenceKey),
        };
        foreach (var tag in Tags)
        {
            node.Children.Add(new TagTreeLeaf { Name = tag.Name, Tag = tag, Owner = this });
        }
        return node;
    }

    private RemoteBranchesRootNode BuildRemoteBranchesNode(IEnumerable<string> names)
    {
        var node = new RemoteBranchesRootNode
        {
            Name = "Remote",
            Owner = this,
            IsExpanded = _expandedFolders.Contains(RemoteBranchesRootNode.PersistenceKey),
        };
        // Same "/"-folder grouping as real branches (e.g. "feature/login"/"feature/logout" under
        // one "feature" folder), reusing BuildFolderTree with a "remote/" key prefix so a local
        // "feature" folder and a remote-only "feature" folder never share the same
        // _expandedFolders entry -- expanding one must not silently expand the other, and
        // both are a genuinely common case (not the rare hypothetical a plain "Stashes"/"Tags"
        // name collision would be), since the same feature-branch convention usually applies to
        // both local and not-yet-checked-out-locally branches alike.
        foreach (var child in BuildFolderTree(names, n => n,
            (n, leafName) => new RemoteBranchTreeLeaf { Name = leafName, BranchName = n, Owner = this },
            keyPrefix: "remote/"))
        {
            node.Children.Add(child);
        }
        return node;
    }

    /// <summary>Groups branches into folders by "/" in their name, e.g. "feature/login" and
    /// "feature/logout" both land under one "feature" folder. Reuses an existing folder node at
    /// the same path rather than creating a duplicate sibling.</summary>
    private ObservableCollection<BranchTreeNode> BuildBranchTree(IEnumerable<GitBranch> branches) =>
        BuildFolderTree(branches, b => b.Name, (b, leafName) => new BranchTreeLeaf { Name = leafName, Branch = b, Owner = this });

    /// <summary>Shared by real branches and remote-only branch names -- the two only differ in
    /// what leaf node wraps each item and (for remote-only branches) a key prefix so their
    /// folders' collapse-state persistence can never collide with a real branch folder of the
    /// same name (see BuildRemoteBranchesNode).</summary>
    private ObservableCollection<BranchTreeNode> BuildFolderTree<T>(
        IEnumerable<T> items, Func<T, string> getName, Func<T, string, BranchTreeNode> makeLeaf, string keyPrefix = "")
    {
        var root = new ObservableCollection<BranchTreeNode>();
        foreach (var item in items)
        {
            var segments = getName(item).Split('/');
            var siblings = root;
            var pathSoFar = "";
            for (var i = 0; i < segments.Length - 1; i++)
            {
                pathSoFar = pathSoFar.Length == 0 ? segments[i] : $"{pathSoFar}/{segments[i]}";
                var key = keyPrefix + pathSoFar;
                var folder = siblings.OfType<BranchTreeFolder>().FirstOrDefault(f => f.FullPath == key);
                if (folder is null)
                {
                    folder = new BranchTreeFolder
                    {
                        Name = segments[i],
                        FullPath = key,
                        Owner = this,
                        IsExpanded = _expandedFolders.Contains(key),
                    };
                    siblings.Add(folder);
                }
                siblings = folder.Children;
            }
            siblings.Add(makeLeaf(item, segments[^1]));
        }
        SortTree(root);
        return root;
    }

    /// <summary>Folders before branches at each level (both alphabetical); branches that track a
    /// remote come first within their level too, matching the old flat list's ordering.</summary>
    private static void SortTree(ObservableCollection<BranchTreeNode> nodes)
    {
        var sorted = nodes
            .OrderBy(n => n is BranchTreeFolder ? 0 : 1)
            .ThenBy(n => n is BranchTreeLeaf leaf && !leaf.Branch.HasRemote ? 1 : 0)
            .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        nodes.Clear();
        foreach (var node in sorted) nodes.Add(node);

        foreach (var folder in sorted.OfType<BranchTreeFolder>())
        {
            SortTree(folder.Children);
        }
    }

    // Identifies a leaf independent of its (freshly rebuilt on every refresh) node instance, so a
    // refresh can re-select "the same logical thing" afterward regardless of which of the four
    // leaf types it is. Folders/root containers deliberately have no key -- selecting one already
    // clears SelectedBranch (see NotifyNodeSelected) and isn't worth preserving across a refresh.
    private static string? KeyFor(BranchTreeNode? node) => node switch
    {
        BranchTreeLeaf b => $"branch:{b.Branch.Name}",
        StashTreeLeaf s => $"stash:{s.Stash.Ref}",
        TagTreeLeaf t => $"tag:{t.Tag.Name}",
        RemoteBranchTreeLeaf r => $"remote:{r.BranchName}",
        _ => null,
    };

    private static BranchTreeNode? FindNodeByKey(IEnumerable<BranchTreeNode> nodes, string? key)
    {
        if (key is null) return null;
        foreach (var node in nodes)
        {
            if (KeyFor(node) == key) return node;
            var children = node switch
            {
                BranchTreeFolder f => f.Children,
                StashesRootNode s => (IEnumerable<BranchTreeNode>)s.Children,
                TagsRootNode t => t.Children,
                RemoteBranchesRootNode r => r.Children,
                _ => null,
            };
            if (children is null) continue;
            var found = FindNodeByKey(children, key);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>A tree node's IsSelected turned on -- a leaf resolves to its branch; a folder (or
    /// a Stash/Tag/Remote leaf) resolves to null, so double-clicking a folder to expand it can't
    /// accidentally check out whatever branch happened to be selected before. _selectedNodeKey is
    /// tracked for every leaf type, though, purely so RefreshBranches can re-select it afterward --
    /// unlike SelectedBranch, this doesn't get reset to null for a non-branch leaf.</summary>
    internal void NotifyNodeSelected(BranchTreeNode node)
    {
        SelectedBranch = (node as BranchTreeLeaf)?.Branch;
        _selectedNodeKey = KeyFor(node);
    }

    internal void NotifyFolderExpandedChanged(string fullPath, bool isExpanded)
    {
        if (isExpanded) _expandedFolders.Add(fullPath);
        else _expandedFolders.Remove(fullPath);
    }

    public void RefreshRepository()
    {
        RunAsync(async () =>
        {
            // Both the repo-validity check and the remote-url lookup shell out to git, so do them
            // off the UI thread -- otherwise every keystroke in the Repository textbox (this is
            // driven by UpdateSourceTrigger=PropertyChanged) blocks the UI for a git subprocess.
            var (repo, remoteInfo) = await Task.Run(() =>
            {
                var r = new GitRepo(RepositoryDir);
                var info = r.IsValid ? GitRemoteParser.Parse(r.GetRemoteUrl()) : null;
                return (r, info);
            });

            _repo = repo;
            if (!_repo.IsValid)
            {
                _remoteInfo = null;
            }
            else
            {
                Name = string.IsNullOrWhiteSpace(CustomName) ? Path.GetFileName(RepositoryDir) : CustomName;
                _remoteInfo = remoteInfo;
                RefreshBranches();
            }
        });
        mainVm.SaveConfig();
    }

    private void RefreshBranches()
    {
        RunAsync(async () =>
        {
            var previouslySelectedKey = _selectedNodeKey;
            (OriginalBranches, var remoteOnly) = await GetBranches();
            RemoteBranches = new ObservableCollection<string>(remoteOnly);
            // Recomputed here rather than only in RefreshRepository -- this runs after virtually
            // every mutating command, including Abort/Continue/Skip themselves, so the banner
            // reflects the outcome immediately rather than only after the next full repo refresh.
            OperationState = await Task.Run(() => _repo?.IsValid == true ? _repo.GetOperationState() : GitOperationState.None);
            Stashes = await LoadStashes();
            Tags = await LoadTags();
            Filter1();

            // Re-select the same leaf (branch, stash, tag, or remote-only branch) in the freshly-
            // rebuilt tree, if it's still there -- every Build*/BuildFolderTree method creates brand
            // new node instances every time, so the old selected instance can never be reused, only
            // matched by KeyFor's identity and re-selected, driving the same logic a user click would.
            var node = FindNodeByKey(BranchTree, previouslySelectedKey);
            if (node is not null) node.IsSelected = true;
        });
    }

    private async Task<(List<GitBranch> Branches, List<string> RemoteOnlyBranches)> GetBranches()
    {
        return await Task.Run(() =>
        {
            if (_repo?.IsValid != true)
            {
                return ([], new List<string>());
            }

            // `all: true` -- this used to be false, which is why remote-only branches (no local
            // branch of their own yet) were completely invisible and unsearchable: GetBranches
            // never even asked git about them in the first place.
            var branchesResult = _repo.GetBranches(doubleVerbose: true, all: true);
            if (!branchesResult.Succeeded)
            {
                // A transient git failure (e.g. a timeout) must not make every branch look like it
                // just vanished -- keep whatever was there before and let the next refresh retry.
                return (OriginalBranches, RemoteBranches.ToList());
            }

            // A non-current branch always has empty Changes, full stop -- only the checked-out
            // branch's own status check gets a "keep the previous value" fallback, and only when
            // that specific check fails (e.g. a timeout), rather than reading as "nothing changed".
            // Grouped rather than a plain ToDictionary: a duplicate Name here must never crash this
            // background refresh (it did -- see ExtractBranchName's "+" worktree-marker bug above),
            // so an unexpected duplicate just keeps its first Changes instead of throwing.
            var previousChanges = OriginalBranches
                .GroupBy(b => b.Name)
                .ToDictionary(g => g.Key, g => g.First().Changes);

            var parsed = GitBranchDoubleVerbose.ParseSimple(branchesResult.Output);
            // `git branch -a -vv` lists remote-tracking refs as "remotes/<remote>/<name>" lines --
            // ExtractBranchName's plain word-splitting already gives that whole "remotes/..."
            // string as Name for those (there's no marker+space prefix to strip), unlike a local
            // branch's plain short name, so this is enough to tell the two apart.
            var localEntries = parsed.Where(a => !a.Name.StartsWith("remotes/", StringComparison.Ordinal)).ToList();
            var remoteEntries = parsed.Where(a => a.Name.StartsWith("remotes/", StringComparison.Ordinal)).ToList();

            var branches = localEntries.ConvertAll(a =>
            {
                List<GitStatusShort> changes = [];
                if (a.IsCurrent)
                {
                    var statusResult = _repo.Status(true);
                    changes = statusResult.Succeeded
                        ? GitStatusShort.Make(statusResult.Output)
                        : previousChanges.GetValueOrDefault(a.Name, []);
                }
                return new GitBranch()
                {
                    Name = a.Name,
                    RemoteName = a.UpstreamBranch?.Replace("origin/", ""),
                    IsCheckedout = a.IsCurrent,
                    IsPinned = PinnedBranches?.Contains(a.Name) ?? false,
                    Changes = changes
                };
            });

            // Only "origin" is ever considered -- same single-remote assumption every other
            // command here already makes (Fetch/Push/PushTag/DeleteRemoteTag all hardcode "origin"
            // too). "remotes/origin/HEAD" is the remote's own symbolic default-branch pointer, not
            // a real branch (confirmed empirically: its line has no commit hash at all, just
            // "-> origin/master"), and is always excluded. A remote branch that already has a
            // same-named local branch is excluded too -- it's already shown above, with its own
            // tracking info.
            const string originPrefix = "remotes/origin/";
            var localNames = branches.ConvertAll(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var remoteOnly = remoteEntries
                .Where(a => a.Name.StartsWith(originPrefix, StringComparison.Ordinal))
                .Select(a => a.Name[originPrefix.Length..])
                .Where(name => name != "HEAD" && !localNames.Contains(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return (branches, remoteOnly);
        });
    }

    private void RefreshCommits()
    {
        if (SelectedBranch is null)
        {
            return;
        }
        RunAsync(async () =>
        {
            Commits = await LoadCommits();
        });
    }

    private async Task<ObservableCollection<GitCommitLog>> LoadCommits()
    {
        return await Task.Run(() =>
        {
            var list = GitCommitLog.Parse(_repo.GetLog(SelectedBranch.Name, 10));
            return new ObservableCollection<GitCommitLog>(list);
        });
    }

    private async Task<ObservableCollection<GitStash>> LoadStashes()
    {
        return await Task.Run(() =>
        {
            if (_repo?.IsValid != true) return [];
            var list = GitStash.Parse(_repo.GetStashList());
            return new ObservableCollection<GitStash>(list);
        });
    }

    private async Task<ObservableCollection<GitTag>> LoadTags()
    {
        return await Task.Run(() =>
        {
            if (_repo?.IsValid != true) return [];
            var list = GitTag.Parse(_repo.GetTags());
            return new ObservableCollection<GitTag>(list);
        });
    }

    internal void Start(RepoConfig repoConfig)
    {
        PinnedBranches = repoConfig.PinnedBranches?.SplitClean(',').ToHashSet() ?? [];
        // Set before RepositoryDir -- OnRepositoryDirChanged triggers RefreshRepository(), which
        // reads CustomName to decide whether Name should follow the folder name.
        CustomName = repoConfig.DisplayName;
        RepositoryDir = repoConfig.RepositoryDir;
        DeveloperName = repoConfig.DeveloperName;
        LastMergeRequestTargetBranch = repoConfig.LastMergeRequestTargetBranch;
    }
}
