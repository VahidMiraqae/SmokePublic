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
        }
        catch
        {
            // Best effort.
        }
    }
}
