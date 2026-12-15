using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DailyVocabSetup;

public partial class SetupWindow : Window
{
    public SetupWindow()
    {
        InitializeComponent();
        PathBox.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DailyVocab"
        );
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };
    }

    private void BrowseBtn_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            SelectedPath = PathBox.Text,
            Description = "เลือกโฟลเดอร์สำหรับติดตั้ง Daily Vocab"
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK)
        {
            PathBox.Text = Path.Combine(dlg.SelectedPath, "DailyVocab");
        }
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e) => Close();

    private async void InstallBtn_Click(object sender, RoutedEventArgs e)
    {
        string targetDir = PathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(targetDir)) return;

        InstallBtn.IsEnabled = false;
        CancelBtn.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        StatusText.Visibility = Visibility.Visible;
        StatusText.Text = "กำลังเตรียมติดตั้ง...";
        Progress.Value = 15;

        bool createDesktop = DesktopCheck.IsChecked == true;
        bool addStartup = StartupCheck.IsChecked == true;
        bool launchAfter = LaunchCheck.IsChecked == true;

        try
        {
            await Task.Run(() =>
            {
                foreach (var p in Process.GetProcessesByName("DailyVocab"))
                {
                    try { p.Kill(); p.WaitForExit(2000); } catch { }
                }

                Directory.CreateDirectory(targetDir);

                ExtractResource("DailyVocab.exe", Path.Combine(targetDir, "DailyVocab.exe"));
                Dispatcher.Invoke(() => { Progress.Value = 55; StatusText.Text = "กำลังติดตั้งคลังคำศัพท์ 4,000 คำ..."; });

                ExtractResource("vocab.json", Path.Combine(targetDir, "vocab.json"));
                ExtractResource("DailyVocab.ico", Path.Combine(targetDir, "DailyVocab.ico"));

                Dispatcher.Invoke(() => { Progress.Value = 80; StatusText.Text = "กำลังสร้าง Shortcut และลงทะเบียนโปรแกรม..."; });

                // Copy self as Uninstall.exe for Windows Settings -> Apps
                var selfExe = Environment.ProcessPath;
                var uninstallExe = Path.Combine(targetDir, "Uninstall.exe");
                if (!string.IsNullOrEmpty(selfExe) && File.Exists(selfExe))
                {
                    File.Copy(selfExe, uninstallExe, true);
                }

                string appExe = Path.Combine(targetDir, "DailyVocab.exe");
                string icoPath = Path.Combine(targetDir, "DailyVocab.ico");

                if (createDesktop)
                {
                    CreateShortcut(
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Daily Vocab.lnk"),
                        appExe, targetDir, icoPath, "");
                }

                CreateShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Daily Vocab.lnk"),
                    appExe, targetDir, icoPath, "");

                if (addStartup)
                {
                    CreateShortcut(
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "DailyVocab.lnk"),
                        appExe, targetDir, icoPath, "--startup");
                }

                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DailyVocab");
                key.SetValue("DisplayName", "Daily Vocab");
                key.SetValue("DisplayVersion", "1.0.0");
                key.SetValue("Publisher", "Daily Vocab");
                key.SetValue("DisplayIcon", icoPath);
                key.SetValue("InstallLocation", targetDir);
                key.SetValue("UninstallString", $"\"{uninstallExe}\" --uninstall");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            });

            Progress.Value = 100;
            StatusText.Text = "ติดตั้งเสร็จสมบูรณ์!";

            if (launchAfter)
            {
                Process.Start(new ProcessStartInfo(Path.Combine(targetDir, "DailyVocab.exe"))
                {
                    WorkingDirectory = targetDir,
                    UseShellExecute = true
                });
            }

            System.Windows.MessageBox.Show("ติดตั้ง Daily Vocab เรียบร้อยแล้วครับ!", "ติดตั้งสำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }
        catch (Exception ex)
        {
            InstallBtn.IsEnabled = true;
            CancelBtn.IsEnabled = true;
            System.Windows.MessageBox.Show($"เกิดข้อผิดพลาดระหว่างติดตั้ง:\n{ex.Message}", "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void ExtractResource(string resName, string outPath)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new FileNotFoundException($"Missing embedded resource: {resName}");
        using var fs = File.Create(outPath);
        stream.CopyTo(fs);
    }

    private static void CreateShortcut(string lnkPath, string targetExe, string workDir, string icoPath, string args)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic sc = shell.CreateShortcut(lnkPath);
        sc.TargetPath = targetExe;
        sc.WorkingDirectory = workDir;
        sc.IconLocation = $"{icoPath},0";
        if (!string.IsNullOrEmpty(args)) sc.Arguments = args;
        sc.Description = "Daily Vocab - ศัพท์ภาษาอังกฤษวันละคำ";
        sc.Save();
    }
}
