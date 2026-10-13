using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AShort.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    [ObservableProperty]
    private string? _startupError;

    public bool HasStartupError => !string.IsNullOrWhiteSpace(StartupError);

    partial void OnStartupErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasStartupError));
    }

    [RelayCommand]
    private void OpenUi()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "http://localhost:5253",
                UseShellExecute = true
            });
        }
        catch
        {
            // Best effort; ignore if no default browser is available.
        }
    }

    [RelayCommand]
    private void Exit()
    {
        System.Windows.Application.Current.Shutdown();
    }
}
