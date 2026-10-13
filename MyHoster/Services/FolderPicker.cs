using System.IO;
using Microsoft.Win32;

namespace MyHoster.Services
{
    /// <summary>WPF implementation of <see cref="IFolderPicker"/> using <see cref="OpenFolderDialog"/>.</summary>
    public class FolderPicker : IFolderPicker
    {
        public string? PickFolder(string title, string? initialDirectory)
        {
            var dialog = new OpenFolderDialog { Title = title };
            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
                dialog.InitialDirectory = initialDirectory;

            return dialog.ShowDialog() == true ? dialog.FolderName : null;
        }
    }
}
