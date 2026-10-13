using System;
using System.Collections.Generic;

namespace MyHoster.Services
{
    /// <summary>Starts/stops host processes, streams their output, and tracks PIDs across restarts.</summary>
    public interface IHostProcessManager
    {
        /// <summary>Raised for every captured output line of a host started in this session. (port, line)</summary>
        event Action<int, string>? OutputReceived;

        /// <summary>Raised when a host stops (exited on its own or via <see cref="Stop"/>). (port)</summary>
        event Action<int>? HostStopped;

        /// <summary>Starts the given DLL (resolved by the caller) as a windowless host process for the port.</summary>
        void Start(int port, string dllName);

        void Stop(int port);
        bool IsRunning(int port);

        /// <summary>Reconciles the persisted registry with live processes; returns the still-running ports.</summary>
        IReadOnlyList<int> ReconcileRunning();

        /// <summary>Returns a host's captured log (from its log file), or an empty string.</summary>
        string ReadLog(int port);
    }
}
