using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DailyVocab;

public partial class App : System.Windows.Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _showWindowEvent;
    private RegisteredWaitHandle? _showWindowWait;
    private Forms.NotifyIcon? _tray;
    private DispatcherTimer? _timer;
    private DispatcherTimer? _updateTimer;
    private DataStore? _store;
    private MainPopup? _mainPopup;
    private SettingsWindow? _settingsWindow;
    private QuizWindow? _quizWindow;
    private dynamic? _sapi;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            System.Windows.MessageBox.Show(args.Exception.ToString(), "Daily Vocab Error");
            args.Handled = true;
        };

        try
        {
            bool created;
            _mutex = new Mutex(true, "Global\\DailyVocabPopupAppMutex", out created);
            bool isStartup = e.Args.Any(a => a.Equals("--startup", StringComparison.OrdinalIgnoreCase));

            if (!created)
            {
                if (!isStartup)
                {
                    if (EventWaitHandle.TryOpenExisting("Local\\DailyVocabShowWindowEvent", out var showEvent))
                    {
                        using (showEvent) { showEvent.Set(); }
                    }
                    else
                    {
                        AppModal.ShowInfo(null, "Daily Vocab",
                            "โปรแกรม Daily Vocab กำลังทำงานอยู่แล้วครับ (ดูที่ไอคอนมุมขวาล่าง / System Tray)");
                    }
                }
                Shutdown();
                return;
            }

            _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DailyVocabShowWindowEvent");
            _showWindowWait = ThreadPool.RegisterWaitForSingleObject(
                _showWindowEvent,
                (_, _) => Dispatcher.BeginInvoke(() => ShowMainPopup(onlyIfUnread: false)),
                null,
                -1,
                false);

            var baseDir = AppContext.BaseDirectory;
            if (!File.Exists(Path.Combine(baseDir, "vocab.json")))
            {
                var parent = Directory.GetParent(baseDir.TrimEnd(Path.DirectorySeparatorChar))?.FullName;
                if (parent is not null && File.Exists(Path.Combine(parent, "vocab.json")))
                    baseDir = parent;
            }
            if (!File.Exists(Path.Combine(baseDir, "vocab.json")))
            {
                var installedDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DailyVocab");
                if (File.Exists(Path.Combine(installedDir, "vocab.json")))
                    baseDir = installedDir;
            }
            var vocabFile = Path.Combine(baseDir, "vocab.json");
            using (var stream = typeof(App).Assembly.GetManifestResourceStream("vocab.json"))
            {
                if (stream is not null)
                {
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    var embeddedBytes = ms.ToArray();
                    bool needsWrite = !File.Exists(vocabFile);
                    if (!needsWrite)
                    {
                        var diskInfo = new FileInfo(vocabFile);
                        if (diskInfo.Length != embeddedBytes.Length)
                        {
                            needsWrite = true;
                        }
                        else
                        {
                            var embeddedHash = System.Security.Cryptography.SHA256.HashData(embeddedBytes);
                            using var existing = File.OpenRead(vocabFile);
                            var diskHash = System.Security.Cryptography.SHA256.HashData(existing);
                            needsWrite = !embeddedHash.AsSpan().SequenceEqual(diskHash);
                        }
                    }
                    if (needsWrite)
                    {
                        File.WriteAllBytes(vocabFile, embeddedBytes);
                    }
                }
            }

            if (!File.Exists(Path.Combine(baseDir, "vocab.json")))
            {
                AppModal.ShowInfo(null, "Daily Vocab Error", $"ไม่พบไฟล์ vocab.json ใน {baseDir}", AppModal.ModalKind.Warning);
                Shutdown();
                return;
            }

            _store = new DataStore(baseDir);

            try
            {
                var sapiType = Type.GetTypeFromProgID("SAPI.SpVoice");
                if (sapiType is not null) _sapi = Activator.CreateInstance(sapiType);
            }
            catch { }

            SyncAppIcon();
            SetupTray();

            var settings = _store.GetSettings();
            DataStore.ApplyThemeToResources(settings.ThemeId, settings.UiStyle);
            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(Math.Max(1, settings.IntervalMinutes))
            };
            _timer.Tick += (_, _) => ShowMainPopup(onlyIfUnread: true);
            _timer.Start();

            ShowMainPopup(onlyIfUnread: isStartup);

            _ = Task.Delay(3000).ContinueWith(_ =>
                Dispatcher.BeginInvoke(() => _ = Updater.CheckForUpdateAsync(silent: true)));

            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            _updateTimer.Tick += (_, _) => _ = Updater.CheckForUpdateAsync(silent: true);
            _updateTimer.Start();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.ToString(), "Daily Vocab Startup Error");
            Shutdown();
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);

    private void SyncAppIcon()
    {
        if (_store is null) return;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DailyVocab.ico");
            if (stream is null) return;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();

            var icoPath = Path.Combine(_store.BaseDir, "DailyVocab.ico");
            if (!File.Exists(icoPath) || !File.ReadAllBytes(icoPath).AsSpan().SequenceEqual(bytes))
            {
                File.WriteAllBytes(icoPath, bytes);
                SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero);
            }
        }
        catch { }
    }

    private void SetupTray()
    {
        var icoPath = _store is not null ? Path.Combine(_store.BaseDir, "DailyVocab.ico") : "";
        var trayIcon = File.Exists(icoPath)
            ? new System.Drawing.Icon(icoPath)
            : System.Drawing.SystemIcons.Information;

        _tray = new Forms.NotifyIcon
        {
            Icon = trayIcon,
            Text = "Daily Vocab - ศัพท์ภาษาอังกฤษวันละคำ",
            Visible = true
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("แสดงคำศัพท์วันนี้ (Show Word)", null, (_, _) => ShowMainPopup(onlyIfUnread: false));
        menu.Items.Add("ตั้งค่า (Settings)", null, (_, _) => ShowSettings());
        menu.Items.Add("รีสตาร์ทโปรแกรม (Restart)", null, (_, _) => RestartApp());
        menu.Items.Add("ออกจากโปรแกรม (Exit)", null, (_, _) => ExitApp());
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowMainPopup(onlyIfUnread: false);
    }

    public void Speak(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || _sapi is null || _store is null) return;
        int rate = _store.GetSettings().SpeechRate;
        Task.Run(() =>
        {
            try
            {
                _sapi.Rate = rate;
                _sapi.Speak(text, 3); // SVSFlagsAsync | SVSFPurgeBeforeSpeak
            }
            catch { }
        });
    }

    public void UpdateTimerInterval(int minutes)
    {
        if (_timer is not null)
            _timer.Interval = TimeSpan.FromMinutes(Math.Max(1, minutes));
    }

    public void ShowMainPopup(bool onlyIfUnread)
    {
        if (_store is null) return;
        var st = _store.GetActiveState();
        var settings = _store.GetSettings();
        bool shouldSkip = settings.RemindUntilQuizDone
            ? DataStore.TestBatchCompleted(st)
            : st.IsRead;
        if (onlyIfUnread && shouldSkip) return;

        _ = Updater.CheckForUpdateAsync(silent: true);

        bool shouldPromptQuiz = onlyIfUnread && settings.RemindUntilQuizDone && st.IsRead && !st.BatchQuizDone;

        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }
        if (_quizWindow is not null)
        {
            if (_quizWindow.WindowState == WindowState.Minimized) _quizWindow.WindowState = WindowState.Normal;
            _quizWindow.Activate();
            return;
        }
        if (_mainPopup is not null)
        {
            if (_mainPopup.WindowState == WindowState.Minimized) _mainPopup.WindowState = WindowState.Normal;
            _mainPopup.Activate();
            if (shouldPromptQuiz) _mainPopup.Dispatcher.BeginInvoke(() => _mainPopup.PromptQuizNow());
            return;
        }

        _mainPopup = new MainPopup(_store, this);
        _mainPopup.Closed += (_, _) => _mainPopup = null;
        _mainPopup.Show();
        if (shouldPromptQuiz) _mainPopup.Dispatcher.BeginInvoke(() => _mainPopup.PromptQuizNow());
    }

    public void ShowSettings()
    {
        if (_store is null) return;
        if (_settingsWindow is not null) { _settingsWindow.Activate(); return; }

        _settingsWindow = new SettingsWindow(_store, this);
        if (_mainPopup is not null)
        {
            _settingsWindow.Owner = _mainPopup;
            _settingsWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        AppModal.ShowWithBlur(_settingsWindow, _mainPopup);
    }

    public void ShowQuiz(List<VocabItem> words)
    {
        if (_store is null) return;
        if (words.Count == 0)
        {
            AppModal.ShowInfo(_mainPopup, "แบบทดสอบประจำวัน", "ยังไม่มีคำศัพท์ที่กดอ่านแล้วในวันนี้ครับ");
            return;
        }
        if (_quizWindow is not null) { _quizWindow.Activate(); return; }

        _quizWindow = new QuizWindow(_store, this, words);
        if (_mainPopup is not null)
        {
            _quizWindow.Owner = _mainPopup;
            _quizWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        _quizWindow.Closed += (_, _) => _quizWindow = null;
        AppModal.ShowWithBlur(_quizWindow, _mainPopup);
    }

    public void RefreshMainPopup(bool selectFirstUnread = false, bool applySettings = true)
    {
        if (_mainPopup is not null)
        {
            _mainPopup.RefreshFromStore(selectFirstUnread, applySettings);
            _mainPopup.Activate();
            return;
        }
        ShowMainPopup(onlyIfUnread: false);
    }

    private void RestartApp()
    {
        try { _settingsWindow?.Close(); } catch { }
        try { _quizWindow?.Close(); } catch { }
        try { _mainPopup?.Close(); } catch { }
        _timer?.Stop();
        _updateTimer?.Stop();
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        try { _showWindowWait?.Unregister(null); _showWindowWait = null; } catch { }
        try { _showWindowEvent?.Dispose(); _showWindowEvent = null; } catch { }
        try { _mutex?.ReleaseMutex(); _mutex?.Dispose(); _mutex = null; } catch { }

        if (_store is not null)
        {
            Process.Start(new ProcessStartInfo(_store.ExePath) { UseShellExecute = true });
        }
        Shutdown();
    }

    private void ExitApp()
    {
        _timer?.Stop();
        _updateTimer?.Stop();
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        try { _showWindowWait?.Unregister(null); _showWindowWait = null; } catch { }
        try { _showWindowEvent?.Dispose(); _showWindowEvent = null; } catch { }
        try { _mutex?.ReleaseMutex(); _mutex?.Dispose(); _mutex = null; } catch { }
        Shutdown();
    }
}
