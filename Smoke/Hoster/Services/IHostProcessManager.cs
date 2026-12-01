using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Smoke.Hoster.Services
{
    public interface IHostProcessManager
    {
        event Action<int, string>? OutputReceived;
        event Action<int>? HostStopped;

        void Start(int port, string dllName);
        void Stop(int port);
        /// <summary>Stops the app without blocking the caller while the process exits.</summary>
        Task StopAsync(int port);
        /// <summary>Stops every hosted app this process owns or adopted from an earlier run.</summary>
        void StopAll();
        bool IsRunning(int port);
        IReadOnlyList<int> ReconcileRunning();
        string ReadLog(int port);
    }
}
