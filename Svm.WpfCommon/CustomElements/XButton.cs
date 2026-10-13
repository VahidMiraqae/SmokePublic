using System.Windows;
using System.Windows.Controls;

namespace Svm.WpfCommon.CustomElements;

public class XButton : Button
{
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register("CornerRadius", typeof(CornerRadius), typeof(XButton), new PropertyMetadata(new CornerRadius(0)));
    public CornerRadius CornerRadius { get { return (CornerRadius)GetValue(CornerRadiusProperty); } set { SetValue(CornerRadiusProperty, value); } }

    static XButton()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(XButton), new FrameworkPropertyMetadata(typeof(XButton)));
    }
}
