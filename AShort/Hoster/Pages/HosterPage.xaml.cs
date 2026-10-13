using System.Windows;
using System.Windows.Controls;
using AShort.Hoster.Services;
using AShort.Hoster.ViewModels;

namespace AShort.Hoster.Pages
{
    public partial class HosterPage : System.Windows.Controls.UserControl
    {
        public HosterPage()
        {
            InitializeComponent();

            var options = new HostingOptions();
            var registry = new HostRegistry();
            var settingsStore = new SettingsStore();
            var portMetadataStore = new PortMetadataStore();
            var projectInspector = new ProjectInspector();
            var publisher = new HostPublisher(options, projectInspector);
            var processManager = new HostProcessManager(options, registry);
            var folderPicker = new FolderPicker();
            var gitInfoProvider = new GitInfoProvider();
            var dialogService = new DialogService();

            DataContext = new MainViewModel(settingsStore, registry, publisher, processManager, folderPicker,
                options, portMetadataStore, gitInfoProvider, projectInspector, dialogService);
        }

        private void ConsoleTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is System.Windows.Controls.TextBox textBox)
                textBox.ScrollToEnd();
        }

        /// <summary>Opens the selected port's host in the default browser when it is running.</summary>
        private void PortList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (DataContext is not MainViewModel vm || vm.SelectedPort is not { IsRunning: true } port)
                return;

            // Ignore double-clicks that did not land on a port row (e.g. empty list space).
            if (FindAncestor<System.Windows.Controls.ListBoxItem>(e.OriginalSource as System.Windows.DependencyObject) is null)
                return;

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = $"http://localhost:{port.Port}",
                    UseShellExecute = true
                });
            }
            catch
            {
                // Best effort; ignore if no default browser is available.
            }
        }

        /// <summary>Walks up the visual tree to the nearest ancestor of the given type.</summary>
        private static T? FindAncestor<T>(System.Windows.DependencyObject? node) where T : System.Windows.DependencyObject
        {
            while (node is not null)
            {
                if (node is T match)
                    return match;
                node = System.Windows.Media.VisualTreeHelper.GetParent(node);
            }

            return null;
        }
    }
}
