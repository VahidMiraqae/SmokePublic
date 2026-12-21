using System;

namespace Smoke.Handover.Models
{
    /// <summary>One ticket host: the backend/frontend trees, ports and run state, persisted in hosts.json.</summary>
    public class HandoverHost
    {
        public string Ticket { get; set; } = string.Empty;

        // Resolved trees (per-ticket worktrees; a layer the ticket does not touch gets a dev worktree).
        public string? BackendDirectory { get; set; }
        public string? FrontendDirectory { get; set; }
        public string? BackendBranch { get; set; }
        public string? BackendCommit { get; set; }
        public string? FrontendBranch { get; set; }
        public string? FrontendCommit { get; set; }

        // Assigned local ports; the backend listens on BackendPort and the frontend dev server on FrontendPort.
        public int BackendPort { get; set; }
        public int FrontendPort { get; set; }

        /// <summary>False when the handover branch has no folder for the ticket (its layers run on dev worktrees).</summary>
        public bool HandoverFound { get; set; }

        /// <summary>Set when apply.sql was run against the ticket's database.</summary>
        public DateTime? SqlAppliedUtc { get; set; }

        /// <summary>The manifest sqlRevision of the apply.sql last applied (null when unknown).</summary>
        public int? SqlAppliedRevision { get; set; }

        /// <summary>The manifest sqlRevision of the latest resolve (null when the manifest omits it).</summary>
        public int? SqlManifestRevision { get; set; }

        /// <summary>SHA-256 of the apply.sql last applied; the fallback comparison when the manifest has no revision.</summary>
        public string? SqlAppliedHash { get; set; }

        /// <summary>SHA-256 of the apply.sql extracted by the latest resolve (null when the ticket has none).</summary>
        public string? PendingSqlHash { get; set; }

        /// <summary>Hash of the package.json that node_modules was last installed from; npm install re-runs when it changes.</summary>
        public string? FrontendDepsHash { get; set; }

        /// <summary>The manifest commits of the latest resolve/refresh; a change between them means a new handover.</summary>
        public string? ManifestBackendCommit { get; set; }

        /// <summary>The manifest commits of the latest resolve/refresh; a change between them means a new handover.</summary>
        public string? ManifestFrontendCommit { get; set; }

        /// <summary>When Receive-Handover.ps1 last finished successfully for this ticket.</summary>
        public DateTime? LastReceiveUtc { get; set; }

        /// <summary>The handover branch commit the last successful receive ran against.</summary>
        public string? LastReceiveCommit { get; set; }

        /// <summary>The script's "copied N file(s) into ..., deleted M" line from the last successful receive.</summary>
        public string? LastReceiveSummary { get; set; }

        /// <summary>Last non-fatal problem of the latest resolve (dirty worktree, missing handover entry, ...).</summary>
        public string? Warning { get; set; }

        public DateTime CreatedUtc { get; set; }

        // Process identity, used to adopt processes that outlive Smoke and to stop them.
        public int BackendPid { get; set; }
        public DateTime BackendStartedUtc { get; set; }
        public int FrontendPid { get; set; }
        public DateTime FrontendStartedUtc { get; set; }
    }
}