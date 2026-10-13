using System.Windows;

namespace AShort;

public partial class CredentialPrompt : Window
{
    public string Account { get; private set; } = string.Empty;
    public string Password { get; private set; } = string.Empty;

    public CredentialPrompt(string defaultAccount)
    {
        InitializeComponent();
        AccountBox.Text = defaultAccount;
        Loaded += (_, _) => AccountBox.Focus();
    }

    /// <summary>
    /// Shows the prompt on the current (UI) thread and returns the entered
    /// account and password, or (null, null) if cancelled.
    /// </summary>
    public static (string? Account, string? Password) Ask()
    {
        var defaultAccount = $"{Environment.UserDomainName}\\{Environment.UserName}";
        var prompt = new CredentialPrompt(defaultAccount);
        return prompt.ShowDialog() == true
            ? (prompt.Account, prompt.Password)
            : (null, null);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Account = AccountBox.Text.Trim();
        Password = PasswordBox.Password;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
