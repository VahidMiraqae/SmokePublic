using Smoke.Data;
using Smoke.Services;

namespace Smoke.Games.Lan;

/// <summary>Reaches the player when no game page has their attention.</summary>
public interface IGameAlerts
{
    /// <param name="route">The Smoke page that opens when the player clicks the notification.</param>
    void Show(string title, string body, string route);
}

/// <summary>A Windows toast, and an entry in Notifications for whoever missed it.</summary>
public sealed class GameAlerts : IGameAlerts
{
    public void Show(string title, string body, string route)
    {
        try
        {
            var messageId = ToastStore.Save(title, body, route);
            NotificationLog.Add(title, body);
            ToastService.Show(title, body, messageId);
        }
        // A failed notification must not fail the message from the other computer.
        catch (Exception e) { ErrorLog.Write("games notification", e); }
    }
}
