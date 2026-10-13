using System.Windows;
using System.Windows.Controls;

namespace Svm.WpfCommon.CustomElements;

public class XTextBox : TextBox
{
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register("CornerRadius", typeof(CornerRadius), typeof(XTextBox), new PropertyMetadata(new CornerRadius(0)));
    public CornerRadius CornerRadius { get { return (CornerRadius)GetValue(CornerRadiusProperty); } set { SetValue(CornerRadiusProperty, value); } }

    static XTextBox()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(XTextBox), new FrameworkPropertyMetadata(typeof(XTextBox)));
    }
}