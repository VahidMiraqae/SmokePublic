namespace Smoke.Handover.Models
{
    /// <summary>Repository and worktree locations, editable in the UI. Defaults match the developer's Receive-Handover.ps1.</summary>
    public class HandoverSettings
    {
        public string MainBackendRepo { get; set; } = "MAIN_BACKEND_REPO";
        public string BackendWorktrees { get; set; } = "BACKEND_WORKTREES";
        public string MainFrontendRepo { get; set; } = "MAIN_FRONTEND_REPO";
        public string FrontendWorktrees { get; set; } = "FRONTEND_WORKTREES";

        /// <summary>The orphan branch in the backend repo that carries handover.json, apply.sql and the SVN files.</summary>
        public string HandoverBranch { get; set; } = "handover/SQL-Handover-VahidMir";

        /// <summary>
        /// Path to the developer's own configured copy of Receive-Handover.ps1 (the five variables filled in).
        /// While empty, "Receive files" is disabled; Smoke runs this copy, never the one on the branch.
        /// </summary>
        public string ReceiveScriptPath { get; set; } = string.Empty;

        /// <summary>Run Receive-Handover.ps1 automatically after a resolve lands a new handover commit (off by default).</summary>
        public bool AutoReceiveAfterResolve { get; set; }
    }

    /// <summary>One layer of &lt;TICKET&gt;/handover.json. A layer the ticket does not touch is absent.</summary>
    public class HandoverLayer
    {
        public string? Branch { get; set; }
        public string? Commit { get; set; }
    }

    /// <summary>The parsed handover.json manifest. Unknown fields are ignored.</summary>
    public class HandoverManifest
    {
        public string? Ticket { get; set; }
        public HandoverLayer? Backend { get; set; }
        public HandoverLayer? Frontend { get; set; }

        /// <summary>Goes up by one whenever the ticket's apply.sql changes; absent on older handovers.</summary>
        public int? SqlRevision { get; set; }

        /// <summary>Trunk-relative paths an earlier handover delivered as new and the ticket no longer has.</summary>
        public List<string>? Removed { get; set; }
    }
}