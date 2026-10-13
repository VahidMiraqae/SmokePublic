using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using MyHoster.Models;
using MyHoster.Services;

namespace MyHoster.ViewModels
{
    /// <summary>Coordinates settings, publishing, per-port metadata, and the host process lifecycle.</summary>
    public class MainViewModel : ViewModelBase
    {
        private readonly ISettingsStore _settingsStore;
        private readonly IHostRegistry _registry;
        private readonly IHostPublisher _publisher;
        private readonly IHostProcessManager _processManager;
        private readonly IFolderPicker _folderPicker;
        private readonly HostingOptions _options;
        private readonly IPortMetadataStore _portMetadataStore;
        private readonly IGitInfoProvider _gitInfoProvider;
        private readonly IProjectInspector _projectInspector;
        private readonly IDialogService _dialogService;
        private readonly SynchronizationContext _ui;

        private AppSettings _settings = new AppSettings();
        private DirectoryPickerViewModel _projectDir = null!;
        private DirectoryPickerViewModel _uiSourceDir = null!;
        private PortViewModel? _selectedPort;
        private string _hostRoot = string.Empty;
        private string _newPort = "5000";
        private string _statusMessage = string.Empty;
        private bool _isBusy;

        public MainViewModel(ISettingsStore settingsStore, IHostRegistry registry, IHostPublisher publisher,
            IHostProcessManager processManager, IFolderPicker folderPicker, HostingOptions options,
            IPortMetadataStore portMetadataStore, IGitInfoProvider gitInfoProvider, IProjectInspector projectInspector,
            IDialogService dialogService)
        {
            _settingsStore = settingsStore;
            _registry = registry;
            _publisher = publisher;
            _processManager = processManager;
            _folderPicker = folderPicker;
            _options = options;
            _portMetadataStore = portMetadataStore;
            _gitInfoProvider = gitInfoProvider;
            _projectInspector = projectInspector;
            _dialogService = dialogService;
            _ui = SynchronizationContext.Current ?? new SynchronizationContext();

            Ports = new ObservableCollection<PortViewModel>();

            AddPortCommand = new AsyncRelayCommand(AddPortAsync, () => !IsBusy);
            CopyUiPublishStartCommand = new AsyncRelayCommand(() => StartSelectedAsync(publish: true, copyUi: true), () => CanActOnSelectedPort);
            PublishStartCommand = new AsyncRelayCommand(() => StartSelectedAsync(publish: true, copyUi: false), () => CanActOnSelectedPort);
            StartCommand = new AsyncRelayCommand(() => StartSelectedAsync(publish: false, copyUi: false), () => CanActOnSelectedPort);
            StopCommand = new AsyncRelayCommand(StopAsync, () => !IsBusy && SelectedPort is { IsRunning: true });
            DeletePortCommand = new AsyncRelayCommand(DeletePortAsync, () => CanActOnSelectedPort);
            BrowseHostRootCommand = new RelayCommand(BrowseHostRoot, () => !IsBusy);

            _processManager.OutputReceived += OnOutputReceived;
            _processManager.HostStopped += OnHostStopped;

            Initialize();
        }

        public ObservableCollection<PortViewModel> Ports { get; }

        public DirectoryPickerViewModel ProjectDir
        {
            get => _projectDir;
            private set => SetProperty(ref _projectDir, value);
        }

        public DirectoryPickerViewModel UiSourceDir
        {
            get => _uiSourceDir;
            private set => SetProperty(ref _uiSourceDir, value);
        }

