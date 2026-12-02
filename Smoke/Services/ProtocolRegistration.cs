using System.IO;
using Microsoft.Win32;

namespace Smoke.Services;

public static class ProtocolRegistration
{
    public static void Register()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return;

            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ToastService.ProtocolScheme}");
            key.SetValue("", "URL:Smoke Protocol");
            key.SetValue("URL Protocol", "");

            using var commandKey = key.CreateSubKey(@"shell\open\command");
            commandKey.SetValue("", $"\"{exePath}\" \"%1\"");

            // Toast identity: Windows shows this display name and icon on Smoke's notifications.
            // AppContext.BaseDirectory is the temp extraction folder of a single-file exe, so use the exe's own folder.
            var iconPath = Path.Combine(Path.GetDirectoryName(exePath)!, "icon.ico");
            using (var icon = typeof(ProtocolRegistration).Assembly.GetManifestResourceStream("icon.ico"))
            using (var file = icon is null ? null : File.Create(iconPath))
            {
                icon?.CopyTo(file!);
            }

            using var appKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{ToastService.AppUserModelId}");
            appKey.SetValue("DisplayName", "Smoke");
            if (File.Exists(iconPath)) appKey.SetValue("IconUri", iconPath);
        }
        catch
        {
            // Best effort.
        }
    }
}
