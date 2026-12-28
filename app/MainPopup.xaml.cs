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
    private readonly HoverWordTooltip _hoverTip = new();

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
        Closed += (_, _) =>
        {
            _hoverTip.Hide();
            Updater.UpdateAvailableChanged -= OnUpdateAvailableChanged;
        };
        Deactivated += (_, _) => _hoverTip.Hide();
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
        MeaningRow.Height = new GridLength(Math.Round(134 * scale));
        WordText.FontSize = Math.Round(42 * scale);
        ReadingThText.FontSize = Math.Round(18 * scale);
        PhoneticText.FontSize = Math.Round(16 * scale);
        PosText.FontSize = Math.Round(16 * scale);
        LevelText.FontSize = Math.Round(11.5 * scale);
        MeaningLabel.FontSize = Math.Round(13 * scale);
        ExampleLabel.FontSize = Math.Round(13 * scale);
        MeaningText.FontSize = Math.Round(22 * scale);
        MeaningText.LineHeight = Math.Round(34 * scale);
        _exEnFontSize = Math.Round(18 * scale);
        _exThFontSize = Math.Round(16 * scale);
        ExampleEnText.FontSize = _exEnFontSize;
        ExampleThText.FontSize = _exThFontSize;
        ExampleThText.LineHeight = Math.Round(26 * scale);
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
        SwitchTab(SummaryPanel.Visibility == Visibility.Visible);
        UpdateFilterBar(_store.GetActiveState());
        ApplyThemeStyle();
    }

    private void ApplyThemeStyle() =>
        DataStore.ApplyStyleToSurface(RootBorder, MainContentGrid, ThemeOrnamentLayer, [MeaningCard, ExampleCard]);

    private void LoadTodayWords(bool selectFirstUnread)
    {
        var st = _store.GetActiveState();
        _isUseDialog = st.IsRead && !st.BatchQuizDone;
        _todayWords.Clear();
        foreach (int id in st.TodayWordIds)
        {
            if (_store.VocabById.TryGetValue(id, out var item)) _todayWords.Add(item);
        }
        if (_todayWords.Count == 0)
        {
            var pool = _store.GetActiveVocabPool();
            if (pool.Count > 0) _todayWords.Add(pool[0]);
        }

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
        var t = DataStore.CurrentTheme;
        if (isRead)
        {
            StatusBadge.Background = Hex(t.SuccessBg);
            StatusText.Foreground = Hex(t.SuccessFg);
            StatusText.Text = "อ่านแล้ว ✓";
        }
        else
        {
            StatusBadge.Background = Hex(t.WarnBg);
            StatusText.Foreground = Hex(t.WarnFg);
            StatusText.Text = "ยังไม่อ่าน";
        }
    }

    private void UpdateSummaryTabTitle()
    {
        var st = _store.GetActiveState();
        int totalBatch = st.TodayWordIds.Count > 0 ? st.TodayWordIds.Count : _store.GetSettings().WordsPerDay;
        TabSummaryText.Text = $"สรุปวันนี้ ({st.TodayReadIds.Count} / {totalBatch})";
    }

    public static void BuildInteractiveExample(
        TextBlock tb,
        string fullText,
        string targetWord,
        Action<string> onWordClick,
        Action<string>? onWordHover = null,
        Action? onWordLeave = null)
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

        var res = System.Windows.Application.Current?.Resources;
        var targetBrush = res?["ThemeAccentBrush"] as MediaBrush ?? Hex("#38BDF8");
        var defaultBrush = res?["ThemeTextBrush"] as MediaBrush ?? Hex("#E2E8F0");
        var hoverBrush = res?["ThemeHighlightBrush"] as MediaBrush ?? Hex("#FDE68A");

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
                FontWeight = isTarget ? FontWeights.Bold : FontWeights.Normal
            };

            run.MouseEnter += (_, _) =>
            {
                if (!isTarget)
                {
                    run.Foreground = hoverBrush;
                    run.TextDecorations = TextDecorations.Underline;
                }
                onWordHover?.Invoke(wordText);
            };
            run.MouseLeave += (_, _) =>
            {
                if (!isTarget)
                {
                    run.Foreground = defaultBrush;
                    run.TextDecorations = null;
                }
                onWordLeave?.Invoke();
            };
            run.MouseLeftButtonUp += (_, e) =>
            {
                onWordClick(wordText);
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
            DataStore.ApplyLevelBadge(PopoverLevelBadge, PopoverLevelText, local.Level,
                _store.GetSettings().ShowLevelBadge, _store.GetLevelCount(local.Level));
            PopoverReadingText.Text = string.IsNullOrWhiteSpace(local.ReadingTh) ? "" : $"({local.ReadingTh})";
            PopoverMeaningText.Text = local.MeaningTh;
            WordPopoverOverlay.Visibility = Visibility.Visible;
            return;
        }

        string requestedWord = _popoverWord;
        PopoverWordText.Text = requestedWord;
        PopoverLevelBadge.Visibility = Visibility.Collapsed;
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
        var res = System.Windows.Application.Current?.Resources;
        btn.Background = active
            ? (res?["ThemeAccentBrush"] as MediaBrush ?? Hex("#0284C7"))
            : (res?["ThemeCardBrush"] as MediaBrush ?? Hex("#0F172A"));
        btn.Foreground = active
            ? (res?["ThemePrimaryBtnFgBrush"] as MediaBrush ?? Hex("#FFFFFF"))
            : (res?["ThemeMutedBrush"] as MediaBrush ?? Hex("#94A3B8"));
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
        DataStore.ApplyLevelBadge(LevelBadge, LevelText, w.Level,
            _store.GetSettings().ShowLevelBadge, _store.GetLevelCount(w.Level));
        ReadingThText.Text = w.ReadingTh;
        PhoneticText.Text = string.IsNullOrWhiteSpace(w.Phonetic) ? "" : $"  ({w.Phonetic})";
        PosText.Text = w.Pos;
        MeaningText.Text = w.MeaningTh;
        SpeakExampleBtn.Visibility = string.IsNullOrWhiteSpace(w.Example) ? Visibility.Collapsed : Visibility.Visible;
        BuildInteractiveExample(ExampleEnText, w.Example, w.Word, ShowWordPopover,
            word => _hoverTip.Show(_store, ExampleEnText, word),
            () => _hoverTip.Hide());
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
        var res = System.Windows.Application.Current?.Resources;
        var cardBrush = res?["ThemeCardBrush"] as MediaBrush ?? Hex("#0F172A");
        var mutedBrush = res?["ThemeMutedBrush"] as MediaBrush ?? Hex("#94A3B8");
        var accentBrush = res?["ThemeAccentBrush"] as MediaBrush ?? Hex("#0284C7");
        var priFgBrush = res?["ThemePrimaryBtnFgBrush"] as MediaBrush ?? Hex("#FFFFFF");

        if (showSummary)
        {
            VocabPanel.Visibility = Visibility.Collapsed;
            SummaryPanel.Visibility = Visibility.Visible;
            TabVocabBtn.Background = cardBrush;
            TabVocabBtn.Foreground = mutedBrush;
            TabSummaryBtn.Background = accentBrush;
            TabSummaryBtn.Foreground = priFgBrush;
            PopulateSummary();
        }
        else
        {
            SummaryPanel.Visibility = Visibility.Collapsed;
            VocabPanel.Visibility = Visibility.Visible;
            TabVocabBtn.Background = accentBrush;
            TabVocabBtn.Foreground = priFgBrush;
            TabSummaryBtn.Background = cardBrush;
            TabSummaryBtn.Foreground = mutedBrush;
        }
    }

    private void PopulateSummary()
    {
        SummaryListPanel.Children.Clear();
        var st = _store.GetActiveState();
        int totalBatch = st.TodayWordIds.Count;
        SummaryHeaderText.Text = $"คำศัพท์ที่อ่านแล้ววันนี้ ({st.TodayReadIds.Count} / {totalBatch} คำ)";
        var settings = _store.GetSettings();
        var activePool = _store.GetActiveVocabPool(settings);
        var activeIds = activePool.Select(v => v.Id).ToHashSet();
        int totalVocab = activePool.Count;
        int ignoredCount = st.IgnoredIds.Count(id => activeIds.Contains(id));
        int readOnlyCount = st.ReadIds.Count(id => activeIds.Contains(id) && !st.IgnoredIds.Contains(id));
        int doneTotal = readOnlyCount + ignoredCount;
        double pct = totalVocab > 0 ? (double)doneTotal / totalVocab * 100.0 : 0;
        string levelSummary = _store.FormatEnabledLevelsSummary(settings);
        TotalProgressText.Text = $"สะสม {doneTotal:N0} / {totalVocab:N0} คำ ({pct:0.0}%)";
        TotalProgressBadge.ToolTip = $"ระดับที่เลือก: {levelSummary}\nผ่านแล้ว {readOnlyCount:N0} คำ • ซ่อนถาวร {ignoredCount:N0} คำ (คลิกเพื่อดูสรุปละเอียด)";

        var t = DataStore.CurrentTheme;
        if (DataStore.TestBatchCompleted(st))
        {
            QuizStatusBanner.Background = Hex(t.SuccessBg);
            QuizStatusText.Foreground = Hex(t.SuccessFg);
            QuizStatusText.Text = $"อ่านครบ {totalBatch}/{totalBatch} และทำแบบทดสอบครบแล้ว — กด 'เริ่มชุดใหม่' ได้เลย";
            StartQuizBtn.Visibility = Visibility.Visible;
            StartQuizBtn.Background = Hex(t.BtnBg);
            StartQuizBtn.Foreground = Hex(t.BtnFg);
            NewBatchBtn.Visibility = Visibility.Visible;
            NewBatchBtn.Background = Hex("#059669");
            NewBatchBtn.Foreground = Hex("#FFFFFF");
        }
        else if (st.TodayReadIds.Count >= totalBatch && totalBatch > 0)
        {
            QuizStatusBanner.Background = Hex(t.Card);
            QuizStatusText.Foreground = Hex(t.WarnFg);
            QuizStatusText.Text = $"อ่านครบ {totalBatch}/{totalBatch} คำแล้ว — กด 'ทำแบบทดสอบ' เพื่อจบชุดนี้";
            StartQuizBtn.Visibility = Visibility.Visible;
            StartQuizBtn.Background = Hex("#059669");
            StartQuizBtn.Foreground = Hex("#FFFFFF");
            NewBatchBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            QuizStatusBanner.Background = Hex(t.Card);
            QuizStatusText.Foreground = Hex(t.WarnFg);
            QuizStatusText.Text = $"อ่านแล้ว {st.TodayReadIds.Count}/{totalBatch} คำ  •  อ่านครบทุกคำแล้วกดทำแบบทดสอบ";
            StartQuizBtn.Visibility = Visibility.Collapsed;
            NewBatchBtn.Visibility = Visibility.Collapsed;
        }

        if (st.TodayReadIds.Count == 0)
        {
            SummaryListPanel.Children.Add(new TextBlock
            {
                Text = "ยังไม่ได้กดอ่านคำศัพท์ในวันนี้เลยครับ",
                Foreground = Hex(t.Muted),
                FontSize = _exEnFontSize,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle),
                Margin = new Thickness(0, 12, 0, 12)
            });
            return;
        }

        foreach (int rid in st.TodayReadIds)
        {
            if (!_store.VocabById.TryGetValue(rid, out var rw)) continue;
            bool isMissed = st.QuizMissedIds.Contains(rw.Id);
            var res = System.Windows.Application.Current?.Resources;
            MediaBrush cardBg = isMissed ? Hex(t.DangerBg) : (res?["ThemeCardBrush"] as MediaBrush ?? Hex("#0F172A"));
            MediaBrush cardBorder = isMissed ? Hex(t.DangerFg) : (res?["ThemeBorderBrush"] as MediaBrush ?? Hex("#1E293B"));
            MediaBrush hoverBg = isMissed ? Hex(t.DangerBg) : (res?["ThemeBorderBrush"] as MediaBrush ?? Hex("#273549"));
            MediaBrush hoverBorder = isMissed ? Hex("#EF4444") : (res?["ThemeAccentBrush"] as MediaBrush ?? Hex("#38BDF8"));

            var card = new Border
            {
                Background = cardBg,
                BorderBrush = cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = System.Windows.Input.Cursors.Hand,
                Tag = rw.Id
            };
            card.MouseEnter += (_, _) => { card.Background = hoverBg; card.BorderBrush = hoverBorder; };
            card.MouseLeave += (_, _) => { card.Background = cardBg; card.BorderBrush = cardBorder; };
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
            var titleRow = new WrapPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = $"{rw.Word}  ({rw.ReadingTh})",
                Foreground = res?["ThemeTextBrush"] as MediaBrush ?? Hex("#F8FAFC"),
                FontSize = _exEnFontSize,
                FontWeight = FontWeights.Bold,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle),
                VerticalAlignment = VerticalAlignment.Center
            });
            if (settings.ShowLevelBadge && !string.IsNullOrWhiteSpace(rw.Level))
                titleRow.Children.Add(DataStore.CreateLevelBadge(rw.Level, 10.5, new Thickness(8, 0, 0, 0), _store.GetLevelCount(rw.Level)));
            sp.Children.Add(titleRow);
            sp.Children.Add(new TextBlock
            {
                Text = rw.MeaningTh,
                Foreground = res?["ThemeMutedBrush"] as MediaBrush ?? Hex("#94A3B8"),
                FontSize = _exThFontSize,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle),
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

    private void MoreExamplesBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_todayWords.Count == 0) return;
        var w = _todayWords[_currentIndex];
        var extras = w.ExtraExamples;
        var win = new ExamplesWindow(_store, _app, w, extras, _store.GetSettings().Topmost) { Owner = this };
        AppModal.ShowWithBlur(win, this);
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
        AppModal.ShowWithBlur(win, this);
    }

    private void SettingsBtn_Click(object sender, RoutedEventArgs e) => _app.ShowSettings();
    private void TabVocab_Click(object sender, RoutedEventArgs e) => SwitchTab(false);
    private void TabSummary_Click(object sender, RoutedEventArgs e) => SwitchTab(true);

    private void TotalProgressBadge_Click(object sender, RoutedEventArgs e)
    {
        var st = _store.GetActiveState();
        var settings = _store.GetSettings();
        var enabledLevels = VocabLevels.Normalize(settings.EnabledLevels);
        var activePool = _store.GetActiveVocabPool(settings);
        var activeIds = activePool.Select(v => v.Id).ToHashSet();

        int totalVocab = activePool.Count;
        int ignoredCount = st.IgnoredIds.Count(id => activeIds.Contains(id));
        int readOnlyCount = st.ReadIds.Count(id => activeIds.Contains(id) && !st.IgnoredIds.Contains(id));
        int doneTotal = readOnlyCount + ignoredCount;
        int remaining = Math.Max(0, totalVocab - doneTotal);
        double pct = totalVocab > 0 ? (double)doneTotal / totalVocab * 100.0 : 0;
        int everMissedInActive = st.EverMissedIds.Count(id => activeIds.Contains(id));
        int missedCurrentInActive = st.QuizMissedIds.Count(id => activeIds.Contains(id));

        var t = DataStore.CurrentTheme;
        bool isLight = t.IsLight;
        double ratio = totalVocab > 0 ? (double)doneTotal / totalVocab : 0;
        string poolLabel = enabledLevels.Count == VocabLevels.All.Length
            ? "สะสมรวมทั้งหมด (ทุกระดับ)"
            : $"สะสมรวม ({string.Join(", ", enabledLevels)})";

        var hero = new AppModal.StatHero(
            poolLabel,
            $"{doneTotal:N0} / {totalVocab:N0} คำ",
            $"{pct:0.0}%",
            ratio,
            $"(คงเหลือ {remaining:N0} คำ)",
            isLight ? "#C2410C" : "#FB923C");

        var rows = new List<AppModal.StatRow>
        {
            new("ผ่านแบบทดสอบแล้ว", $"{readOnlyCount:N0} คำ", t.SuccessBg, t.SuccessFg),
            new("ซ่อนถาวร (คำที่รู้แล้ว)", $"{ignoredCount:N0} คำ", isLight ? "#DBEAFE" : "#1E3A8A", isLight ? "#1D4ED8" : "#93C5FD"),
            new("ตอบผิดสะสมทั้งหมด", $"{everMissedInActive:N0} คำ", t.DangerBg, t.DangerFg, DividerBefore: true),
            new("ตอบผิดในชุดปัจจุบัน", $"{missedCurrentInActive:N0} คำ",
                missedCurrentInActive > 0 ? t.WarnBg : t.BtnBg,
                missedCurrentInActive > 0 ? t.WarnFg : t.Muted),
        };

        var doneSet = new HashSet<int>(st.ReadIds.Concat(st.IgnoredIds));
        bool firstLevelRow = true;
        foreach (var levelId in enabledLevels)
        {
            var spec = VocabLevels.Get(levelId);
            if (spec is null) continue;
            var levelWords = activePool.Where(v => v.Level == levelId).ToList();
            int levelDone = levelWords.Count(v => doneSet.Contains(v.Id));
            rows.Add(new AppModal.StatRow(
                $"{spec.Label} • {spec.TitleTh.Split(' ')[0]}",
                $"{levelDone:N0} / {levelWords.Count:N0} คำ",
                isLight ? spec.LightBg : spec.DarkBg,
                isLight ? spec.LightFg : spec.DarkFg,
                DividerBefore: firstLevelRow,
                BadgeToolTip: DataStore.BuildLevelToolTip(spec, levelWords.Count, t)));
            firstLevelRow = false;
        }

        string? footerNote = enabledLevels.Count < VocabLevels.All.Length
            ? $"หมายเหตุ: คิดเฉพาะระดับที่เปิดใช้งาน ({totalVocab:N0} จาก {_store.VocabList.Count:N0} คำทั้งหมด)"
            : null;

        AppModal.ShowStats(this, "สรุปสถิติคำศัพท์สะสม", rows, hero, footerNote: footerNote);
    }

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
