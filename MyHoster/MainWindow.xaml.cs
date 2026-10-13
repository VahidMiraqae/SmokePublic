using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using MyHoster.Models;
using MyHoster.Services;
using MyHoster.ViewModels;

namespace MyHoster
{
    /// <summary>
    /// Composition root: builds the service graph and the view model, then wires the view. View-only
    /// concerns handled here are console auto-scroll and remembering the window's size/position.
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly IWindowPlacementStore _placementStore = new WindowPlacementStore();

        public MainWindow()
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

            RestorePlacement();
        }

        private void RestorePlacement()
        {
            WindowPlacement? placement = _placementStore.Load();
            if (placement == null || placement.Width <= 0 || placement.Height <= 0)
                return;

            // Size is always safe to restore (WPF clamps to MinWidth/MinHeight).
            Width = placement.Width;
            Height = placement.Height;

            // Only restore the position if it still lands on a connected screen.
            if (IsOnScreen(placement.Left, placement.Top, placement.Width, placement.Height))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = placement.Left;
                Top = placement.Top;
            }

            if (placement.Maximized)
                WindowState = WindowState.Maximized;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            SavePlacement();
            base.OnClosing(e);
        }

        private void SavePlacement()
        {
            // When maximized/minimized, RestoreBounds holds the normal size/position to persist.
            Rect bounds = WindowState == WindowState.Normal
                ? new Rect(Left, Top, Width, Height)
                : RestoreBounds;

            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
                return;

            _placementStore.Save(new WindowPlacement
            {
                Left = bounds.Left,
                Top = bounds.Top,
                Width = bounds.Width,
                Height = bounds.Height,
                Maximized = WindowState == WindowState.Maximized
            });
        }

        /// <summary>True when the saved rectangle overlaps the virtual screen enough to grab the title bar.</summary>
        private static bool IsOnScreen(double left, double top, double width, double height)
        {
            double vsLeft = SystemParameters.VirtualScreenLeft;
            double vsTop = SystemParameters.VirtualScreenTop;
            double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            double vsBottom = vsTop + SystemParameters.VirtualScreenHeight;

            double overlapWidth = Math.Min(left + width, vsRight) - Math.Max(left, vsLeft);
            double overlapHeight = Math.Min(top + height, vsBottom) - Math.Max(top, vsTop);

            return overlapWidth >= 100 && overlapHeight >= 50;
        }

        private void ConsoleTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox textBox)
                textBox.ScrollToEnd();
        }
    }
}
