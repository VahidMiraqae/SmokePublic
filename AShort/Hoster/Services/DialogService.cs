using System.Windows;

namespace AShort.Hoster.Services
{
    public class DialogService : IDialogService
    {
        public bool Confirm(string message, string title)
            => System.Windows.MessageBox.Show(message, title, System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) == System.Windows.MessageBoxResult.Yes;
    }
}
