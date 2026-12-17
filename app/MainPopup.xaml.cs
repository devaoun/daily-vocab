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
    private string _filterMode = "all";
    private bool _isPromptingQuiz;
    private bool _isUseDialog;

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
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
            {
                var st = _store.GetActiveState();
                _isUseDialog = st.IsRead && !st.BatchQuizDone;
            }
        };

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
        _isUseDialog = st.IsRead && !st.BatchQuizDone;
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

        if (selectFirstUnread) _filterMode = "all";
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

    private bool WordMatchesFilter(AppState st, int wordId) => _filterMode switch
    {
        "unread" => !st.TodayReadIds.Contains(wordId),
        "read" => st.TodayReadIds.Contains(wordId),
        _ => true
    };

    private List<VocabItem> GetFilteredWords(AppState st) =>
        _todayWords.Where(w => WordMatchesFilter(st, w.Id)).ToList();

    private void UpdateFilterBar(AppState st)
    {
        int total = _todayWords.Count;
        int readCount = _todayWords.Count(w => st.TodayReadIds.Contains(w.Id));
        int unreadCount = total - readCount;

        FilterAllBtn.Content = $"ทั้งหมด ({total})";
        FilterUnreadBtn.Content = $"ยังไม่อ่าน ({unreadCount})";
        FilterReadBtn.Content = $"อ่านแล้ว ({readCount})";

        SetFilterBtnStyle(FilterAllBtn, _filterMode == "all");
        SetFilterBtnStyle(FilterUnreadBtn, _filterMode == "unread");
        SetFilterBtnStyle(FilterReadBtn, _filterMode == "read");
    }

    private void SetFilterBtnStyle(System.Windows.Controls.Button btn, bool active)
    {
        btn.Background = Hex(active ? "#0284C7" : "#0F172A");
        btn.Foreground = Hex(active ? "#FFFFFF" : "#94A3B8");
    }

    private void ApplyFilter(string mode)
    {
        _filterMode = mode;
        var st = _store.GetActiveState();
        var filtered = GetFilteredWords(st);
        if (filtered.Count > 0 && !WordMatchesFilter(st, _todayWords[_currentIndex].Id))
        {
            int firstIdx = _todayWords.FindIndex(w => w.Id == filtered[0].Id);
            if (firstIdx >= 0) _currentIndex = firstIdx;
        }
        RenderCurrentWord();
    }

    private void FilterAll_Click(object sender, RoutedEventArgs e) => ApplyFilter("all");
    private void FilterUnread_Click(object sender, RoutedEventArgs e) => ApplyFilter("unread");
    private void FilterRead_Click(object sender, RoutedEventArgs e) => ApplyFilter("read");

    private void RenderCurrentWord()
    {
        var st = _store.GetActiveState();
        UpdateFilterBar(st);
        var filtered = GetFilteredWords(st);

        if (filtered.Count == 0 && !WordMatchesFilter(st, _todayWords[_currentIndex].Id))
        {
            WordHeaderPanel.Visibility = Visibility.Collapsed;
            MeaningCard.Visibility = Visibility.Collapsed;
            ExampleCard.Visibility = Visibility.Collapsed;
            WordControlsRow.Visibility = Visibility.Collapsed;
            EmptyFilterPanel.Visibility = Visibility.Visible;
            EmptyFilterText.Text = _filterMode == "unread"
                ? "อ่านครบทุกคำในชุดนี้แล้วครับ"
                : "ยังไม่มีคำศัพท์ที่อ่านแล้วในชุดนี้";
            IndexText.Text = "0 / 0";
            PrevBtn.IsEnabled = false;
            NextBtn.IsEnabled = false;
            PrevBtn.Opacity = 0.45;
            NextBtn.Opacity = 0.45;
            UpdateSummaryTabTitle();
            UpdateVocabQuizButton(st);
            return;
        }

        EmptyFilterPanel.Visibility = Visibility.Collapsed;
        WordHeaderPanel.Visibility = Visibility.Visible;
        MeaningCard.Visibility = Visibility.Visible;
        ExampleCard.Visibility = Visibility.Visible;
        WordControlsRow.Visibility = Visibility.Visible;
        bool canNav = filtered.Count > 1 || (filtered.Count == 1 && !WordMatchesFilter(st, _todayWords[_currentIndex].Id));
        PrevBtn.IsEnabled = canNav;
        NextBtn.IsEnabled = canNav;
        PrevBtn.Opacity = canNav ? 1.0 : 0.45;
        NextBtn.Opacity = canNav ? 1.0 : 0.45;

        var w = _todayWords[_currentIndex];
        bool isWordRead = st.TodayReadIds.Contains(w.Id);

        _isUpdatingUi = true;
        WordPopoverOverlay.Visibility = Visibility.Collapsed;
        WordText.Text = w.Word;
        ReadingThText.Text = w.ReadingTh;
        PhoneticText.Text = string.IsNullOrWhiteSpace(w.Phonetic) ? "" : $"  ({w.Phonetic})";
        PosText.Text = w.Pos;
        MeaningText.Text = w.MeaningTh;
        SpeakExampleBtn.Visibility = string.IsNullOrWhiteSpace(w.Example) ? Visibility.Collapsed : Visibility.Visible;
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

        int filteredPos = filtered.FindIndex(item => item.Id == w.Id);
        IndexText.Text = filteredPos >= 0
            ? $"{filteredPos + 1} / {filtered.Count}"
            : $"{_currentIndex + 1} / {_todayWords.Count}";
        ReadCheckBox.IsChecked = isWordRead;
        IgnoreCheckBox.IsChecked = st.PendingIgnoreIds.Contains(w.Id) || st.IgnoredIds.Contains(w.Id);
        UpdateBadge(isWordRead);
        UpdateSummaryTabTitle();
        UpdateVocabQuizButton(st);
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
        int ignoredCount = st.IgnoredIds.Count;
        int readOnlyCount = st.ReadIds.Count(id => !st.IgnoredIds.Contains(id));
        int doneTotal = readOnlyCount + ignoredCount;
        double pct = totalVocab > 0 ? (double)doneTotal / totalVocab * 100.0 : 0;
        TotalProgressText.Text = $"สะสม {doneTotal:N0} / {totalVocab:N0} คำ ({pct:0.0}%)";
        TotalProgressText.ToolTip = $"ผ่านแล้ว {readOnlyCount:N0} คำ • ซ่อนถาวร {ignoredCount:N0} คำ (รวม {doneTotal:N0} คำ)";

        if (DataStore.TestBatchCompleted(st))
        {
            QuizStatusBanner.Background = Hex("#064E3B");
            QuizStatusText.Foreground = Hex("#6EE7B7");
            QuizStatusText.Text = $"อ่านครบ {totalBatch}/{totalBatch} และทำแบบทดสอบครบแล้ว — กด 'เริ่มชุดใหม่' ได้เลย";
            StartQuizBtn.Visibility = Visibility.Visible;
            StartQuizBtn.Background = Hex("#334155");
            StartQuizBtn.Foreground = Hex("#F8FAFC");
            NewBatchBtn.Visibility = Visibility.Visible;
            NewBatchBtn.Background = Hex("#059669");
            NewBatchBtn.Foreground = Hex("#FFFFFF");
        }
        else if (st.TodayReadIds.Count >= totalBatch && totalBatch > 0)
        {
            QuizStatusBanner.Background = Hex("#0F172A");
            QuizStatusText.Foreground = Hex("#FDE68A");
            QuizStatusText.Text = $"อ่านครบ {totalBatch}/{totalBatch} คำแล้ว — กด 'ทำแบบทดสอบ' เพื่อจบชุดนี้";
            StartQuizBtn.Visibility = Visibility.Visible;
            StartQuizBtn.Background = Hex("#059669");
            StartQuizBtn.Foreground = Hex("#FFFFFF");
            NewBatchBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            QuizStatusBanner.Background = Hex("#0F172A");
            QuizStatusText.Foreground = Hex("#FDE68A");
            QuizStatusText.Text = $"อ่านแล้ว {st.TodayReadIds.Count}/{totalBatch} คำ  •  อ่านครบทุกคำแล้วกดทำแบบทดสอบ";
            StartQuizBtn.Visibility = Visibility.Collapsed;
            NewBatchBtn.Visibility = Visibility.Collapsed;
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
            bool isMissed = st.QuizMissedIds.Contains(rw.Id);
            string baseBg = isMissed ? "#2D1116" : "#0F172A";
            string baseBorder = isMissed ? "#7F1D1D" : "#1E293B";
            string hoverBg = isMissed ? "#3F161D" : "#273549";
            string hoverBorder = isMissed ? "#EF4444" : "#38BDF8";

            var card = new Border
            {
                Background = Hex(baseBg),
                BorderBrush = Hex(baseBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = System.Windows.Input.Cursors.Hand,
                Tag = rw.Id
            };
            card.MouseEnter += (_, _) => { card.Background = Hex(hoverBg); card.BorderBrush = Hex(hoverBorder); };
            card.MouseLeave += (_, _) => { card.Background = Hex(baseBg); card.BorderBrush = Hex(baseBorder); };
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

    private bool SyncWordsIfStale(AppState st)
    {
        if (_todayWords.Count == st.TodayWordIds.Count &&
            _todayWords.Select(w => w.Id).SequenceEqual(st.TodayWordIds))
            return false;
        LoadTodayWords(selectFirstUnread: true);
        return true;
    }

    private void ReadCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        var curSt = _store.GetActiveState();
        if (SyncWordsIfStale(curSt)) return;
        bool isRead = ReadCheckBox.IsChecked == true;
        var st = _store.SetWordReadStatus(_todayWords[_currentIndex].Id, isRead);
        _isUseDialog = st.IsRead && !st.BatchQuizDone;
        UpdateBadge(isRead);
        UpdateSummaryTabTitle();
        UpdateVocabQuizButton(st);
        UpdateFilterBar(st);
    }

    public void PromptQuizNow()
    {
        if (_isPromptingQuiz) return;
        var st = _store.GetActiveState();
        if (!st.IsRead || st.BatchQuizDone || st.TodayWordIds.Count == 0) return;

        _isPromptingQuiz = true;
        try
        {
            var settings = _store.GetSettings();
            var (startNow, remindQuiz) = AppModal.ConfirmWithOption(
                this,
                "อ่านครบทุกคำแล้ว",
                $"คุณอ่านคำศัพท์ครบทั้ง {st.TodayWordIds.Count} คำแล้ว พร้อมทำแบบทดสอบเลยไหม?\n(คำศัพท์จะถูกบันทึกสะสมเมื่อทำแบบทดสอบเสร็จ)",
                "แจ้งเตือนซ้ำเมื่ออ่านครบแล้วแต่ยังไม่ทำแบบทดสอบ",
                settings.RemindUntilQuizDone,
                "ทำแบบทดสอบ",
                "ไว้ทีหลัง");
            if (remindQuiz != settings.RemindUntilQuizDone)
            {
                settings.RemindUntilQuizDone = remindQuiz;
                _store.SaveSettings(settings);
            }
            if (startNow)
            {
                _isUseDialog = false;
                LaunchTodayQuiz();
            }
            else
            {
                _isUseDialog = false;
            }
        }
        finally
        {
            _isPromptingQuiz = false;
        }
    }

    private void UpdateVocabQuizButton(AppState st)
    {
        bool allRead = st.TodayWordIds.Count > 0 && st.TodayWordIds.All(id => st.TodayReadIds.Contains(id));
        bool done = DataStore.TestBatchCompleted(st);
        VocabStartQuizBtn.Visibility = (allRead && !done) ? Visibility.Visible : Visibility.Collapsed;
        VocabNewBatchBtn.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StepFiltered(int delta)
    {
        var st = _store.GetActiveState();
        var filtered = GetFilteredWords(st);
        if (filtered.Count == 0)
        {
            RenderCurrentWord();
            return;
        }
        int curId = _todayWords[_currentIndex].Id;
        int pos = filtered.FindIndex(w => w.Id == curId);
        if (delta > 0 && _isUseDialog && st.IsRead && !st.BatchQuizDone && st.TodayWordIds.Count > 0)
        {
            PromptQuizNow();
            return;
        }
        int nextPos = pos >= 0
            ? (pos + delta + filtered.Count) % filtered.Count
            : (delta > 0 ? 0 : filtered.Count - 1);
        int nextIdx = _todayWords.FindIndex(w => w.Id == filtered[nextPos].Id);
        if (nextIdx >= 0) _currentIndex = nextIdx;
        RenderCurrentWord();
    }

    private void PrevBtn_Click(object sender, RoutedEventArgs e) => StepFiltered(-1);
    private void NextBtn_Click(object sender, RoutedEventArgs e) => StepFiltered(1);

    private void IgnoreCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi || _todayWords.Count == 0) return;
        bool pending = IgnoreCheckBox.IsChecked == true;
        _store.SetWordPendingIgnore(_todayWords[_currentIndex].Id, pending);
    }

    private void SpeakBtn_Click(object sender, RoutedEventArgs e) => _app.Speak(_todayWords[_currentIndex].Word);
    private void SpeakExampleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_todayWords.Count > 0 && !string.IsNullOrWhiteSpace(_todayWords[_currentIndex].Example))
            _app.Speak(_todayWords[_currentIndex].Example);
    }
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
                "ต้องอ่านคำศัพท์ให้ครบทุกคำในชุดนี้ และทำแบบทดสอบให้เสร็จก่อน จึงจะเริ่มชุดใหม่ได้ครับ");
            return;
        }
        _store.StartNewDailyBatch();
        RefreshFromStore(selectFirstUnread: true, applySettings: false);
    }

    private void LaunchTodayQuiz()
    {
        var st = _store.GetActiveState();
        if (SyncWordsIfStale(st)) return;
        var words = st.TodayReadIds
            .Where(id => _store.VocabById.ContainsKey(id))
            .Select(id => _store.VocabById[id])
            .ToList();
        _app.ShowQuiz(words);
        var updated = _store.GetActiveState();
        UpdateVocabQuizButton(updated);
        if (SummaryPanel.Visibility == Visibility.Visible)
            PopulateSummary();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
