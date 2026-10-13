using System.IO;
using Microsoft.Win32;

namespace AShort.Hoster.Services
{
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
