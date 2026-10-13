using System.Windows;

namespace MyHoster.Services
{
    /// <summary>WPF implementation of <see cref="IDialogService"/> using <see cref="MessageBox"/>.</summary>
    public class DialogService : IDialogService
    {
        public bool Confirm(string message, string title)
            => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }
}
