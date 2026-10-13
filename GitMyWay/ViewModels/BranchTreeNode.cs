using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace GitMyWay.ViewModels;

/// <summary>
/// One row in the branch tree -- either a folder (a `/`-delimited name prefix shared by two or
/// more branches, e.g. "feature" for "feature/login") or a leaf wrapping a real <see cref="GitBranch"/>.
/// <see cref="IsSelected"/>/<see cref="IsExpanded"/> are bound two-way from a shared
/// <c>TreeViewItem</c> style -- WPF's <c>TreeView.SelectedItem</c> itself has no public setter, so
/// per-node <see cref="IsSelected"/> is the standard way to make tree selection MVVM-bindable both
/// ways (user click -&gt; ViewModel, and ViewModel -&gt; visual selection after a refresh).
/// </summary>
public abstract partial class BranchTreeNode : AppVm
{
    public required string Name { get; init; }

    internal GitRepoVm? Owner { get; set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    protected BranchTreeNode()
    {
        IsExpanded = true;
    }

    // Declared on the base so ONE shared TreeViewItem style can bind IsSelected/IsExpanded for
    // every node type without a binding failure on whichever ones don't have a Branch (folders,
    // and now the Stashes/Tags containers and their own leaves).
    partial void OnIsSelectedChanged(bool value)
    {
        if (value) Owner?.NotifyNodeSelected(this);
    }

    // Collapse-state persistence keys off a string path -- real branch folders use their "/"-
    // joined FullPath, the two singleton containers use their own fixed key (see
    // StashesRootNode/TagsRootNode.PersistenceKey) so a real top-level branch folder that happens
    // to be named "Stashes" or "Tags" collapses independently rather than sharing the same entry.
    partial void OnIsExpandedChanged(bool value)
    {
        var path = this switch
        {
            BranchTreeFolder folder => folder.FullPath,
            StashesRootNode => StashesRootNode.PersistenceKey,
            TagsRootNode => TagsRootNode.PersistenceKey,
            RemoteBranchesRootNode => RemoteBranchesRootNode.PersistenceKey,
            _ => null,
        };
        if (path is not null) Owner?.NotifyFolderExpandedChanged(path, value);
    }
}

public partial class BranchTreeFolder : BranchTreeNode
{
    public required string FullPath { get; init; }

    public ObservableCollection<BranchTreeNode> Children { get; } = [];
}

public partial class BranchTreeLeaf : BranchTreeNode
{
    public required GitBranch Branch { get; init; }
}

/// <summary>Fixed top-of-tree container for git stashes, built manually in GitRepoVm.Filter1
/// (not sorted alongside real branch folders, and hidden entirely when there are none) -- a
/// distinct type rather than reusing BranchTreeFolder so it doesn't inherit the branch folder's
/// own "Delete All Branches" context menu, which makes no sense here.</summary>
public partial class StashesRootNode : BranchTreeNode
{
    internal const string PersistenceKey = "Stashes";

    public ObservableCollection<BranchTreeNode> Children { get; } = [];
}

/// <summary>Same reasoning as StashesRootNode, for git tags.</summary>
public partial class TagsRootNode : BranchTreeNode
{
    internal const string PersistenceKey = "Tags";

    public ObservableCollection<BranchTreeNode> Children { get; } = [];
}

public partial class StashTreeLeaf : BranchTreeNode
{
    public required GitStash Stash { get; init; }
}

public partial class TagTreeLeaf : BranchTreeNode
{
    public required GitTag Tag { get; init; }
}

/// <summary>Same reasoning as StashesRootNode/TagsRootNode, for remote-tracking branches that
/// have no local branch of their own yet -- previously invisible and unsearchable entirely, since
/// GetBranches used to only ever ask git for local branches (`git branch -vv`, no `-a`).</summary>
public partial class RemoteBranchesRootNode : BranchTreeNode
{
    internal const string PersistenceKey = "Remote";

    public ObservableCollection<BranchTreeNode> Children { get; } = [];
}

/// <summary>No richer model behind this one, unlike Stash/Tag -- a remote-only branch's name is
/// all that Checkout/Delete/Copy Name need.</summary>
public partial class RemoteBranchTreeLeaf : BranchTreeNode
{
    public required string BranchName { get; init; }
}
