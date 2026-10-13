using System;
using System.Collections.Generic;

namespace AShort.Hoster.Services
{
    public interface IHostProcessManager
    {
        event Action<int, string>? OutputReceived;
        event Action<int>? HostStopped;

        void Start(int port, string dllName);
        void Stop(int port);
        bool IsRunning(int port);
        IReadOnlyList<int> ReconcileRunning();
        string ReadLog(int port);
    }
}
