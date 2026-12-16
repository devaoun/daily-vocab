using System.Windows;
using System.Windows.Input;
using MediaColor = System.Windows.Media.Color;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace DailyVocab;

public partial class AppModal : Window
{
    public enum ModalKind { Info, Confirm, Warning }

    private bool _confirmed;

    private static SolidBrush Hex(string hex) => new((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    private AppModal(Window? owner, string title, string message, ModalKind kind, string okText, string cancelText)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        OkBtn.Content = okText;
        CancelBtn.Content = cancelText;

        if (kind == ModalKind.Confirm)
        {
            CancelBtn.Visibility = Visibility.Visible;
            IconGlyph.Text = "?";
            IconGlyph.Foreground = Hex("#FDE68A");
            OuterBorder.BorderBrush = Hex("#38BDF8");
        }
        else if (kind == ModalKind.Warning)
        {
            IconGlyph.Text = "!";
            IconGlyph.Foreground = Hex("#FCA5A5");
            OuterBorder.BorderBrush = Hex("#EF4444");
            OkBtn.Background = Hex("#DC2626");
        }

        if (owner is not null && owner.IsLoaded && owner.IsVisible)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { _confirmed = true; Close(); e.Handled = true; }
            else if (e.Key == Key.Escape) { _confirmed = false; Close(); e.Handled = true; }
        };
    }

    private void OkBtn_Click(object sender, RoutedEventArgs e)
    {
        _confirmed = true;
        Close();
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        _confirmed = false;
        Close();
    }

    public static void ShowInfo(Window? owner, string title, string message, ModalKind kind = ModalKind.Info, string okText = "ตกลง")
    {
        new AppModal(owner, title, message, kind, okText, "ยกเลิก").ShowDialog();
    }

    public static bool Confirm(Window? owner, string title, string message, string okText = "ยืนยัน", string cancelText = "ยกเลิก")
    {
        var modal = new AppModal(owner, title, message, ModalKind.Confirm, okText, cancelText);
        modal.ShowDialog();
        return modal._confirmed;
    }

    public static (bool Confirmed, bool OptionChecked) ConfirmWithOption(
        Window? owner, string title, string message, string optionText, bool initialChecked,
        string okText = "ยืนยัน", string cancelText = "ยกเลิก")
    {
        var modal = new AppModal(owner, title, message, ModalKind.Confirm, okText, cancelText);
        modal.OptionCheckText.Text = optionText;
        modal.OptionCheck.IsChecked = initialChecked;
        modal.OptionCheck.Visibility = Visibility.Visible;
        modal.ShowDialog();
        return (modal._confirmed, modal.OptionCheck.IsChecked == true);
    }
}
