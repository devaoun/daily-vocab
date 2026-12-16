using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DailyVocab;

public partial class SettingsWindow : Window
{
    private readonly DataStore _store;
    private readonly App _app;

    public SettingsWindow(DataStore store, App app)
    {
        InitializeComponent();
        _store = store;
        _app = app;

        var s = _store.GetSettings();
        Topmost = s.Topmost;
        IntervalBox.Text = s.IntervalMinutes.ToString();
        WordsPerDayBox.Text = s.WordsPerDay.ToString();
        AutoSpeakCheck.IsChecked = s.AutoSpeak;
        TopmostCheck.IsChecked = s.Topmost;
        RemindQuizCheck.IsChecked = s.RemindUntilQuizDone;
        StartupCheck.IsChecked = _store.IsStartupEnabled();

        SelectByTag(FontScaleCombo, s.FontScale);
        SelectByTag(PositionCombo, s.WindowPosition);
        SelectByTag(SpeechRateCombo, s.SpeechRate.ToString());
        VersionText.Text = $"เวอร์ชัน {Updater.CurrentVersionString}";
        System.Windows.DataObject.AddPastingHandler(IntervalBox, OnNumericPaste);
        System.Windows.DataObject.AddPastingHandler(WordsPerDayBox, OnNumericPaste);

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };
    }

    private static void SelectByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if ((item.Tag?.ToString() ?? "") == tag)
            {
                combo.SelectedItem = item;
                break;
            }
        }
    }

    private static void OnNumericPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(typeof(string)))
        {
            var text = (string)e.DataObject.GetData(typeof(string));
            if (!text.All(char.IsDigit)) e.CancelCommand();
        }
        else
        {
            e.CancelCommand();
        }
    }

    private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = string.IsNullOrEmpty(e.Text) || !e.Text.All(char.IsDigit);
    }

    private void NumericBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            e.Handled = true;
            return;
        }
        if (sender is System.Windows.Controls.TextBox tb)
        {
            int max = tb == IntervalBox ? 1440 : 4000;
            if (e.Key == Key.Up) { AdjustNumericBox(tb, 1, 1, max); e.Handled = true; }
            else if (e.Key == Key.Down) { AdjustNumericBox(tb, -1, 1, max); e.Handled = true; }
        }
    }

    private static void AdjustNumericBox(System.Windows.Controls.TextBox tb, int delta, int min, int max)
    {
        int cur = int.TryParse(tb.Text.Trim(), out int val) ? val : min;
        int next = Math.Clamp(cur + delta, min, max);
        tb.Text = next.ToString();
        tb.CaretIndex = tb.Text.Length;
    }

    private void IntervalUp_Click(object sender, RoutedEventArgs e) => AdjustNumericBox(IntervalBox, 1, 1, 1440);
    private void IntervalDown_Click(object sender, RoutedEventArgs e) => AdjustNumericBox(IntervalBox, -1, 1, 1440);
    private void WordsUp_Click(object sender, RoutedEventArgs e) => AdjustNumericBox(WordsPerDayBox, 1, 1, 4000);
    private void WordsDown_Click(object sender, RoutedEventArgs e) => AdjustNumericBox(WordsPerDayBox, -1, 1, 4000);

    private void ResetAllBtn_Click(object sender, RoutedEventArgs e)
    {
        bool confirmed = AppModal.Confirm(
            this,
            "รีเซ็ตคำศัพท์ทั้งหมด",
            "ต้องการรีเซ็ตคำศัพท์ทั้งหมดให้กลับเป็นยังไม่อ่านใช่หรือไม่?\n(ยอดสะสม คำที่ผ่านแล้ว และคำที่ซ่อนถาวรจะถูกล้างทั้งหมด)",
            "รีเซ็ตทั้งหมด",
            "ยกเลิก");
        if (!confirmed) return;

        _store.ResetAllProgress();
        Close();
        _app.RefreshMainPopup(selectFirstUnread: true, applySettings: false);
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(IntervalBox.Text.Trim(), out int mins) || mins < 1)
        {
            AppModal.ShowInfo(this, "ค่าไม่ถูกต้อง", "กรุณากรอกจำนวนนาทีเป็นตัวเลขตั้งแต่ 1 ขึ้นไปครับ", AppModal.ModalKind.Warning);
            return;
        }
        if (!int.TryParse(WordsPerDayBox.Text.Trim(), out int wordsPerDay) || wordsPerDay < 1)
        {
            AppModal.ShowInfo(this, "ค่าไม่ถูกต้อง", "กรุณากรอกจำนวนคำต่อวันเป็นตัวเลขตั้งแต่ 1 ขึ้นไปครับ", AppModal.ModalKind.Warning);
            return;
        }

        int oldWordsPerDay = _store.GetSettings().WordsPerDay;
        bool wordsPerDayChanged = wordsPerDay != oldWordsPerDay;

        if (wordsPerDayChanged)
        {
            var st = _store.GetActiveState();
            bool hasProgress = st.TodayReadIds.Count > 0 || st.QuizPassedIds.Count > 0 || st.PendingIgnoreIds.Count > 0;
            if (hasProgress)
            {
                bool confirmed = AppModal.Confirm(this,
                    "ยืนยันการเปลี่ยนจำนวนคำต่อวัน",
                    "การเปลี่ยนจำนวนคำต่อวันจะล้างสถานะของชุดปัจจุบันและสุ่มคำศัพท์ชุดใหม่ ยืนยันหรือไม่?");
                if (!confirmed) return;
            }
        }

        var next = new AppSettings
        {
            IntervalMinutes = mins,
            WordsPerDay = wordsPerDay,
            AutoSpeak = AutoSpeakCheck.IsChecked == true,
            SpeechRate = int.TryParse((SpeechRateCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int r) ? r : -2,
            WindowPosition = (PositionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "CenterScreen",
            FontScale = (FontScaleCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Large",
            Topmost = TopmostCheck.IsChecked == true,
            RemindUntilQuizDone = RemindQuizCheck.IsChecked == true
        };

        _store.SaveSettings(next);
        _store.SetStartupShortcut(StartupCheck.IsChecked == true);
        _app.UpdateTimerInterval(mins);

        if (wordsPerDayChanged)
            _store.StartNewDailyBatch();

        Close();
        _app.RefreshMainPopup(selectFirstUnread: wordsPerDayChanged, applySettings: true);
    }
}
