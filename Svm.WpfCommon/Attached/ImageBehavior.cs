using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Svm.WpfCommon.Attached;

public static class ImageBehavior
{
    public static readonly DependencyProperty EnableRetryProperty = DependencyProperty.RegisterAttached("EnableRetry", typeof(bool), typeof(ImageBehavior), new PropertyMetadata(false, OnEnableRetryChanged));

    public static bool GetEnableRetry(DependencyObject obj) => (bool)obj.GetValue(EnableRetryProperty);
    public static void SetEnableRetry(DependencyObject obj, bool value) => obj.SetValue(EnableRetryProperty, value);

    public static readonly DependencyProperty MaxRetriesProperty = DependencyProperty.RegisterAttached("MaxRetries", typeof(int), typeof(ImageBehavior), new PropertyMetadata(3));

    public static int GetMaxRetries(DependencyObject obj) => (int)obj.GetValue(MaxRetriesProperty);
    public static void SetMaxRetries(DependencyObject obj, int value) => obj.SetValue(MaxRetriesProperty, value);

    private static void OnEnableRetryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Image image && (bool)e.NewValue)
        {
            image.ImageFailed += async (sender, args) =>
            {
                var img = (Image)sender;
                var maxRetries = GetMaxRetries(img);
                var originalSource = img.Source as BitmapImage;
                var uri = originalSource?.UriSource;
                var binding = img.GetBindingExpression(Image.SourceProperty);
                var propName = binding.ResolvedSourcePropertyName;
                var p = binding.ResolvedSource?.GetType().GetProperty(propName);
                if (p is null)
                {
                    return;
                }
                uri = new Uri(p.GetValue(binding.ResolvedSource) as string);
                Debug.WriteLine(uri);
                var breakIt = false;
                for (int i = 1; i <= maxRetries; i++)
                {
                    if (breakIt)
                    {
                        break;
                    }
                    await Task.Delay(i * 1000);
                    try
                    {
                        var newImage = new BitmapImage(uri);
                        newImage.DownloadCompleted += (s, e) =>
                        {
                            Application.Current.Dispatcher.Invoke(() => img.Source = newImage);
                            breakIt = true;
                        };
                    }
                    catch { }
                }
            };
        }
    }
}