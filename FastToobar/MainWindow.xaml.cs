using Microsoft.Data.SqlClient;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;

namespace FastToobar
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            // codeReviewer.Text = CodeReviewer();
            DataContext = new MainViewModel();
        }

        private double CalculateLeft()
        {
            double widthInDips = SystemParameters.PrimaryScreenWidth;
            double heightInDips = SystemParameters.PrimaryScreenHeight;
            var x = widthInDips / 2;
            return x + (x - ActualWidth) / 2;
        }

        private void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                this.DragMove();

            double heightInDips = SystemParameters.PrimaryScreenHeight;
            var h = SystemParameters.WorkArea;
            Top = Top < (h.Height / 2) ? 0 : (h.Height - ActualHeight);
        }

        private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                Close();
            }
        }

        private async void Window_ContentRendered(object sender, EventArgs e)
        {
            Left = CalculateLeft();

            //dbselect.ItemsSource = await NewMethod1();

            //string db = "";
            //await Task.Run(async () =>
            //{
            //    string text = null;
            //    for (int i = 0; i < 10; i++)
            //    {
            //        try
            //        {
            //            text = System.IO.File.ReadAllText(settingPath);
            //            break;
            //        }
            //        catch (Exception)
            //        {
            //            await Task.Delay(200);
            //        }
            //    }
            //    if (text is null)
            //    {
            //        return;
            //    }
            //    var res = Regex.Match(text, @"(^\s*?""RTProDatabase.*;Database=)(.*?)(;)", RegexOptions.Multiline);
            //    db = res.Groups[2].ToString();
            //});
            //dbselect.SelectedItem = db;
        }

        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            //await SqlMr.MakeMr();
        }

        private async void Button_Click_1(object sender, RoutedEventArgs e)
        {
            var s = Process.Start(new ProcessStartInfo()
            {
                WorkingDirectory = Environment.CurrentDirectory,
                FileName = "BatchButtons\\Sql Pull.bat",
            });
            await s.WaitForExitAsync();
        }

        private async void Button_Click_2(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo()
            {
                WorkingDirectory = @"C:\Users\Vahid\Desktop\notes\V2\sources\",
                FileName = "RTProSL.http",
                UseShellExecute = true
            });
        }

        private async void Button_Click_3(object sender, RoutedEventArgs e)
        {
            var s = Process.Start(new ProcessStartInfo()
            {
                WorkingDirectory = Environment.CurrentDirectory,
                FileName = "BatchButtons\\Update UI.bat",
            });
            await s.WaitForExitAsync();
        }
        string mm = @"C:\Users\Vahid\Desktop\notes\V2\hosts\_PORT_\appsettings.Development.json";

        private async void Button_Click_4(object sender, RoutedEventArgs e)
        {
            await NewMethod("1111", "FA8574A2-2F3E-47AB-8FCC-816ACC231785");
        }
        private async void Button_Click_5(object sender, RoutedEventArgs e)
        {
            await NewMethod("2222", "0E94F92E-D348-4E88-93FC-28D613BED9AC");
        }
        private async void Button_Click_6(object sender, RoutedEventArgs e)
        {
            await NewMethod("3333", "52B0388F-78BD-4083-BFC3-F2BD84EAE2EB");
        }
        private async void Button_Click_7(object sender, RoutedEventArgs e)
        {
            await NewMethod("4444", "9C95075A-C27B-4DF8-BA3D-889F163EA101");
        }
        private async void Button_Click_8(object sender, RoutedEventArgs e)
        {
            await NewMethod("5555", "B9314C52-9853-41F4-AECF-328516F0B530");
        }

        private async Task NewMethod(string h, string gu)
        {
            var s = Process.Start(new ProcessStartInfo()
            {
                WorkingDirectory = @"C:\Users\Vahid\Desktop\notes\V2\hosts",
                FileName = "Copier.bat",
                Arguments = h,
                UseShellExecute = true
            });
            await s.WaitForExitAsync();
            var settingPath = mm.Replace("_PORT_", h);
            var content = System.IO.File.ReadAllText(settingPath);
            var match = Regex.Match(content, "ApplicationServiceBrokerId\":\\s\"(.*)\"");
            var conte1 = content.Replace(match.Value, $"ApplicationServiceBrokerId\": \"{gu}\"");
            System.IO.File.WriteAllText(settingPath, conte1);

            var s1 = Process.Start(new ProcessStartInfo()
            {
                WorkingDirectory = @"C:\Users\Vahid\Desktop\notes\V2\hosts",
                FileName = "Hoster.bat",
                Arguments = h,
                UseShellExecute = true
            });
            await s1.WaitForExitAsync();
        }

        //private void ComboBox_ContextMenuOpening(object sender, System.Windows.Controls.ContextMenuEventArgs e)
        //{
        //    dbselect.ItemsSource = new List<string>() { "vahid", "reza" };
        //}

        //private void dbselect_MouseDown(object sender, MouseButtonEventArgs e)
        //{

        //    dbselect.ItemsSource = new List<string>() { "vahid", "reza" };
        //}

        //private async void dbselect_DropDownOpened(object sender, EventArgs e)
        //{
        //    dbselect.ItemsSource = await NewMethod1();
        //}

        private static async Task<List<string>> NewMethod1()
        {
            using var a = new SqlConnection("Server=192.168.1.101;uid=slweb;password=slweb@npg3;TrustServerCertificate=True;MultipleActiveResultSets=true;");
            using var cmd = a.CreateCommand();
            cmd.CommandText = "SELECT D.name FROM sys.databases AS D ORDER BY D.name";
            await a.OpenAsync();
            var xx = await cmd.ExecuteReaderAsync();
            var dbs = new List<string>();
            while (xx.Read())
            {
                dbs.Add(xx.GetString(0));
            }

            return dbs;
        }

        string settingPath = @"C:\Users\Vahid\source\repos\RTProSLWeb\RTProSL.Presentation\appsettings.Development.json";
        //private async void dbselect_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        //{
        //    var db = dbselect.SelectedValue as string;

        //    var originalContent = System.IO.File.ReadAllText(settingPath);
        //    var modifiedContent = Regex.Replace(originalContent, @"(^\s*?""RTProDatabase.*;Database=)(.*?)(;)", a => a.Groups[1].ToString() + db + a.Groups[3].ToString(), RegexOptions.Multiline);
        //    System.IO.File.WriteAllText(settingPath, modifiedContent);
        //}

    }
}