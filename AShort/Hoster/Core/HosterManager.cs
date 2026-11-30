using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AShort.Hoster.Models;
using AShort.Hoster.Services;

namespace AShort.Hoster.Core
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

        private readonly object _lock = new object();
        private readonly SemaphoreSlim _operationGate = new(1, 1);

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

        /// <summary>Called on app exit so hosted apps do not outlive AShort.</summary>
        public void StopAllHosts() => _processManager.StopAll();

        public HosterState GetState()
        {
            lock (_lock)
            {
                return new HosterState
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
                            Warning = GetPortWarning(p.ProjectDirectory),
                            GitBranch = p.GitBranch,
                            GitCommit = p.GitCommit,
                            GitMessage = p.GitMessage,
                            PublishedUtc = p.PublishedUtc
                        })
                        .ToList()
                };
            }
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

        public Task AddPortAsync(int port, string projectDirectory) => RunAsync($"Add port {port}", () =>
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

        public Task StartAsync(int port, bool publish) => RunAsync(
            publish ? $"Publish & Start (port {port})" : $"Start (port {port})",
            async () =>
        {
            PortEntry entry = GetPortOrThrow(port);

            lock (_lock)
            {
                entry.Log.Clear();
            }

            string projectDir = string.IsNullOrWhiteSpace(entry.ProjectDirectory)
                ? (_settings.ProjectDirectory ?? string.Empty)
                : entry.ProjectDirectory!;

            PortMetadata? metadata = null;
            if (publish)
            {
                await Task.Run(() =>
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
                    metadata = meta;
                });
            }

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

        public Task StopAsync(int port) => RunAsync($"Stop (port {port})", () =>
        {
            PortEntry entry = GetPortOrThrow(port);
            _processManager.Stop(port);

            lock (_lock)
            {
                entry.IsRunning = false;
            }

            RaiseStateChanged();
            return Task.CompletedTask;
        });

        public Task DeletePortAsync(int port) => RunAsync($"Delete port {port}", () =>
        {
            PortEntry entry = GetPortOrThrow(port);
            string hostPath = _options.GetHostPath(port);

            _processManager.Stop(port);
            if (Directory.Exists(hostPath))
                Directory.Delete(hostPath, recursive: true);
            _portMetadataStore.Remove(port);
            _registry.Remove(port);

            lock (_lock)
            {
                _ports.Remove(entry);
            }

            RaiseStateChanged();
            return Task.CompletedTask;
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
                $"Could not determine the application DLL for port {port}. Publish it first (Publish & Start).");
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

        private async Task RunAsync(string action, Func<Task> work)
        {
            await _operationGate.WaitAsync();
            try
            {
                await work();
            }
            finally
            {
                _operationGate.Release();
            }
        }

        private void OnOutputReceived(int port, string line)
        {
            lock (_lock)
            {
                PortEntry? entry = _ports.FirstOrDefault(p => p.Port == port);
                if (entry == null)
                    return;

                entry.Log.AppendLine(line);
                if (entry.Log.Length > MaxLogLength)
                    entry.Log.Remove(0, entry.Log.Length - MaxLogLength);
            }

            OutputReceived?.Invoke(port, line);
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

        private void RaiseStateChanged() => StateChanged?.Invoke();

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
