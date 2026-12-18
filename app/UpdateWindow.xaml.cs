using System.Windows;
using System.Windows.Input;

namespace DailyVocab;

public partial class UpdateWindow : Window
{
    private readonly ReleaseUpdateInfo _info;

    public UpdateWindow(ReleaseUpdateInfo info)
    {
        InitializeComponent();
        _info = info;

        TitleText.Text = $"มีอัปเดตใหม่ v{info.Version}";
        SubText.Text = $"เวอร์ชันปัจจุบัน: v{Updater.CurrentVersionString}";
        NotesText.Text = info.ReleaseNotes;
        DataStore.ApplyDialogScale(this);

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };
    }

    private void LaterBtn_Click(object sender, RoutedEventArgs e) => Close();

    private async void InstallBtn_Click(object sender, RoutedEventArgs e)
    {
        InstallBtn.IsEnabled = false;
        LaterBtn.IsEnabled = false;
        CloseBtn.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;

        var progress = new Progress<double>(pct =>
        {
            DownloadProgress.Value = pct;
            ProgressText.Text = $"กำลังดาวน์โหลดอัปเดต v{_info.Version}... {pct:0}%";
        });

        try
        {
            await Updater.DownloadAndInstallAsync(_info, progress);
        }
        catch (Exception ex)
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            InstallBtn.IsEnabled = true;
            LaterBtn.IsEnabled = true;
            CloseBtn.IsEnabled = true;
            AppModal.ShowInfo(this, "อัปเดตไม่สำเร็จ", $"ดาวน์โหลดไม่สำเร็จ:\n{ex.Message}", AppModal.ModalKind.Warning);
        }
    }
}
