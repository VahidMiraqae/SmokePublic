using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Smoke.Hoster.Models;

namespace Smoke.Hoster.Services
{
    public class HostProcessManager : IHostProcessManager
    {
        private readonly HostingOptions _options;
        private readonly IHostRegistry _registry;
        private readonly ConcurrentDictionary<int, OwnedHost> _owned = new();

        public HostProcessManager(HostingOptions options, IHostRegistry registry)
        {
            _options = options;
            _registry = registry;
        }

        public event Action<int, string>? OutputReceived;
        public event Action<int>? HostStopped;

        public bool IsRunning(int port)
        {
            if (_owned.TryGetValue(port, out var owned))
                return !owned.Process.HasExited;

            if (TryGetAdoptedProcess(port, out var adopted))
            {
                adopted?.Dispose();
                return true;
            }

            return false;
        }

        public void Start(int port, string dllName)
        {
            string hostPath = _options.GetHostPath(port);
            string dllPath = Path.Combine(hostPath, dllName);
            if (!File.Exists(dllPath))
                throw new FileNotFoundException($"Published DLL not found: {dllPath}");

            StopInternal(port, raiseEvent: false);

            string logPath = Path.Combine(hostPath, _options.HostLogFileName);
            var logWriter = new StreamWriter(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                AutoFlush = true
            };

            var psi = new ProcessStartInfo("dotnet", $"\"{dllPath}\" --urls http://0.0.0.0:{port}")
            {
                WorkingDirectory = hostPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.EnvironmentVariables["ASPNETCORE_ENVIRONMENT"] = "development";

            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var owned = new OwnedHost { Process = process, LogWriter = logWriter };

            void Handle(string? line)
            {
                if (line == null) return;
                bool write;
                lock (owned.LogLock)
                {
                    write = !owned.Closed;
                    if (write) owned.LogWriter.WriteLine(line);
                }
                if (write) OutputReceived?.Invoke(port, line);
            }

            process.OutputDataReceived += (_, e) => Handle(e.Data);
            process.ErrorDataReceived += (_, e) => Handle(e.Data);

            EventHandler exitedHandler = (_, _) => OnOwnedExited(port);
            owned.ExitedHandler = exitedHandler;
            process.Exited += exitedHandler;

            try
            {
                if (!process.Start())
                    throw new InvalidOperationException("Failed to start the host process.");

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch
            {
                // Don't leak the log file or the Exited handler when `dotnet` can't be started.
                process.Exited -= exitedHandler;
                lock (owned.LogLock) { owned.Closed = true; owned.LogWriter.Dispose(); }
                process.Dispose();
                throw;
            }

            _owned[port] = owned;
            _registry.Upsert(new HostRecord
            {
                Port = port,
                Pid = process.Id,
                StartTimeUtc = process.StartTime.ToUniversalTime()
            });
        }

        public void Stop(int port) => StopInternal(port, raiseEvent: true);

        public void StopAll()
        {
            var ports = _owned.Keys.Concat(_registry.GetAll().Select(r => r.Port)).Distinct().ToList();
            foreach (int port in ports)
                StopInternal(port, raiseEvent: false);
        }

        public IReadOnlyList<int> ReconcileRunning()
        {
            var running = new List<int>();
            foreach (var record in _registry.GetAll())
            {
                if (TryGetAdoptedProcess(record.Port, out var process))
                {
                    process?.Dispose();
                    running.Add(record.Port);
                }
                else
                {
                    _registry.Remove(record.Port);
                }
            }

            return running;
        }

        public string ReadLog(int port)
        {
            string logPath = Path.Combine(_options.GetHostPath(port), _options.HostLogFileName);
            try
            {
                if (File.Exists(logPath))
                {
                    using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(fs);
                    return reader.ReadToEnd();
                }
            }
            catch
            {
            }

            return string.Empty;
        }

        private void OnOwnedExited(int port)
        {
            if (_owned.TryRemove(port, out var owned))
            {
                // Let the redirected output/error events drain (the process has exited) so the
                // last lines, e.g. a crash trace, reach the log before the writer is closed.
                owned.Process.WaitForExit();
                lock (owned.LogLock)
                {
                    owned.Closed = true;
                    owned.LogWriter.Dispose();
                }
                owned.Process.Dispose();
            }

            _registry.Remove(port);
            HostStopped?.Invoke(port);
        }

        private void StopInternal(int port, bool raiseEvent)
        {
            bool stoppedSomething = false;

            if (_owned.TryRemove(port, out var owned))
            {
                if (owned.ExitedHandler != null)
                    owned.Process.Exited -= owned.ExitedHandler;

                TryKill(owned.Process);
                lock (owned.LogLock)
                {
                    owned.Closed = true;
                    owned.LogWriter.Dispose();
                }
                owned.Process.Dispose();
                stoppedSomething = true;
            }
            else if (TryGetAdoptedProcess(port, out var adopted) && adopted != null)
            {
                TryKill(adopted);
                adopted.Dispose();
                stoppedSomething = true;
            }

            _registry.Remove(port);
            if (raiseEvent && stoppedSomething)
                HostStopped?.Invoke(port);
        }

        private bool TryGetAdoptedProcess(int port, out Process? process)
        {
            process = null;
            var record = _registry.GetAll().FirstOrDefault(r => r.Port == port);
            if (record == null) return false;

            try
            {
                var candidate = Process.GetProcessById(record.Pid);
                if (candidate.HasExited || !IsHostProcess(candidate, record))
                {
                    candidate.Dispose();
                    return false;
                }

                process = candidate;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsHostProcess(Process process, HostRecord record)
        {
            try
            {
                if (!string.Equals(process.ProcessName, "dotnet", StringComparison.OrdinalIgnoreCase))
                    return false;

                var delta = (process.StartTime.ToUniversalTime() - record.StartTimeUtc).Duration();
                return delta < TimeSpan.FromSeconds(5);
            }
            catch
            {
                return false;
            }
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
            }

            try { process.WaitForExit(3000); } catch { }
        }

        private sealed class OwnedHost
        {
            public Process Process = null!;
            public StreamWriter LogWriter = null!;
            public readonly object LogLock = new object();
            public bool Closed;
            public EventHandler? ExitedHandler;
        }
    }
}
