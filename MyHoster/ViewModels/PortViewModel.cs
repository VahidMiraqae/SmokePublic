using System.Text;
using MyHoster.Models;

namespace MyHoster.ViewModels
{
    public enum HostState { Stopped, Running }

    /// <summary>One row in the port list; owns that port's console buffer and its published metadata.</summary>
    public class PortViewModel : ViewModelBase
    {
        private const int MaxLogLength = 200_000;

        private readonly StringBuilder _log = new StringBuilder();
        private HostState _state;
        private string _logText = string.Empty;
        private string? _projectDirectory;
        private string? _uiSourceDirectory;
        private string? _gitBranch;
        private string? _gitCommit;
        private string? _gitMessage;

        public PortViewModel(int port) => Port = port;

        public int Port { get; }

        public string? ProjectDirectory
        {
            get => _projectDirectory;
            set => SetProperty(ref _projectDirectory, value);
        }

        public string? UiSourceDirectory
        {
            get => _uiSourceDirectory;
            set => SetProperty(ref _uiSourceDirectory, value);
        }

        public string? GitBranch
        {
            get => _gitBranch;
            set { if (SetProperty(ref _gitBranch, value)) OnPropertyChanged(nameof(GitText)); }
        }

        public string? GitCommit
        {
            get => _gitCommit;
            set { if (SetProperty(ref _gitCommit, value)) OnPropertyChanged(nameof(GitText)); }
        }

        /// <summary>First non-empty line of the published commit's message.</summary>
        public string? GitMessage
        {
            get => _gitMessage;
            set => SetProperty(ref _gitMessage, value);
        }

        /// <summary>"branch @ commit" (or just whichever is present); empty when no git info was captured.</summary>
        public string GitText
        {
            get
            {
                bool hasBranch = !string.IsNullOrWhiteSpace(GitBranch);
                bool hasCommit = !string.IsNullOrWhiteSpace(GitCommit);
                if (hasBranch && hasCommit) return $"{GitBranch} @ {GitCommit}";
                if (hasBranch) return GitBranch!;
                if (hasCommit) return GitCommit!;
                return string.Empty;
            }
        }

        public void ApplyMetadata(PortMetadata? metadata)
        {
            ProjectDirectory = metadata?.ProjectDirectory;
            UiSourceDirectory = metadata?.UiSourceDirectory;
            GitBranch = metadata?.GitBranch;
            GitCommit = metadata?.GitCommit;
            GitMessage = metadata?.GitMessage;
        }

        public HostState State
        {
            get => _state;
            set
            {
                if (SetProperty(ref _state, value))
                {
                    OnPropertyChanged(nameof(IsRunning));
                    OnPropertyChanged(nameof(StatusText));
                }
            }
        }

        public bool IsRunning => _state == HostState.Running;

        public string StatusText => IsRunning ? "Running" : "Stopped";

        public string LogText
        {
            get => _logText;
            private set => SetProperty(ref _logText, value);
        }

        public void AppendLine(string line)
        {
            _log.AppendLine(line);
            if (_log.Length > MaxLogLength)
                _log.Remove(0, _log.Length - MaxLogLength);
            LogText = _log.ToString();
        }

        public void SetLog(string text)
        {
            _log.Clear();
            _log.Append(text);
            LogText = _log.ToString();
        }

        public void ClearLog()
        {
            _log.Clear();
            LogText = string.Empty;
        }
    }
}
