using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Smoke.Hoster.Models;
using Smoke.Hoster.Services;

namespace Smoke.Hoster.Core
{
    /// <summary>A single host port and its current runtime/metadata state.</summary>
    public class PortState
    {
        public int Port { get; set; }
        public bool IsRunning { get; set; }
        public string? ProjectDirectory { get; set; }
        public string? Warning { get; set; }
        public string? GitBranch { get; set; }
        public string? GitCommit { get; set; }
        public string? GitMessage { get; set; }
        public DateTime? PublishedUtc { get; set; }
    }

    /// <summary>Full snapshot of the hoster state, sent to the web UI.</summary>
    public class HosterState
    {
        public string HostRoot { get; set; } = string.Empty;
        public string? HostRootWarning { get; set; }
        public string ProjectDirectory { get; set; } = string.Empty;
        public List<string> RecentProjectDirectories { get; set; } = new();
        public List<PortState> Ports { get; set; } = new();
    }

    /// <summary>
    /// Headless core of the former WPF Hoster tab. Owns settings, the port list,
    /// and the publish/run/stop pipeline. Free of any UI (WPF) dependency so the
    /// embedded web host can drive it.
    /// </summary>
    public class HosterManager
    {
        private const int MaxRecent = 10;
        private const int MaxLogLength = 200_000;
        private const int LogTrimLength = 150_000;

        private readonly object _lock = new object();
        // One gate per port: operations on different ports do not wait for each other.
        private readonly ConcurrentDictionary<int, SemaphoreSlim> _operationGates = new();
        private static readonly string StateMessageJson = JsonSerializer.Serialize(new { type = "state" });

        private readonly ISettingsStore _settingsStore;
        private readonly IHostRegistry _registry;
        private readonly IHostPublisher _publisher;
        private readonly IHostProcessManager _processManager;
        private readonly HostingOptions _options;
        private readonly IPortMetadataStore _portMetadataStore;
        private readonly IGitInfoProvider _gitInfoProvider;
        private readonly IProjectInspector _projectInspector;

        private AppSettings _settings = new();
        private readonly List<PortEntry> _ports = new();
        private string? _hostRootError;

        /// <summary>Raised for every stdout/stderr line of any host process.</summary>
        public event Action<int, string>? OutputReceived;

        /// <summary>Raised whenever the port list or a port's state changes.</summary>
        public event Action? StateChanged;

        /// <summary>Raised with each output or state message already serialized as the SSE JSON payload.</summary>
        public event Action<string>? MessageReceived;

        public HosterManager()
        {
            _options = new HostingOptions();
            _registry = new HostRegistry();
            _settingsStore = new SettingsStore();
            _portMetadataStore = new PortMetadataStore();
            _projectInspector = new ProjectInspector();
            _publisher = new HostPublisher(_options, _projectInspector);
            _processManager = new HostProcessManager(_options, _registry);
            _gitInfoProvider = new GitInfoProvider();

            _processManager.OutputReceived += OnOutputReceived;
            _processManager.HostStopped += OnHostStopped;

            Initialize();
        }

        /// <summary>Called on app exit so hosted apps do not outlive Smoke.</summary>
        public void StopAllHosts() => _processManager.StopAll();

        public HosterState GetState()
        {
            HosterState state;
            lock (_lock)
            {
                state = new HosterState
                {
                    HostRoot = _options.HostRootDirectory,
                    HostRootWarning = _hostRootError,
                    ProjectDirectory = _settings.ProjectDirectory ?? string.Empty,
                    RecentProjectDirectories = _settings.RecentProjectDirectories.ToList(),
                    Ports = _ports
                        .OrderBy(p => p.Port)
                        .Select(p => new PortState
                        {
                            Port = p.Port,
                            IsRunning = p.IsRunning,
                            ProjectDirectory = p.ProjectDirectory,
                            GitBranch = p.GitBranch,
                            GitCommit = p.GitCommit,
                            GitMessage = p.GitMessage,
                            PublishedUtc = p.PublishedUtc
                        })
                        .ToList()
                };
            }

            // Folder probes run outside _lock so a slow share does not stall output handling.
            foreach (PortState port in state.Ports)
                port.Warning = GetPortWarning(port.ProjectDirectory);

            return state;
        }

