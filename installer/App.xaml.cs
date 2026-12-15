using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace DailyVocabSetup;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            RunUninstall();
            Shutdown();
            return;
        }

        var win = new SetupWindow();
        win.Show();
    }

    private static void RunUninstall()
    {
        var res = System.Windows.MessageBox.Show(
            "ต้องการถอนการติดตั้งโปรแกรม Daily Vocab ออกจากเครื่องใช่หรือไม่?",
            "ถอนการติดตั้ง Daily Vocab",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;

        foreach (var p in Process.GetProcessesByName("DailyVocab"))
        {
            try { p.Kill(); p.WaitForExit(2000); } catch { }
        }

        string installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DailyVocab");
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DailyVocab");
            var loc = key?.GetValue("InstallLocation")?.ToString();
            if (!string.IsNullOrWhiteSpace(loc)) installDir = loc;
        }
        catch { }

        string[] shortcuts =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Daily Vocab.lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "DailyVocab.lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Daily Vocab.lnk")
        ];
        foreach (var sc in shortcuts)
        {
            try { if (File.Exists(sc)) File.Delete(sc); } catch { }
        }

        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DailyVocab", false); } catch { }

        // Remove installed files (except running uninstaller, which gets cleaned via cmd /c timeout)
        if (Directory.Exists(installDir))
        {
            foreach (var f in Directory.GetFiles(installDir))
            {
                if (!f.EndsWith("Uninstall.exe", StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(f); } catch { }
                }
            }
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 >nul & rmdir /s /q \"{installDir}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch { }
        }

        System.Windows.MessageBox.Show("ถอนการติดตั้ง Daily Vocab เรียบร้อยแล้วครับ", "Daily Vocab");
    }
}
