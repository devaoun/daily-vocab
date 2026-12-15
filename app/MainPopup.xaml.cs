using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace DailyVocab;

public partial class MainPopup : Window
{
    private readonly DataStore _store;
    private readonly App _app;
    private readonly List<VocabItem> _todayWords = [];
    private int _currentIndex;
    private bool _isUpdatingUi;
    private double _exEnFontSize = 18;
    private double _exThFontSize = 16;
    private string _popoverWord = "";
    private string _lastPosition = "";

    private static MediaBrush Hex(string hex) => new SolidBrush((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    public MainPopup(DataStore store, App app)
    {
        InitializeComponent();
        _store = store;
        _app = app;

        var settings = _store.GetSettings();
        _lastPosition = settings.WindowPosition;
        ApplySettingsToUi(settings);
        LoadTodayWords(selectFirstUnread: true);

        Loaded += (_, _) =>
        {
            ApplyPosition(settings.WindowPosition);
            SyncUpdatePill();
            Updater.UpdateAvailableChanged += OnUpdateAvailableChanged;
            if (settings.AutoSpeak && _todayWords.Count > 0)
                _app.Speak(_todayWords[_currentIndex].Word);
        };
        Closed += (_, _) => Updater.UpdateAvailableChanged -= OnUpdateAvailableChanged;

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };

        RenderCurrentWord();
    }

    private void ApplySettingsToUi(AppSettings settings)
    {
        double scale = settings.FontScale switch { "Normal" => 0.85, "ExtraLarge" => 1.2, _ => 1.0 };

        Width = Math.Round(620 * scale);
        Height = Math.Round(708 * scale);
        MeaningRow.Height = new GridLength(Math.Round(124 * scale));
        WordText.FontSize = Math.Round(42 * scale);
        ReadingThText.FontSize = Math.Round(18 * scale);
        PhoneticText.FontSize = Math.Round(16 * scale);
        PosText.FontSize = Math.Round(16 * scale);
        MeaningLabel.FontSize = Math.Round(13 * scale);
        ExampleLabel.FontSize = Math.Round(13 * scale);
        MeaningText.FontSize = Math.Round(22 * scale);
        _exEnFontSize = Math.Round(18 * scale);
        _exThFontSize = Math.Round(16 * scale);
        ExampleEnText.FontSize = _exEnFontSize;
        ExampleThText.FontSize = _exThFontSize;
        double ctrlSize = Math.Round(16 * scale);
        ReadCheckBox.FontSize = ctrlSize;
        ReadCheckLabel.FontSize = ctrlSize;
        IgnoreCheckBox.FontSize = Math.Round(15 * scale);
        IgnoreCheckLabel.FontSize = Math.Round(15 * scale);
        SpeakBtn.FontSize = ctrlSize;
        PrevBtn.FontSize = ctrlSize;
        NextBtn.FontSize = ctrlSize;
        CloseBtn.FontSize = ctrlSize;
        NewBatchBtn.FontSize = ctrlSize;
        StartQuizBtn.FontSize = ctrlSize;
        SummaryCloseBtn.FontSize = ctrlSize;
        SummaryHeaderText.FontSize = Math.Round(22 * scale);
        Topmost = settings.Topmost;
    }

    private void LoadTodayWords(bool selectFirstUnread)
    {
        var st = _store.GetActiveState();
        _todayWords.Clear();
        foreach (int id in st.TodayWordIds)
        {
            if (_store.VocabById.TryGetValue(id, out var item)) _todayWords.Add(item);
        }
        if (_todayWords.Count == 0 && _store.VocabList.Count > 0)
            _todayWords.Add(_store.VocabList[0]);

        if (selectFirstUnread)
        {
            _currentIndex = 0;
            for (int i = 0; i < _todayWords.Count; i++)
            {
                if (!st.TodayReadIds.Contains(_todayWords[i].Id))
                {
                    _currentIndex = i;
                    break;
                }
            }
        }
        else if (_currentIndex >= _todayWords.Count)
        {
            _currentIndex = Math.Max(0, _todayWords.Count - 1);
        }
    }

    public void RefreshFromStore(bool selectFirstUnread = false, bool applySettings = true)
    {
        if (applySettings)
        {
            var settings = _store.GetSettings();
            ApplySettingsToUi(settings);
            if (settings.WindowPosition != _lastPosition)
            {
                _lastPosition = settings.WindowPosition;
                ApplyPosition(settings.WindowPosition);
            }
        }

        LoadTodayWords(selectFirstUnread);
        WordPopoverOverlay.Visibility = Visibility.Collapsed;
        RenderCurrentWord();

        if (selectFirstUnread)
            SwitchTab(false);
        else if (SummaryPanel.Visibility == Visibility.Visible)
            PopulateSummary();
    }

    private void ApplyPosition(string position)
    {
        var workArea = SystemParameters.WorkArea;
        const double margin = 16;
        WindowStartupLocation = WindowStartupLocation.Manual;
        switch (position)
        {
            case "BottomRight":
                Left = workArea.Right - ActualWidth - margin;
                Top = workArea.Bottom - ActualHeight - margin;
                break;
            case "TopRight":
                Left = workArea.Right - ActualWidth - margin;
                Top = workArea.Top + margin;
                break;
            default:
                Left = workArea.Left + (workArea.Width - ActualWidth) / 2;
                Top = workArea.Top + (workArea.Height - ActualHeight) / 2;
                break;
        }
    }

    private void UpdateBadge(bool isRead)
    {
        if (isRead)
        {
            StatusBadge.Background = Hex("#064E3B");
            StatusText.Foreground = Hex("#6EE7B7");
            StatusText.Text = "อ่านแล้ว ✓";
        }
        else
        {
            StatusBadge.Background = Hex("#78350F");
            StatusText.Foreground = Hex("#FDE68A");
            StatusText.Text = "ยังไม่อ่าน";
        }
    }

    private void UpdateSummaryTabTitle()
    {
        var st = _store.GetActiveState();
        var s = _store.GetSettings();
        TabSummaryText.Text = $"สรุปวันนี้ ({st.TodayReadIds.Count} / {s.WordsPerDay})";
    }

    private void BuildInteractiveExample(TextBlock tb, string fullText, string targetWord)
    {
        tb.Inlines.Clear();
        if (string.IsNullOrEmpty(fullText)) return;

        var wordMatches = Regex.Matches(fullText, @"[A-Za-z]+(?:['’-][A-Za-z]+)*");
        if (wordMatches.Count == 0)
        {
            tb.Inlines.Add(new Run(fullText));
            return;
        }

        string targetPattern = string.IsNullOrWhiteSpace(targetWord)
            ? ""
            : $@"^(?:{Regex.Escape(targetWord.Trim())})(?:s|es|ed|ing)?$";

        var targetBrush = Hex("#38BDF8");
        var defaultBrush = Hex("#E2E8F0");
        var hoverBrush = Hex("#FDE68A");

        int pos = 0;
        foreach (Match m in wordMatches)
        {
            if (m.Index > pos) tb.Inlines.Add(new Run(fullText[pos..m.Index]));

            string wordText = m.Value;
            bool isTarget = !string.IsNullOrEmpty(targetPattern) && Regex.IsMatch(wordText, targetPattern, RegexOptions.IgnoreCase);

            var run = new Run(wordText)
            {
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = isTarget ? targetBrush : defaultBrush,
                FontWeight = isTarget ? FontWeights.Bold : FontWeights.Normal,
                TextDecorations = isTarget ? TextDecorations.Underline : null
            };

            run.MouseEnter += (_, _) =>
            {
                if (!isTarget)
                {
                    run.Foreground = hoverBrush;
                    run.TextDecorations = TextDecorations.Underline;
                }
            };
            run.MouseLeave += (_, _) =>
            {
                if (!isTarget)
                {
                    run.Foreground = defaultBrush;
                    run.TextDecorations = null;
                }
            };
            run.MouseLeftButtonUp += (_, e) =>
            {
                ShowWordPopover(wordText);
                e.Handled = true;
            };

            tb.Inlines.Add(run);
            pos = m.Index + m.Length;
        }
        if (pos < fullText.Length) tb.Inlines.Add(new Run(fullText[pos..]));
    }

    private void ShowWordPopover(string rawWord)
    {
        _popoverWord = rawWord.Trim('\'', '’', '-', '"');
        if (string.IsNullOrWhiteSpace(_popoverWord)) return;

        var local = _store.LookupWordLocal(_popoverWord);
        if (local is not null)
        {
            PopoverWordText.Text = _popoverWord;
            PopoverReadingText.Text = string.IsNullOrWhiteSpace(local.ReadingTh) ? "" : $"({local.ReadingTh})";
            PopoverMeaningText.Text = local.MeaningTh;
            WordPopoverOverlay.Visibility = Visibility.Visible;
            return;
        }

        string requestedWord = _popoverWord;
        PopoverWordText.Text = requestedWord;
        PopoverReadingText.Text = "";
        PopoverMeaningText.Text = "กำลังแปลคำศัพท์...";
        WordPopoverOverlay.Visibility = Visibility.Visible;

        _ = Task.Run(async () =>
        {
            var th = await _store.TranslateSingleWordAsync(requestedWord);
            Dispatcher.Invoke(() =>
            {
                if (_popoverWord.Equals(requestedWord, StringComparison.OrdinalIgnoreCase) &&
                    WordPopoverOverlay.Visibility == Visibility.Visible)
                {
                    PopoverMeaningText.Text = string.IsNullOrWhiteSpace(th) ? "ไม่พบคำแปล" : th;
                }
            });
        });
    }

    private void WordPopoverBackdrop_Click(object sender, MouseButtonEventArgs e) => WordPopoverOverlay.Visibility = Visibility.Collapsed;
    private void WordPopoverCard_Click(object sender, MouseButtonEventArgs e) => e.Handled = true;
    private void CloseWordPopover_Click(object sender, RoutedEventArgs e) => WordPopoverOverlay.Visibility = Visibility.Collapsed;
    private void PopoverSpeak_Click(object sender, RoutedEventArgs e) => _app.Speak(_popoverWord);

    private void RenderCurrentWord()
    {
        var w = _todayWords[_currentIndex];
        var st = _store.GetActiveState();
        bool isWordRead = st.TodayReadIds.Contains(w.Id);

        _isUpdatingUi = true;
        WordPopoverOverlay.Visibility = Visibility.Collapsed;
        WordText.Text = w.Word;
        ReadingThText.Text = w.ReadingTh;
        PhoneticText.Text = string.IsNullOrWhiteSpace(w.Phonetic) ? "" : $"  ({w.Phonetic})";
        PosText.Text = w.Pos;
        MeaningText.Text = w.MeaningTh;
        BuildInteractiveExample(ExampleEnText, w.Example, w.Word);
        bool needsTranslate = string.IsNullOrWhiteSpace(w.ExampleTh) || w.ExampleTh.StartsWith("ความหมายอังกฤษ:");
        if (needsTranslate)
        {
            ExampleThText.Visibility = Visibility.Collapsed;
            ExampleSkeleton.Visibility = Visibility.Visible;
        }
        else
        {
            ExampleSkeleton.Visibility = Visibility.Collapsed;
            ExampleThText.Visibility = Visibility.Visible;
            ExampleThText.Text = w.ExampleTh;
        }

        IndexText.Text = $"{_currentIndex + 1} / {_todayWords.Count}";
        ReadCheckBox.IsChecked = isWordRead;
        IgnoreCheckBox.IsChecked = st.PendingIgnoreIds.Contains(w.Id) || st.IgnoredIds.Contains(w.Id);
        UpdateBadge(isWordRead);
        UpdateSummaryTabTitle();
        _isUpdatingUi = false;

        // Non-blocking background translation if this word hasn't been translated yet
        if (needsTranslate)
        {
            int renderedWordId = w.Id;
            _ = Task.Run(async () =>
            {
                var th = await _store.TranslateExampleAsync(w);
                Dispatcher.Invoke(() =>
                {
                    if (_todayWords[_currentIndex].Id == renderedWordId)
                    {
                        if (!string.IsNullOrWhiteSpace(th))
                            ExampleThText.Text = th;
                        else
                            ExampleThText.Text = w.ExampleTh;
                        ExampleSkeleton.Visibility = Visibility.Collapsed;
                        ExampleThText.Visibility = Visibility.Visible;
                    }
                });
            });
        }
    }

    private void SwitchTab(bool showSummary)
    {
        if (showSummary)
        {
            VocabPanel.Visibility = Visibility.Collapsed;
            SummaryPanel.Visibility = Visibility.Visible;
            TabVocabBtn.Background = Hex("#0F172A");
            TabVocabBtn.Foreground = Hex("#94A3B8");
            TabSummaryBtn.Background = Hex("#0284C7");
            TabSummaryBtn.Foreground = Hex("#FFFFFF");
            PopulateSummary();
        }
        else
        {
            SummaryPanel.Visibility = Visibility.Collapsed;
            VocabPanel.Visibility = Visibility.Visible;
            TabVocabBtn.Background = Hex("#0284C7");
            TabVocabBtn.Foreground = Hex("#FFFFFF");
            TabSummaryBtn.Background = Hex("#0F172A");
            TabSummaryBtn.Foreground = Hex("#94A3B8");
        }
    }

    private void PopulateSummary()
    {
        SummaryListPanel.Children.Clear();
        var st = _store.GetActiveState();
        int totalBatch = st.TodayWordIds.Count;
        SummaryHeaderText.Text = $"คำศัพท์ที่อ่านแล้ววันนี้ ({st.TodayReadIds.Count} / {totalBatch} คำ)";
        int totalVocab = _store.VocabList.Count;
        int doneTotal = st.ReadIds.Union(st.IgnoredIds).Count();
        double pct = totalVocab > 0 ? (double)doneTotal / totalVocab * 100.0 : 0;
        TotalProgressText.Text = $"สะสม {doneTotal:N0} / {totalVocab:N0} คำ ({pct:0.0}%)";
        TotalProgressText.ToolTip = $"อ่านแล้ว {st.ReadIds.Count:N0} คำ • ซ่อนถาวร {st.IgnoredIds.Count:N0} คำ";

        if (DataStore.TestBatchCompleted(st))
        {
            QuizStatusBanner.Background = Hex("#064E3B");
            QuizStatusText.Foreground = Hex("#6EE7B7");
            QuizStatusText.Text = $"อ่านครบ {totalBatch}/{totalBatch} และสอบผ่านครบทุกคำแล้ว — กด 'เริ่มชุดใหม่' ได้เลย";
            NewBatchBtn.Background = Hex("#059669");
            NewBatchBtn.Foreground = Hex("#FFFFFF");
        }
        else
        {
            int passedToday = st.TodayWordIds.Count(id => st.QuizPassedIds.Contains(id));
            QuizStatusBanner.Background = Hex("#0F172A");
            QuizStatusText.Foreground = Hex("#FDE68A");
            QuizStatusText.Text = $"อ่านแล้ว {st.TodayReadIds.Count}/{totalBatch} คำ  •  สอบผ่าน {passedToday}/{totalBatch} คำ";
            NewBatchBtn.Background = Hex("#334155");
            NewBatchBtn.Foreground = Hex("#94A3B8");
        }

        if (st.TodayReadIds.Count == 0)
        {
            SummaryListPanel.Children.Add(new TextBlock
            {
                Text = "ยังไม่ได้กดอ่านคำศัพท์ในวันนี้เลยครับ",
                Foreground = Hex("#64748B"),
                FontSize = _exEnFontSize,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                Margin = new Thickness(0, 12, 0, 12)
            });
            return;
        }

        foreach (int rid in st.TodayReadIds)
        {
            if (!_store.VocabById.TryGetValue(rid, out var rw)) continue;
            var card = new Border
            {
                Background = Hex("#0F172A"),
                BorderBrush = Hex("#1E293B"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = System.Windows.Input.Cursors.Hand,
                Tag = rw.Id
            };
            card.MouseEnter += (_, _) => { card.Background = Hex("#273549"); card.BorderBrush = Hex("#38BDF8"); };
            card.MouseLeave += (_, _) => { card.Background = Hex("#0F172A"); card.BorderBrush = Hex("#1E293B"); };
            card.MouseLeftButtonUp += (_, e) =>
            {
                for (int i = 0; i < _todayWords.Count; i++)
                {
                    if (_todayWords[i].Id == rw.Id) { _currentIndex = i; break; }
                }
                RenderCurrentWord();
                SwitchTab(false);
                e.Handled = true;
            };

            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = $"{rw.Word}  ({rw.ReadingTh})",
                Foreground = Hex("#F8FAFC"),
                FontSize = _exEnFontSize,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI")
            });
            sp.Children.Add(new TextBlock
            {
                Text = rw.MeaningTh,
                Foreground = Hex("#94A3B8"),
                FontSize = _exThFontSize,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                TextWrapping = TextWrapping.Wrap
            });
            card.Child = sp;
            SummaryListPanel.Children.Add(card);
        }
    }