        public string GetLog(int port)
        {
            lock (_lock)
            {
                return _ports.FirstOrDefault(p => p.Port == port)?.Log.ToString() ?? string.Empty;
            }
        }

        private string? GetPortWarning(string? projectDirectory)
        {
            if (string.IsNullOrWhiteSpace(projectDirectory))
                return null;

            return _projectInspector.ContainsSingleProjectFile(projectDirectory)
                ? null
                : $"'{projectDirectory}' does not contain exactly one .csproj.";
        }

        public void SetHostRoot(string path)
        {
            path = (path ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(path))
                return;

            lock (_lock)
            {
                _options.HostRootDirectory = path;
                PersistSettings();
                ReloadPorts();
            }

            RaiseStateChanged();
        }

        public void SetProjectDirectory(string path)
        {
            path = (path ?? string.Empty).Trim();
            lock (_lock)
            {
                _settings.ProjectDirectory = path;
                EnsureRecent(_settings.RecentProjectDirectories, path);
                _settingsStore.Save(_settings);
            }

            RaiseStateChanged();
        }

        public Task AddPortAsync(int port, string projectDirectory) => RunAsync(port, $"Add port {port}", () =>
        {
            if (port < 1 || port > 65535)
                throw new InvalidOperationException("Invalid port number. Enter a valid port (1\u201365535).");

            lock (_lock)
            {
                if (_ports.Any(p => p.Port == port))
                    throw new InvalidOperationException($"Port {port} already exists.");
            }

            _publisher.PrepareHost(port);

            projectDirectory = (projectDirectory ?? string.Empty).Trim();
            _portMetadataStore.Upsert(new PortMetadata
            {
                Port = port,
                ProjectDirectory = projectDirectory
            });

            lock (_lock)
            {
                PortEntry entry = AddPortEntry(port);
                entry.ProjectDirectory = projectDirectory;
                EnsureRecent(_settings.RecentProjectDirectories, projectDirectory);
                _settingsStore.Save(_settings);
            }

            RaiseStateChanged();
            return Task.CompletedTask;
        });

        /// <summary>Updates the project directory for an existing port.</summary>
        public void SetPortProjectDirectory(int port, string projectDirectory)
        {
            projectDirectory = (projectDirectory ?? string.Empty).Trim();
            lock (_lock)
            {
                PortEntry entry = GetPortOrThrow(port);
                entry.ProjectDirectory = projectDirectory;
                EnsureRecent(_settings.RecentProjectDirectories, projectDirectory);
                _settingsStore.Save(_settings);
            }

            PortMetadata? existing = _portMetadataStore.Get(port);
            _portMetadataStore.Upsert(new PortMetadata
            {
                Port = port,
                ProjectDirectory = projectDirectory,
                GitBranch = existing?.GitBranch,
                GitCommit = existing?.GitCommit,
                GitMessage = existing?.GitMessage,
                PublishedUtc = existing?.PublishedUtc ?? default
            });

            RaiseStateChanged();
        }

        public Task StartAsync(int port, bool publish) => RunAsync(port,
            publish ? $"Publish & Start (port {port})" : $"Start (port {port})",
            async () =>
        {
            PortEntry entry = GetPortOrThrow(port);

            lock (_lock)
            {
                entry.Log.Clear();
            }

            PortMetadata? metadata = null;
            if (publish)
                metadata = await PublishToHostFolderAsync(port, ResolveProjectDirectory(entry));

            string dll = ResolveEntryDll(port);
            _processManager.Start(port, dll);

            lock (_lock)
            {
                entry.IsRunning = true;
                if (metadata != null)
                    ApplyMetadata(entry, metadata);
            }

            RaiseStateChanged();
        });

