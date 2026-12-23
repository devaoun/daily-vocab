using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using MediaBrush = System.Windows.Media.Brush;

namespace DailyVocab;

public partial class SettingsWindow : Window
{
    private readonly DataStore _store;
    private readonly App _app;
    private string _selectedThemeId;
    private string _selectedUiStyle;
    private bool _showingLightThemes;
    private readonly Dictionary<string, Border> _presetCards = [];
    private readonly System.Windows.Controls.Button[] _navBtns;
    private readonly UIElement[] _panels;

    public SettingsWindow(DataStore store, App app)
    {
        InitializeComponent();
        _store = store;
        _app = app;

        var s = _store.GetSettings();
        _selectedThemeId = ThemePresets.Get(s.ThemeId).Id;
        _showingLightThemes = ThemePresets.Get(_selectedThemeId).IsLight;
        _selectedUiStyle = s.UiStyle is "modern" or "book" or "notebook" or "flashcard" or "newspaper" or "minimal" or "terminal" ? s.UiStyle : "modern";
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

        _navBtns = [NavGeneralBtn, NavThemeBtn];
        _panels = [PanelGeneral, PanelTheme];

        DarkModeTabText.Text = $"Dark Mode ({ThemePresets.All.Count(p => !p.IsLight)})";
        LightModeTabText.Text = $"Light Mode ({ThemePresets.All.Count(p => p.IsLight)})";
        RefreshThemeModeTabs();
        BuildPresetCards();
        RefreshStyleSelection();
        UpdatePreview();
        SelectSection("general");
        DataStore.ApplyDialogScale(this);

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && e.OriginalSource is not System.Windows.Controls.TextBox)
                DragMove();
        };
    }

    private void SelectSection(string key)
    {
        var titles = new Dictionary<string, string>
        {
            ["general"] = "ระบบ",
            ["theme"] = "ธีม"
        };
        SectionTitleText.Text = titles.GetValueOrDefault(key, "ตั้งค่า");

        var t = DataStore.CurrentTheme;
        var activeBg = DataStore.MakeBrush(t.BtnBg);
        var activeFg = DataStore.MakeBrush(t.BtnFg);
        var idleFg = DataStore.MakeBrush(t.Muted);

        for (int i = 0; i < _navBtns.Length; i++)
        {
            bool active = (_navBtns[i].Tag?.ToString() ?? "") == key;
            _panels[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            _navBtns[i].Background = active ? activeBg : System.Windows.Media.Brushes.Transparent;
            _navBtns[i].Foreground = active ? activeFg : idleFg;
        }
    }

    private void NavBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string key)
            SelectSection(key);
    }

    private void ThemeModeTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string tag)
        {
            _showingLightThemes = tag == "light";
            RefreshThemeModeTabs();
            BuildPresetCards();
            PresetScroll.ScrollToTop();
        }
    }

    private void RefreshThemeModeTabs()
    {
        var t = DataStore.CurrentTheme;
        var accent = DataStore.MakeBrush(t.Accent);
        var accentFg = DataStore.MakeBrush(t.AccentFg);
        var idleBg = DataStore.MakeBrush(t.Card);
        var idleFg = DataStore.MakeBrush(t.Muted);
        var border = DataStore.MakeBrush(t.Border);

        DarkModeTabBtn.Background = !_showingLightThemes ? accent : idleBg;
        DarkModeTabBtn.Foreground = !_showingLightThemes ? accentFg : idleFg;
        DarkModeTabBtn.BorderBrush = !_showingLightThemes ? accent : border;

        LightModeTabBtn.Background = _showingLightThemes ? accent : idleBg;
        LightModeTabBtn.Foreground = _showingLightThemes ? accentFg : idleFg;
        LightModeTabBtn.BorderBrush = _showingLightThemes ? accent : border;
    }

    private void BuildPresetCards()
    {
        PresetPanel.Children.Clear();
        _presetCards.Clear();
        var font = new System.Windows.Media.FontFamily("Segoe UI");

        foreach (var p in ThemePresets.All.Where(p => p.IsLight == _showingLightThemes))
        {
            var card = new Border
            {
                Background = DataStore.MakeBrush(p.Card),
                BorderBrush = DataStore.MakeBrush(p.Border),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 7, 11, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var dots = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            dots.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = DataStore.MakeBrush(p.Bg), BorderBrush = DataStore.MakeBrush(p.Border), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0) });
            dots.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = DataStore.MakeBrush(p.Accent) });
            grid.Children.Add(dots);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = p.Name, Foreground = DataStore.MakeBrush(p.Text), FontSize = 13, FontWeight = FontWeights.Bold, FontFamily = font });
            info.Children.Add(new TextBlock { Text = p.Desc, Foreground = DataStore.MakeBrush(p.Muted), FontSize = 11, FontFamily = font, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            card.Child = grid;
            string id = p.Id;
            card.MouseLeftButtonUp += (_, e) =>
            {
                _selectedThemeId = id;
                RefreshPresetSelection();
                UpdatePreview();
                e.Handled = true;
            };

            _presetCards[id] = card;
            PresetPanel.Children.Add(card);
        }
        RefreshPresetSelection();
    }

    private void StyleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string style)
        {
            _selectedUiStyle = style;
            RefreshStyleSelection();
            UpdatePreview();
        }
    }

    private void RefreshStyleSelection()
    {
        var t = DataStore.CurrentTheme;
        var accent = DataStore.MakeBrush(t.Accent);
        var accentFg = DataStore.MakeBrush(t.AccentFg);
        var btnBg = DataStore.MakeBrush(t.Card);
        var btnFg = DataStore.MakeBrush(t.Text);
        var border = DataStore.MakeBrush(t.Border);

        foreach (var btn in new[] { StyleModernBtn, StyleBookBtn, StyleNotebookBtn, StyleFlashcardBtn, StyleNewspaperBtn, StyleMinimalBtn, StyleTerminalBtn })
        {
            bool active = (btn.Tag?.ToString() ?? "") == _selectedUiStyle;
            btn.Background = active ? accent : btnBg;
            btn.Foreground = active ? accentFg : btnFg;
            btn.BorderBrush = active ? accent : border;
        }
    }

    private void RefreshPresetSelection()
    {
        foreach (var p in ThemePresets.All)
        {
            if (_presetCards.TryGetValue(p.Id, out var card))
            {
                bool sel = p.Id == _selectedThemeId;
                card.BorderBrush = DataStore.MakeBrush(sel ? p.Accent : p.Border);
                card.BorderThickness = new Thickness(sel ? 2 : 1.2);
            }
        }
    }

    private void UpdatePreview()
    {
        var t = ThemePresets.Get(_selectedThemeId);
        var bg = DataStore.MakeBrush(t.Bg);
        var card = DataStore.MakeBrush(t.Card);
        var border = DataStore.MakeBrush(t.Border);
        var btnBg = DataStore.MakeBrush(t.BtnBg);
        var btnFg = DataStore.MakeBrush(t.BtnFg);
        var accent = DataStore.MakeBrush(t.Accent);
        var accentFg = DataStore.MakeBrush(t.AccentFg);
        var text = DataStore.MakeBrush(t.Text);
        var muted = DataStore.MakeBrush(t.Muted);
        var highlight = DataStore.MakeBrush(t.Highlight);

        PreviewOuter.Background = bg;
        PreviewOuter.BorderBrush = _selectedUiStyle == "flashcard" ? accent : border;
        PreviewOuter.CornerRadius = _selectedUiStyle switch
        {
            "book" => new CornerRadius(3, 12, 12, 3),
            "notebook" => new CornerRadius(4, 10, 10, 4),
            "flashcard" => new CornerRadius(8),
            "newspaper" => new CornerRadius(2),
            "minimal" => new CornerRadius(16),
            "terminal" => new CornerRadius(6),
            _ => new CornerRadius(12)
        };
        PreviewOrnamentLayer.Children.Clear();
        if (_selectedUiStyle == "book")
        {
            PreviewContentStack.Margin = new Thickness(16, 10, 11, 10);
            PreviewOrnamentLayer.Children.Add(new Border
            {
                Width = 9,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Background = new System.Windows.Media.LinearGradientBrush(
                    DataStore.ColorWithAlpha(t.Border, 150),
                    DataStore.ColorWithAlpha(t.Border, 0), 0)
            });
            PreviewOrnamentLayer.Children.Add(new System.Windows.Shapes.Path
            {
                Data = System.Windows.Media.Geometry.Parse("M 0,0 L 10,0 L 10,17 L 5,12 L 0,17 Z"),
                Fill = accent,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new Thickness(58, 0, 0, 0)
            });
        }
        else if (_selectedUiStyle == "notebook")
        {
            PreviewContentStack.Margin = new Thickness(22, 10, 11, 10);
            PreviewOrnamentLayer.Children.Add(new Border
            {
                Width = 12,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Background = new System.Windows.Media.SolidColorBrush(DataStore.ColorWithAlpha(t.Border, 70)),
                BorderBrush = border,
                BorderThickness = new Thickness(0, 0, 1, 0)
            });
            var rings = new System.Windows.Controls.Primitives.UniformGrid
            {
                Rows = 9, Columns = 1, Width = 14,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 12, 0, 12)
            };
            var holeBrush = new System.Windows.Media.SolidColorBrush(DataStore.ColorWithAlpha(t.Muted, 130));
            for (int i = 0; i < 9; i++)
            {
                var slot = new Grid();
                slot.Children.Add(new System.Windows.Shapes.Ellipse { Width = 4.5, Height = 4.5, Fill = holeBrush, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) });
                slot.Children.Add(new Border { Width = 9, Height = 2, CornerRadius = new CornerRadius(1), Background = muted, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = System.Windows.VerticalAlignment.Center });
                rings.Children.Add(slot);
            }
            PreviewOrnamentLayer.Children.Add(rings);
            PreviewOrnamentLayer.Children.Add(new Border
            {
                Width = 1,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(17, 0, 0, 0),
                Background = new System.Windows.Media.SolidColorBrush(DataStore.ColorWithAlpha("#EF4444", t.IsLight ? (byte)110 : (byte)85))
            });
        }
        else if (_selectedUiStyle == "flashcard")
        {
            PreviewContentStack.Margin = new Thickness(11, 12, 11, 10);
            PreviewOrnamentLayer.Children.Add(new Border { Height = 4, VerticalAlignment = System.Windows.VerticalAlignment.Top, Background = accent });
        }
        else if (_selectedUiStyle == "newspaper")
        {
            PreviewContentStack.Margin = new Thickness(11, 14, 11, 10);
            PreviewOrnamentLayer.Children.Add(new TextBlock
            {
                Text = "DAILY VOCAB  •  EDITORIAL",
                FontFamily = new System.Windows.Media.FontFamily("Georgia"),
                FontSize = 5.5, FontWeight = FontWeights.Bold, Foreground = muted,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 0, 0)
            });
            PreviewOrnamentLayer.Children.Add(new Border
            {
                Height = 1,
                Background = new System.Windows.Media.SolidColorBrush(DataStore.ColorWithAlpha(t.Text, 140)),
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new Thickness(11, 11, 11, 0)
            });
        }
        else if (_selectedUiStyle == "minimal")
        {
            PreviewContentStack.Margin = new Thickness(13, 11, 13, 11);
        }
        else if (_selectedUiStyle == "terminal")
        {
            PreviewContentStack.Margin = new Thickness(11, 14, 11, 10);
            var dots = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new Thickness(8, 4, 0, 0)
            };
            foreach (var hex in new[] { "#EF4444", "#F59E0B", "#10B981" })
                dots.Children.Add(new System.Windows.Shapes.Ellipse { Width = 4.5, Height = 4.5, Fill = DataStore.MakeBrush(hex), Margin = new Thickness(0, 0, 3, 0) });
            dots.Children.Add(new TextBlock { Text = "daily-vocab.sh", FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 5.5, Foreground = muted, Margin = new Thickness(2, -1, 0, 0) });
            PreviewOrnamentLayer.Children.Add(dots);
        }
        else
        {
            PreviewContentStack.Margin = new Thickness(11, 10, 11, 10);
        }
        var styleFont = DataStore.GetStyleFontFamily(_selectedUiStyle);
        foreach (var tb in new[]
        {
            PreviewIndex, PreviewSettingsBtnText, PreviewTabActiveText, PreviewTabIdleText,
            PreviewFilterActiveText, PreviewFilterIdleText1, PreviewFilterIdleText2,
            PreviewWord, PreviewBadgeText, PreviewReading, PreviewPhonetic, PreviewPos,
            PreviewLabel1, PreviewMeaning, PreviewLabel2, PreviewMoreBtnText, PreviewExSpkBtnText,
            PreviewExEn, PreviewExTh, PreviewReadCheckText, PreviewIgnoreCheckText, PreviewSpeakBtnText,
            PreviewPrevBtnText, PreviewNextBtnText, PreviewPriBtnText
        })
            tb.FontFamily = styleFont;

        PreviewIndex.Foreground = muted;
        PreviewSettingsBtn.Background = btnBg;
        PreviewSettingsBtnText.Foreground = btnFg;
        PreviewTopClose.Background = card;
        PreviewTopCloseText.Foreground = muted;

        PreviewTabBar.Background = card;
        PreviewTabActive.Background = accent;
        PreviewTabActiveText.Foreground = accentFg;
        PreviewTabIdle.Background = card;
        PreviewTabIdleText.Foreground = muted;

        PreviewFilterBar.Background = card;
        PreviewFilterActive.Background = accent;
        PreviewFilterActiveText.Foreground = accentFg;
        PreviewFilterIdle1.Background = card;
        PreviewFilterIdleText1.Foreground = muted;
        PreviewFilterIdle2.Background = card;
        PreviewFilterIdleText2.Foreground = muted;

        PreviewWord.Foreground = text;
        PreviewBadge.Background = DataStore.MakeBrush(t.SuccessBg);
        PreviewBadgeText.Foreground = DataStore.MakeBrush(t.SuccessFg);
        PreviewReading.Foreground = highlight;
        PreviewPhonetic.Foreground = muted;
        PreviewPos.Foreground = accent;

        MediaBrush? ruledPreviewBrush = _selectedUiStyle == "notebook"
            ? DataStore.MakeRuledPaperBrush(t.Card, DataStore.ColorWithAlpha(t.Border, t.IsLight ? (byte)170 : (byte)100), 14)
            : null;
        var previewCardBg = _selectedUiStyle == "minimal" ? bg : (ruledPreviewBrush ?? card);
        var previewBorderThickness = _selectedUiStyle switch
        {
            "modern" => new Thickness(0),
            "minimal" or "newspaper" => new Thickness(0, 1, 0, 1),
            _ => new Thickness(1)
        };
        PreviewCard1.Background = previewCardBg;
        PreviewCard1.BorderBrush = border;
        PreviewCard1.BorderThickness = previewBorderThickness;
        PreviewLabel1.Foreground = muted;
        PreviewMeaning.Foreground = text;

        PreviewCard2.Background = previewCardBg;
        PreviewCard2.BorderBrush = border;
        PreviewCard2.BorderThickness = previewBorderThickness;
        PreviewLabel2.Foreground = muted;
        PreviewMoreBtn.Background = bg;
        PreviewMoreBtnText.Foreground = accent;
        PreviewExSpkBtn.Background = bg;
        PreviewExSpkBtnText.Foreground = text;
        PreviewExEn.Inlines.Clear();
        PreviewExEn.Inlines.Add(new Run("I really ") { Foreground = text });
        PreviewExEn.Inlines.Add(new Run("appreciate") { Foreground = accent, FontWeight = FontWeights.Bold });
        PreviewExEn.Inlines.Add(new Run(" your help!") { Foreground = text });
        PreviewExTh.Foreground = muted;

        PreviewReadCheckText.Foreground = text;
        PreviewIgnoreBox.Background = card;
        PreviewIgnoreBox.BorderBrush = border;
        PreviewIgnoreCheckText.Foreground = muted;
        PreviewSpeakBtn.Background = btnBg;
        PreviewSpeakBtnText.Foreground = btnFg;

        PreviewPrevBtn.Background = btnBg;
        PreviewPrevBtnText.Foreground = btnFg;
        PreviewNextBtn.Background = btnBg;
        PreviewNextBtnText.Foreground = btnFg;
        PreviewPriBtn.Background = accent;
        PreviewPriBtnText.Foreground = accentFg;
    }

    private void ResetDefaultsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!AppModal.Confirm(this, "รีเซ็ตค่าเริ่มต้น", "ต้องการคืนค่าการตั้งค่าและธีมทั้งหมดกลับเป็นค่าเริ่มต้นใช่หรือไม่?", "รีเซ็ต", "ยกเลิก"))
            return;

        var def = new AppSettings();
        IntervalBox.Text = def.IntervalMinutes.ToString();
        WordsPerDayBox.Text = def.WordsPerDay.ToString();
        AutoSpeakCheck.IsChecked = def.AutoSpeak;
        TopmostCheck.IsChecked = def.Topmost;
        RemindQuizCheck.IsChecked = def.RemindUntilQuizDone;
        SelectByTag(FontScaleCombo, def.FontScale);
        SelectByTag(PositionCombo, def.WindowPosition);
        SelectByTag(SpeechRateCombo, def.SpeechRate.ToString());
        _selectedThemeId = def.ThemeId;
        _selectedUiStyle = def.UiStyle;
        _showingLightThemes = ThemePresets.Get(_selectedThemeId).IsLight;
        RefreshThemeModeTabs();
        BuildPresetCards();
        RefreshStyleSelection();
        UpdatePreview();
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
        if (e.Key == Key.Space) { e.Handled = true; return; }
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
            SelectSection("general");
            AppModal.ShowInfo(this, "ค่าไม่ถูกต้อง", "กรุณากรอกจำนวนนาทีเป็นตัวเลขตั้งแต่ 1 ขึ้นไปครับ", AppModal.ModalKind.Warning);
            return;
        }
        if (!int.TryParse(WordsPerDayBox.Text.Trim(), out int wordsPerDay) || wordsPerDay < 1)
        {
            SelectSection("general");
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
            RemindUntilQuizDone = RemindQuizCheck.IsChecked == true,
            ThemeId = _selectedThemeId,
            UiStyle = _selectedUiStyle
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
