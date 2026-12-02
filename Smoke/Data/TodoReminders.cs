using Smoke.Services;

namespace Smoke.Data;

/// <summary>
/// Shows a toast for each todo whose reminder time has passed. It runs in the host, so reminders do not
/// depend on a browser page being open. A todo is marked as notified only after its toast was shown.
/// </summary>
public static class TodoReminders
{
    private const string Key = "ashort.todos";
    private static System.Windows.Threading.DispatcherTimer? _timer;

    /// <summary>Call on the UI thread.</summary>
    public static void Start()
    {
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    private static void Tick()
    {
        try
        {
            var (list, _) = KvStore.Get(Key);
            var due = TodoReminderRules.Pick(list, DateTime.Now);
            if (due.Count == 0) return;

            var shown = new List<TodoReminderRules.Due>();
            foreach (var item in due)
            {
                try
                {
                    var messageId = ToastStore.Save("Todo due", item.Text, "/todos");
                    NotificationLog.Add("Todo due", item.Text);
                    ToastService.Show("Todo due", item.Text, messageId);
                    shown.Add(item);
                }
                catch
                {
                    // Not marked as notified, so the next tick tries again.
                }
            }

            if (shown.Count > 0)
                KvStore.Update(Key, text => text is null ? null : TodoReminderRules.MarkNotified(text, shown));
        }
        catch
        {
            // Try again on the next tick.
        }
    }
}