        /// <summary>Publishes the project into the host folder without starting it. A running host is stopped first, as with Publish and Start.</summary>
        public Task PublishAsync(int port) => RunAsync(port, $"Publish (port {port})", async () =>
        {
            PortEntry entry = GetPortOrThrow(port);
            PortMetadata metadata = await PublishToHostFolderAsync(port, ResolveProjectDirectory(entry));

            lock (_lock)
            {
                entry.IsRunning = false;
                ApplyMetadata(entry, metadata);
            }

            RaiseStateChanged();
        });

        public Task StopAsync(int port) => RunAsync(port, $"Stop (port {port})", async () =>
        {
            PortEntry entry = GetPortOrThrow(port);
            await _processManager.StopAsync(port);

            lock (_lock)
            {
                entry.IsRunning = false;
            }

            RaiseStateChanged();
        });

        public Task DeletePortAsync(int port) => RunAsync(port, $"Delete port {port}", async () =>
        {
            PortEntry entry = GetPortOrThrow(port);
            string hostPath = _options.GetHostPath(port);

            await _processManager.StopAsync(port);
            if (Directory.Exists(hostPath))
                Directory.Delete(hostPath, recursive: true);
            _portMetadataStore.Remove(port);
            _registry.Remove(port);

            lock (_lock)
            {
                _ports.Remove(entry);
            }

            RaiseStateChanged();
        });

        private void Initialize()
        {
            _settings = _settingsStore.Load();

            if (!string.IsNullOrWhiteSpace(_settings.HostRootDirectory))
                _options.HostRootDirectory = _settings.HostRootDirectory!;

            if (string.IsNullOrWhiteSpace(_settings.ProjectDirectory))
                _settings.ProjectDirectory = _options.DefaultProjectDirectory;

            _settingsStore.Save(_settings);
            ReloadPorts();
        }

        private void ReloadPorts()
        {
            _ports.Clear();

            string hostDir = _options.HostRootDirectory;
            _hostRootError = null;

            if (!TryEnsureHostDirectory(hostDir, out string? hostRootError))
            {
                // Hosts folder missing/unwritable (e.g. drive removed). Don't let this
                // take down DI — surface a warning and leave the port list empty.
                _hostRootError = hostRootError;
                return;
            }

            foreach (string? name in Directory.GetDirectories(hostDir).Select(Path.GetFileName))
            {
                if (int.TryParse(name, out int port) && _ports.All(p => p.Port != port))
                    AddPortEntry(port);
            }

            foreach (int port in _processManager.ReconcileRunning())
            {
                PortEntry entry = _ports.FirstOrDefault(p => p.Port == port) ?? AddPortEntry(port);
                entry.IsRunning = true;
                entry.Log.Clear();
                entry.Log.Append(_processManager.ReadLog(port));
                TrimLog(entry.Log);
            }
        }

        private static bool TryEnsureHostDirectory(string hostDir, out string? error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(hostDir);
                return true;
            }
            catch (Exception ex) when (ex is DirectoryNotFoundException
                                 or FileNotFoundException
                                 or IOException
                                 or UnauthorizedAccessException
                                 or PathTooLongException
                                 or ArgumentException)
            {
                error = $"Could not access hosts folder '{hostDir}': {ex.Message}";
                return false;
            }
        }

        private PortEntry AddPortEntry(int port)
        {
            var entry = new PortEntry { Port = port };
            ApplyMetadata(entry, _portMetadataStore.Get(port));
            _ports.Add(entry);
            return entry;
        }

        private static void ApplyMetadata(PortEntry entry, PortMetadata? metadata)
        {
            entry.ProjectDirectory = metadata?.ProjectDirectory;
            entry.GitBranch = metadata?.GitBranch;
            entry.GitCommit = metadata?.GitCommit;
            entry.GitMessage = metadata?.GitMessage;
            entry.PublishedUtc = metadata?.PublishedUtc;
        }

