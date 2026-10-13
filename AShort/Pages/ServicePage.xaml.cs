using System.Windows.Controls;
using AShort.ViewModels;

namespace AShort.Pages;

public partial class ServicePage : System.Windows.Controls.UserControl
{
    public ServicePage()
    {
        InitializeComponent();
        DataContext = new ServicePageViewModel();
    }
}
