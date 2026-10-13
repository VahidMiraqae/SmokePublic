using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using MyHoster.Services;

namespace MyHoster.ViewModels
{
    /// <summary>
    /// Reusable directory picker with a last-N recent list (editable combo + Browse + Remove). Used for
    /// both the project and UI-source directories. Raises <c>onChanged</c> whenever the selection or the
    /// recent list changes so the owner can persist.
    /// </summary>
    public class DirectoryPickerViewModel : ViewModelBase
    {
        private const int MaxRecent = 10;

        private readonly IFolderPicker _picker;
        private readonly string _dialogTitle;
        private readonly Action _onChanged;
        private string _current = string.Empty;

        public DirectoryPickerViewModel(IFolderPicker picker, string dialogTitle, string? current,
            IEnumerable<string>? recent, Action onChanged)
        {
            _picker = picker;
            _dialogTitle = dialogTitle;
            _onChanged = onChanged;

            Recent = new ObservableCollection<string>(recent ?? Enumerable.Empty<string>());

            // Seed initial state directly (no change notification/persistence during construction).
            _current = current?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(_current))
                EnsureRecent(_current);

            BrowseCommand = new RelayCommand(Browse);
            RemoveCommand = new RelayCommand(RemoveCurrent, () => !string.IsNullOrWhiteSpace(Current));
        }

        public ObservableCollection<string> Recent { get; }

        public ICommand BrowseCommand { get; }
        public ICommand RemoveCommand { get; }

        public string Current
        {
            get => _current;
            set
            {
                string trimmed = (value ?? string.Empty).Trim();
                if (!SetProperty(ref _current, trimmed)) return;

                EnsureRecent(trimmed);
                _onChanged();
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void Browse()
        {
            string? picked = _picker.PickFolder(_dialogTitle, Current);
            if (!string.IsNullOrWhiteSpace(picked))
                Current = picked!;
        }

        private void RemoveCurrent()
        {
            string current = _current;
            if (string.IsNullOrWhiteSpace(current)) return;

            for (int i = Recent.Count - 1; i >= 0; i--)
                if (string.Equals(Recent[i], current, StringComparison.OrdinalIgnoreCase))
                    Recent.RemoveAt(i);

            // Switch to the next remaining entry (or empty) without re-adding the removed one.
            SetProperty(ref _current, Recent.FirstOrDefault() ?? string.Empty, nameof(Current));
            _onChanged();
            CommandManager.InvalidateRequerySuggested();
        }

        private void EnsureRecent(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (Recent.Any(d => string.Equals(d, path, StringComparison.OrdinalIgnoreCase))) return;

            Recent.Insert(0, path);
            while (Recent.Count > MaxRecent)
                Recent.RemoveAt(Recent.Count - 1);
        }
    }
}