        private string ResolveProjectDirectory(PortEntry entry) =>
            string.IsNullOrWhiteSpace(entry.ProjectDirectory)
                ? (_settings.ProjectDirectory ?? string.Empty)
                : entry.ProjectDirectory!;

        private Task<PortMetadata> PublishToHostFolderAsync(int port, string projectDir) => Task.Run(() =>
        {
            // A running host holds file locks that would make the folder wipe fail.
            _processManager.Stop(port);
            _publisher.PrepareHost(port);
            _publisher.PublishProject(port, projectDir);
            _publisher.ChangeAppId(port);

            (string Branch, string Commit, string Message)? git = _gitInfoProvider.GetInfo(projectDir);
            var meta = new PortMetadata
            {
                Port = port,
                ProjectDirectory = projectDir,
                GitBranch = git?.Branch,
                GitCommit = git?.Commit,
                GitMessage = git?.Message,
                PublishedUtc = DateTime.UtcNow
            };
            _portMetadataStore.Upsert(meta);
            return meta;
        });

        private string ResolveEntryDll(int port)
        {
            PortMetadata? metadata = _portMetadataStore.Get(port);
            if (metadata != null && _projectInspector.ContainsSingleProjectFile(metadata.ProjectDirectory))
            {
                try { return _projectInspector.GetEntryDllName(metadata.ProjectDirectory!); }
                catch { }
            }

            string? detected = _projectInspector.DetectEntryDllFromOutput(_options.GetHostPath(port));
            if (!string.IsNullOrEmpty(detected))
                return detected!;

            throw new InvalidOperationException(
                $"Could not determine the application DLL for port {port}. Publish it first with Publish or Publish & Start.");
        }

        private PortEntry GetPortOrThrow(int port)
        {
            lock (_lock)
            {
                PortEntry? entry = _ports.FirstOrDefault(p => p.Port == port);
                if (entry == null)
                    throw new InvalidOperationException($"Port {port} does not exist.");
                return entry;
            }
        }

        private void PersistSettings()
        {
            _settings.HostRootDirectory = _options.HostRootDirectory;
            _settingsStore.Save(_settings);
        }

        private static void EnsureRecent(List<string> recent, string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            if (recent.Any(d => string.Equals(d, path, StringComparison.OrdinalIgnoreCase)))
                return;

            recent.Insert(0, path);
            while (recent.Count > MaxRecent)
                recent.RemoveAt(recent.Count - 1);
        }

        private async Task RunAsync(int port, string action, Func<Task> work)
        {
            SemaphoreSlim gate = _operationGates.GetOrAdd(port, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                await work();
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>Keeps the log under MaxLogLength by cutting it back to LogTrimLength, so this runs rarely.</summary>
        private static void TrimLog(StringBuilder log)
        {
            if (log.Length > MaxLogLength)
                log.Remove(0, log.Length - LogTrimLength);
        }

        private void OnOutputReceived(int port, string line)
        {
            lock (_lock)
            {
                PortEntry? entry = _ports.FirstOrDefault(p => p.Port == port);
                if (entry == null)
                    return;

                entry.Log.AppendLine(line);
                TrimLog(entry.Log);
            }

            OutputReceived?.Invoke(port, line);
            if (MessageReceived != null)
                MessageReceived.Invoke(JsonSerializer.Serialize(new { type = "output", port, line }));
        }

        private void OnHostStopped(int port)
        {
            lock (_lock)
            {
                PortEntry? entry = _ports.FirstOrDefault(p => p.Port == port);
                if (entry != null)
                    entry.IsRunning = false;
            }

            RaiseStateChanged();
        }

        private void RaiseStateChanged()
        {
            StateChanged?.Invoke();
            MessageReceived?.Invoke(StateMessageJson);
        }

        private sealed class PortEntry
        {
            public int Port;
            public bool IsRunning;
            public string? ProjectDirectory;
            public string? GitBranch;
            public string? GitCommit;
            public string? GitMessage;
            public DateTime? PublishedUtc;
            public readonly StringBuilder Log = new();
        }
    }
}
