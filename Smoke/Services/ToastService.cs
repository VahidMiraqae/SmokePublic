using System.Diagnostics;
using System.IO;

namespace Smoke.Services;

/// <summary>
/// Displays a native Windows toast that, when clicked, activates the
/// ashort:// protocol to open the full message window.
/// </summary>
public static class ToastService
{
    public const string ProtocolScheme = "ashort";

    /// <summary>The app identity Windows shows on toasts. Registered with a display name and icon in ProtocolRegistration.</summary>
    public const string AppUserModelId = "Smoke";

    /// <summary>
    /// Queues the toast on a background thread. powershell.exe takes about a second and can block for up to 3 s,
    /// so the caller (for example the to-do reminder loop) does not wait for it.
    /// </summary>
    public static void Show(string title, string body, string messageId)
    {
        if (!ToastStore.IsValidId(messageId)) return;
        _ = System.Threading.Tasks.Task.Run(() => ShowNow(title, body, messageId));
    }

    private static void ShowNow(string title, string body, string messageId)
    {
        try
        {
            var launch = $"{ProtocolScheme}://message?id={messageId}";
            var script =
                "$null = [Windows.UI.Notifications.ToastNotificationManager,Windows.UI,ContentType=WindowsRuntime]; " +
                "$x = [Windows.UI.Notifications.ToastNotificationManager,Windows.UI,ContentType=WindowsRuntime]::GetTemplateContent(2); " +
                "[void]$x.SelectSingleNode('//text[@id=1]').AppendChild($x.CreateTextNode('" + Escape(title) + "')); " +
                "[void]$x.SelectSingleNode('//text[@id=2]').AppendChild($x.CreateTextNode('" + Escape(body) + "')); " +
                "[void]$x.DocumentElement.SetAttribute('activationType','protocol'); " +
                "[void]$x.DocumentElement.SetAttribute('launch','" + Escape(launch) + "'); " +
                "$tn = [Windows.UI.Notifications.ToastNotification,Windows.UI,ContentType=WindowsRuntime]::new($x); " +
                "[Windows.UI.Notifications.ToastNotificationManager,Windows.UI,ContentType=WindowsRuntime]::CreateToastNotifier('" + AppUserModelId + "').Show($tn)";

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    // Base64 UTF-16 so no character in title/body can alter the command line.
                    Arguments = "-NoProfile -WindowStyle Hidden -EncodedCommand " +
                                Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)),
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            if (!process.WaitForExit(3000))
            {
                try { process.Kill(); } catch { }
            }
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "error.log"), $"{DateTime.Now}: {ex.Message}\n"); }
            catch { }
        }
    }

    private static string Escape(string value) => value.Replace("'", "''");
}
