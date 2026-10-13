namespace JsonTreeViewer.Models;

/// <summary>Which kinds of nodes the tree view shows.</summary>
public enum TreeShape
{
    /// <summary>Objects, arrays and value leaves.</summary>
    All,

    /// <summary>Only value leaves (containers kept solely as ancestors).</summary>
    LeavesOnly,

    /// <summary>Only objects and arrays.</summary>
    ContainersOnly
}
