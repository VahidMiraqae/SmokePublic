using System.Windows;
using AShort.Data;
using AShort.Services;

namespace AShort;

public partial class MessageWindow : Window
{
    public MessageWindow(string messageId)
    {
        InitializeComponent();

        var record = ToastStore.Load(messageId);
        if (record is null)
        {
            TitleText.Text = "AShort Notification";
            BodyText.Text = "The notification content is no longer available.";
            return;
        }

        TitleText.Text = record.Title;
        BodyText.Text = record.Body;
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        ClipboardHistory.CopyWithoutHistory(BodyText.Text);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