        public PortViewModel? SelectedPort
        {
            get => _selectedPort;
            set
            {
                if (SetProperty(ref _selectedPort, value))
                {
                    OnPropertyChanged(nameof(ConsoleHeader));
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public string HostRoot
        {
            get => _hostRoot;
            set
            {
                string trimmed = (value ?? string.Empty).Trim();
                if (!SetProperty(ref _hostRoot, trimmed) || string.IsNullOrWhiteSpace(trimmed))
                    return;

                _options.HostRootDirectory = trimmed;
                PersistSettings();
                ReloadPorts();
                StatusMessage = $"Hosts folder set to {trimmed}.";
            }
        }

        public string ConsoleHeader => SelectedPort == null ? "Console" : $"Console — port {SelectedPort.Port}";

        public string NewPort
        {
            get => _newPort;
            set => SetProperty(ref _newPort, value);
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                    CommandManager.InvalidateRequerySuggested();
            }
        }

        public ICommand AddPortCommand { get; }
        public ICommand CopyUiPublishStartCommand { get; }
        public ICommand PublishStartCommand { get; }
        public ICommand StartCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand DeletePortCommand { get; }
        public ICommand BrowseHostRootCommand { get; }

        private bool CanActOnSelectedPort => !IsBusy && SelectedPort != null;

        private void Initialize()
        {
            _settings = _settingsStore.Load();

            if (!string.IsNullOrWhiteSpace(_settings.HostRootDirectory))
                _options.HostRootDirectory = _settings.HostRootDirectory!;
            _hostRoot = _options.HostRootDirectory;

            ProjectDir = new DirectoryPickerViewModel(_folderPicker, "Select the project directory",
                string.IsNullOrWhiteSpace(_settings.ProjectDirectory) ? _options.DefaultProjectDirectory : _settings.ProjectDirectory,
                _settings.RecentProjectDirectories, OnProjectDirChanged);

            UiSourceDir = new DirectoryPickerViewModel(_folderPicker, "Select the UI source directory",
                string.IsNullOrWhiteSpace(_settings.UiSourceDirectory) ? _options.DefaultUiSourceDirectory : _settings.UiSourceDirectory,
                _settings.RecentUiSourceDirectories, PersistSettings);

            PersistSettings();
            ReloadPorts();
            ValidateProjectDir();
        }

        /// <summary>Rebuilds the port list from the current hosts folder, re-attaches metadata, and reconciles PIDs.</summary>
        private void ReloadPorts()
        {
            Ports.Clear();

            string hostDir = _options.HostRootDirectory;
            if (!Directory.Exists(hostDir))
                Directory.CreateDirectory(hostDir);

            foreach (string? name in Directory.GetDirectories(hostDir).Select(Path.GetFileName))
            {
                if (int.TryParse(name, out int port) && Ports.All(p => p.Port != port))
                    AddPortVm(port);
            }

            foreach (int port in _processManager.ReconcileRunning())
            {
                PortViewModel vm = Ports.FirstOrDefault(p => p.Port == port) ?? AddPortVm(port);
                vm.State = HostState.Running;
                vm.SetLog(_processManager.ReadLog(port));
            }

            SortPorts();
            SelectedPort = Ports.FirstOrDefault();
        }

        private PortViewModel AddPortVm(int port)
        {
            var vm = new PortViewModel(port);
            vm.ApplyMetadata(_portMetadataStore.Get(port));
            Ports.Add(vm);
            return vm;
        }

        private void SortPorts()
        {
            var ordered = Ports.OrderBy(p => p.Port).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                int currentIndex = Ports.IndexOf(ordered[i]);
                if (currentIndex != i)
                    Ports.Move(currentIndex, i);
            }
        }

        private void OnProjectDirChanged()
        {
            PersistSettings();
            ValidateProjectDir();
        }

        private void ValidateProjectDir()
        {
            string dir = ProjectDir?.Current ?? string.Empty;
            if (string.IsNullOrWhiteSpace(dir))
                return;

            if (!_projectInspector.ContainsSingleProjectFile(dir))
                StatusMessage = $"Warning: '{dir}' does not contain exactly one .csproj — a project folder must contain a single project file.";
        }

        private void PersistSettings()
        {
            _settings.HostRootDirectory = _options.HostRootDirectory;
            _settings.ProjectDirectory = _projectDir?.Current;
            _settings.RecentProjectDirectories = _projectDir?.Recent.ToList() ?? new List<string>();
            _settings.UiSourceDirectory = _uiSourceDir?.Current;
            _settings.RecentUiSourceDirectories = _uiSourceDir?.Recent.ToList() ?? new List<string>();
            _settingsStore.Save(_settings);
        }

        private void BrowseHostRoot()
        {
            string? picked = _folderPicker.PickFolder("Select the hosts folder", HostRoot);
            if (!string.IsNullOrWhiteSpace(picked))
                HostRoot = picked!;
        }

        private async Task AddPortAsync()
        {
            if (!int.TryParse(NewPort, out int port) || port < 1 || port > 65535)
            {
                StatusMessage = "Invalid port number. Enter a valid port (1–65535).";
                return;
            }

            if (Ports.Any(p => p.Port == port))
            {
                StatusMessage = $"Port {port} already exists.";
                return;
            }

            await RunBusyAsync($"Add port {port}", async () =>
            {
                await Task.Run(() => _publisher.PrepareHost(port));
                PortViewModel vm = AddPortVm(port);
                SortPorts();
                SelectedPort = vm;
            });
        }

        private async Task StartSelectedAsync(bool publish, bool copyUi)
        {
            PortViewModel? portVm = SelectedPort;
            if (portVm == null) return;

            int port = portVm.Port;
            string projectDir = ProjectDir.Current;
            string uiSourceDir = UiSourceDir.Current;
            string action = copyUi ? "Copy UI, Publish & Start" : publish ? "Publish & Start" : "Start";

            await RunBusyAsync($"{action} (port {port})", async () =>
            {
                portVm.ClearLog();

                PortMetadata? metadata = null;
                if (publish)
                {
                    metadata = await Task.Run(() =>
                    {
                        _publisher.PrepareHost(port);
                        if (copyUi)
                            _publisher.CopyUi(port, uiSourceDir, projectDir);
                        _publisher.PublishProject(port, projectDir);
                        _publisher.ChangeAppId(port);

                        (string Branch, string Commit, string Message)? git = _gitInfoProvider.GetInfo(projectDir);
                        PortMetadata? existing = _portMetadataStore.Get(port);
                        var meta = new PortMetadata
                        {
                            Port = port,
                            ProjectDirectory = projectDir,
                            UiSourceDirectory = copyUi ? uiSourceDir : existing?.UiSourceDirectory,
                            GitBranch = git?.Branch,
                            GitCommit = git?.Commit,
                            GitMessage = git?.Message,
                            PublishedUtc = DateTime.UtcNow
                        };
                        _portMetadataStore.Upsert(meta);
                        return meta;
                    });
                }

                string dll = ResolveEntryDll(port);
                _processManager.Start(port, dll);
                portVm.State = HostState.Running;

                if (metadata != null)
                    portVm.ApplyMetadata(metadata);
            });
        }

        /// <summary>Derives the DLL to run: from the port's project csproj when known, else from the published output.</summary>
        private string ResolveEntryDll(int port)
        {
            PortMetadata? metadata = _portMetadataStore.Get(port);
            if (metadata != null && _projectInspector.ContainsSingleProjectFile(metadata.ProjectDirectory))
            {
                try { return _projectInspector.GetEntryDllName(metadata.ProjectDirectory!); }
                catch { /* fall through to output detection */ }
            }

            string? detected = _projectInspector.DetectEntryDllFromOutput(_options.GetHostPath(port));
            if (!string.IsNullOrEmpty(detected))
                return detected!;

            throw new InvalidOperationException(
                $"Could not determine the application DLL for port {port}. Publish it first (Copy UI / Publish & Start).");
        }

        private async Task StopAsync()
        {
            PortViewModel? portVm = SelectedPort;
            if (portVm == null) return;

            int port = portVm.Port;
            await RunBusyAsync($"Stop (port {port})", async () =>
            {
                await Task.Run(() => _processManager.Stop(port));
                portVm.State = HostState.Stopped;
            });
        }

        private async Task DeletePortAsync()
        {
            PortViewModel? portVm = SelectedPort;
            if (portVm == null) return;

            int port = portVm.Port;
            string hostPath = _options.GetHostPath(port);

            if (!_dialogService.Confirm(
                $"Delete port {port}?\n\nThis stops the host if it is running and permanently deletes its folder:\n{hostPath}",
                "Delete Port"))
                return;

            await RunBusyAsync($"Delete port {port}", async () =>
            {
                await Task.Run(() =>
                {
                    _processManager.Stop(port);
                    if (Directory.Exists(hostPath))
                        Directory.Delete(hostPath, recursive: true);
                    _portMetadataStore.Remove(port);
                    _registry.Remove(port);
                });

                Ports.Remove(portVm);
                SelectedPort = Ports.FirstOrDefault();
            });
        }

        private async Task RunBusyAsync(string action, Func<Task> work)
        {
            if (IsBusy) return;
            try
            {
                IsBusy = true;
                StatusMessage = $"{action} started…";
                await work();
                StatusMessage = $"{action} completed.";
            }
            catch (Exception ex)
            {
                StatusMessage = $"{action} error: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void OnOutputReceived(int port, string line)
            => _ui.Post(_ => Ports.FirstOrDefault(p => p.Port == port)?.AppendLine(line), null);

        private void OnHostStopped(int port)
            => _ui.Post(_ =>
            {
                PortViewModel? vm = Ports.FirstOrDefault(p => p.Port == port);
                if (vm != null)
                    vm.State = HostState.Stopped;
                CommandManager.InvalidateRequerySuggested();
            }, null);
    }
}
