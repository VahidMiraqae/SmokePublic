using System.Windows;
using System.Windows.Controls;

namespace Svm.WpfCommon.CustomElements;

public class XCopyPasteClearTextBox : XTextBox
{
    public static readonly DependencyProperty CopyFormatActionProperty = DependencyProperty.Register("CopyFormatAction", typeof(Func<string, string>), typeof(XCopyPasteClearTextBox), new FrameworkPropertyMetadata(null));
    public Func<string, string> CopyFormatAction { get => (Func<string, string>)GetValue(CopyFormatActionProperty); set { SetValue(CopyFormatActionProperty, value); } }


    public static readonly DependencyProperty IsEditingProperty = DependencyProperty.Register("IsEditing", typeof(bool), typeof(XCopyPasteClearTextBox), new FrameworkPropertyMetadata(false));
    public bool IsEditing { get => (bool)GetValue(IsEditingProperty); private set { SetValue(IsEditingProperty, value); } }


    static XCopyPasteClearTextBox()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(XCopyPasteClearTextBox), new FrameworkPropertyMetadata(typeof(XCopyPasteClearTextBox)));
    }


    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(Text))
        {
            var finalText = Text;
            if (CopyFormatAction is not null)
            {
                finalText = CopyFormatAction.Invoke(Text);
            }
            Clipboard.SetText(finalText);
        }
    }

    private void PasteButton_Click(object sender, RoutedEventArgs e)
    {
        var cText = Clipboard.GetText();
        Focus();
        if (!string.IsNullOrWhiteSpace(cText))
        {
            Text = cText;
        }
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        Focus();
        Text = string.Empty;
    }

    protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusedChanged(e);
        IsEditing = (bool)e.NewValue && !IsReadOnly;
    }


    protected override void OnGotFocus(RoutedEventArgs e)
    {
        base.OnGotFocus(e);
        //SelectionStart = Text.Length;
        //SelectionLength = 0;
    }










    public static readonly DependencyProperty ButtonStyleProperty = DependencyProperty.Register(nameof(ButtonStyle), typeof(Style), typeof(XCopyPasteClearTextBox));
    public Style ButtonStyle { get => (Style)GetValue(ButtonStyleProperty); set => SetValue(ButtonStyleProperty, value); }




    //public static readonly DependencyProperty CopyButtonStyleProperty = DependencyProperty.Register(nameof(CopyButtonStyle), typeof(Style), typeof(XCopyPasteClearTextBox));
    //public Style CopyButtonStyle { get => (Style)GetValue(CopyButtonStyleProperty); set => SetValue(CopyButtonStyleProperty, value); }

    //public static readonly DependencyProperty PasteButtonStyleProperty = DependencyProperty.Register(nameof(PasteButtonStyle), typeof(Style), typeof(XCopyPasteClearTextBox));
    //public Style PasteButtonStyle { get => (Style)GetValue(PasteButtonStyleProperty); set => SetValue(PasteButtonStyleProperty, value); }

    //public static readonly DependencyProperty ClearButtonStyleProperty = DependencyProperty.Register(nameof(ClearButtonStyle), typeof(Style), typeof(XCopyPasteClearTextBox));
    //public Style ClearButtonStyle { get => (Style)GetValue(ClearButtonStyleProperty); set => SetValue(ClearButtonStyleProperty, value); }

    //public static readonly DependencyProperty CopyButtonContentProperty = DependencyProperty.Register(nameof(CopyButtonContent), typeof(object), typeof(XCopyPasteClearTextBox), new PropertyMetadata("Copy"));
    //public object CopyButtonContent { get => GetValue(CopyButtonContentProperty); set => SetValue(CopyButtonContentProperty, value); }

    //public static readonly DependencyProperty PasteButtonContentProperty = DependencyProperty.Register(nameof(PasteButtonContent), typeof(object), typeof(XCopyPasteClearTextBox), new PropertyMetadata("Paste"));
    //public object PasteButtonContent { get => GetValue(PasteButtonContentProperty); set => SetValue(PasteButtonContentProperty, value); }

    //public static readonly DependencyProperty ClearButtonContentProperty = DependencyProperty.Register(nameof(ClearButtonContent), typeof(object), typeof(XCopyPasteClearTextBox), new PropertyMetadata("Clear"));
    //public object ClearButtonContent { get => GetValue(ClearButtonContentProperty); set => SetValue(ClearButtonContentProperty, value); }

    //public static readonly DependencyProperty ButtonWidthProperty = DependencyProperty.Register(nameof(ButtonWidth), typeof(double), typeof(XCopyPasteClearTextBox), new PropertyMetadata(60.0));
    //public double ButtonWidth { get => (double)GetValue(ButtonWidthProperty); set => SetValue(ButtonWidthProperty, value); }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        var copyBtn = GetTemplateChild("PART_CopyButton") as Button;
        var pasteBtn = GetTemplateChild("PART_PasteButton") as Button;
        var clearBtn = GetTemplateChild("PART_ClearButton") as Button;

        if (copyBtn != null)
        {
            copyBtn.Click += CopyButton_Click;
            // Apply styles if they exist
            if (ButtonStyle != null) copyBtn.Style = ButtonStyle;
            //if (CopyButtonContent != null) copyBtn.Content = CopyButtonContent;
            //copyBtn.Width = ButtonWidth;
        }

        if (pasteBtn != null)
        {
            pasteBtn.Click += PasteButton_Click;
            if (ButtonStyle != null) pasteBtn.Style = ButtonStyle;
            //if (PasteButtonContent != null) pasteBtn.Content = PasteButtonContent;
            //pasteBtn.Width = ButtonWidth;
        }

        if (clearBtn != null)
        {
            clearBtn.Click += ClearButton_Click;
            if (ButtonStyle != null) clearBtn.Style = ButtonStyle;
            //if (ClearButtonContent != null) clearBtn.Content = ClearButtonContent;
            //clearBtn.Width = ButtonWidth;
        }
    }











}