    private void ReadCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        bool isRead = ReadCheckBox.IsChecked == true;
        _store.SetWordReadStatus(_todayWords[_currentIndex].Id, isRead);
        UpdateBadge(isRead);
        UpdateSummaryTabTitle();
    }

    private void PrevBtn_Click(object sender, RoutedEventArgs e)
    {
        _currentIndex = (_currentIndex - 1 + _todayWords.Count) % _todayWords.Count;
        RenderCurrentWord();
    }

    private void NextBtn_Click(object sender, RoutedEventArgs e)
    {
        _currentIndex = (_currentIndex + 1) % _todayWords.Count;
        RenderCurrentWord();
    }

    private void IgnoreCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _todayWords.Count == 0) return;
        bool pending = IgnoreCheckBox.IsChecked == true;
        _store.SetWordPendingIgnore(_todayWords[_currentIndex].Id, pending);
    }

    private void SpeakBtn_Click(object sender, RoutedEventArgs e) => _app.Speak(_todayWords[_currentIndex].Word);
    private void OnUpdateAvailableChanged() => Dispatcher.BeginInvoke(SyncUpdatePill);

    private void SyncUpdatePill()
    {
        var info = Updater.AvailableUpdate;
        if (info is not null)
        {
            UpdatePillText.Text = $"อัปเดต v{info.Version} →";
            UpdatePillBtn.Visibility = Visibility.Visible;
        }
        else
        {
            UpdatePillBtn.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdatePillBtn_Click(object sender, RoutedEventArgs e)
    {
        var info = Updater.AvailableUpdate;
        if (info is null) return;
        var win = new UpdateWindow(info) { Owner = this };
        win.ShowDialog();
    }

    private void SettingsBtn_Click(object sender, RoutedEventArgs e) => _app.ShowSettings();
    private void TabVocab_Click(object sender, RoutedEventArgs e) => SwitchTab(false);
    private void TabSummary_Click(object sender, RoutedEventArgs e) => SwitchTab(true);

    private void StartQuizBtn_Click(object sender, RoutedEventArgs e)
    {
        LaunchTodayQuiz();
        if (SummaryPanel.Visibility == Visibility.Visible) PopulateSummary();
    }

    private void NewBatchBtn_Click(object sender, RoutedEventArgs e)
    {
        var st = _store.GetActiveState();
        if (!DataStore.TestBatchCompleted(st))
        {
            AppModal.ShowInfo(this,
                "ยังไม่สามารถเริ่มชุดใหม่ได้",
                "ต้องอ่านคำศัพท์ให้ครบทุกคำในชุดนี้ และทำแบบทดสอบให้ผ่านครบทุกคำก่อน จึงจะเริ่มชุดใหม่ได้ครับ");
            return;
        }
        _store.StartNewDailyBatch();
        RefreshFromStore(selectFirstUnread: true, applySettings: false);
    }

    private void LaunchTodayQuiz()
    {
        var st = _store.GetActiveState();
        var words = st.TodayReadIds
            .Where(id => _store.VocabById.ContainsKey(id))
            .Select(id => _store.VocabById[id])
            .ToList();
        _app.ShowQuiz(words);
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
