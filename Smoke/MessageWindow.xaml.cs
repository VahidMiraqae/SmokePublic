using System.Windows;
using Smoke.Data;
using Smoke.Services;

namespace Smoke;

public partial class MessageWindow : Window
{
    public MessageWindow(string messageId)
    {
        InitializeComponent();

        var record = ToastStore.Load(messageId);
        if (record is null)
        {
            TitleText.Text = "Smoke Notification";
            BodyText.Text = "The notification content is no longer available.";
            return;
        }

        TitleText.Text = record.Title;
        BodyText.Text = record.Body;
    }

    private async void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        await ClipboardHistory.CopyWithoutHistoryAsync(BodyText.Text);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
