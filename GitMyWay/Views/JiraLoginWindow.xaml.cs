using GitMyWay.ViewModels;
using System.Windows;

namespace GitMyWay.Views
{
    /// <summary>
    /// Interaction logic for JiraLoginWindow.xaml
    /// </summary>
    public partial class JiraLoginWindow : Window
    {
        private TaskLoginVm taskLoginVm;
        private MainVm mainVm;

        public string Username { get; set; }
        public string Password { get; set; }

        public JiraLoginWindow(TaskLoginVm taskLoginVm, MainVm mainVm)
        {
            InitializeComponent();
            this.taskLoginVm = taskLoginVm;
            this.mainVm = mainVm;
        }

        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                loginBtn.IsEnabled = false;
                messageTxtBlk.Text = "Loggin in ...";
                await taskLoginVm.Login(usernameTxtBx.Text, passwordTxtBx.Text);
            }
            catch { }
            if (mainVm.IsJiraConfiged)
            {
                messageTxtBlk.Text = "Success 😀";
                await Task.Delay(1000);
                Close();
            }
            else
            {
                loginBtn.IsEnabled = true;
                messageTxtBlk.Text = "Failed 😑";
            }
        }
    }
}
