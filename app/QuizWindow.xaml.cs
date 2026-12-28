using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace DailyVocab;

public partial class QuizWindow : Window
{
    private readonly DataStore _store;
    private readonly App _app;
    private readonly List<VocabItem> _originalWords;
    private readonly Random _rng = new();
    private readonly System.Windows.Controls.Button[] _choiceBtns;
    private readonly TextBlock[] _choiceTxts;

    private List<VocabItem> _questions = [];
    private List<(VocabItem Word, string SelectedMeaning)> _missed = [];
    private int _index;
    private int _score;
    private int _wrongCount;
    private int _selectedIndex = -1;
    private int _correctIndex;

    private static MediaBrush Hex(string hex) => new SolidBrush((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    public QuizWindow(DataStore store, App app, List<VocabItem> quizWords)
    {
        InitializeComponent();
        _store = store;
        _app = app;
        _originalWords = quizWords;

        var settings = _store.GetSettings();
        double scale = settings.FontScale switch { "Normal" => 0.85, "ExtraLarge" => 1.2, _ => 1.0 };
        Width = Math.Round(620 * scale);
        Height = Math.Round(610 * scale);
        Topmost = settings.Topmost;

        _choiceBtns = [ChoiceBtn0, ChoiceBtn1, ChoiceBtn2, ChoiceBtn3];
        _choiceTxts = [ChoiceTxt0, ChoiceTxt1, ChoiceTxt2, ChoiceTxt3];

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };

        StartRound(_originalWords);
    }

    private void StartRound(List<VocabItem> source)
    {
        _questions = source.OrderBy(_ => _rng.Next()).ToList();
        _index = 0;
        _score = 0;
        _wrongCount = 0;
        _missed = [];
        QuizScoreBadge.Visibility = Visibility.Collapsed;
        QuizResultPanel.Visibility = Visibility.Collapsed;
        QuizQuestionPanel.Visibility = Visibility.Visible;
        LoadQuestion();
    }

    private void LoadQuestion()
    {
        var q = _questions[_index];
        _selectedIndex = -1;
        QuizProgressText.Text = $"ข้อ {_index + 1} / {_questions.Count}";
        QuizWordText.Text = q.Word;
        DataStore.ApplyLevelBadge(QuizLevelBadge, QuizLevelText, q.Level,
            _store.GetSettings().ShowLevelBadge, _store.GetLevelCount(q.Level));
        var t = DataStore.CurrentTheme;
        QuizFeedbackText.Text = "คลิกเลือกคำตอบ แล้วกดส่งคำตอบ";
        QuizFeedbackText.Foreground = Hex(t.Muted);
        QuizActionBtn.Content = "ส่งคำตอบ";
        QuizActionBtn.Background = Hex(t.BtnBg);
        QuizActionBtn.Foreground = Hex(t.Muted);

        var options = new List<VocabItem> { q };
        options.AddRange(_store.GetDistractors(q, 3));
        options = options.OrderBy(_ => _rng.Next()).ToList();

        for (int k = 0; k < options.Count && k < 4; k++)
        {
            _choiceTxts[k].Text = options[k].MeaningTh;
            _choiceBtns[k].Cursor = System.Windows.Input.Cursors.Hand;
            _choiceBtns[k].Background = Hex(t.Card);
            _choiceBtns[k].Foreground = Hex(t.Text);
            _choiceBtns[k].BorderBrush = Hex(t.Border);
            if (options[k].Id == q.Id) _correctIndex = k;
        }
    }

    private void ChoiceBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn) return;
        if (!int.TryParse(btn.Tag?.ToString(), out int picked)) return;

        var t = DataStore.CurrentTheme;
        _selectedIndex = picked;
        for (int k = 0; k < 4; k++)
        {
            _choiceBtns[k].Background = Hex(k == picked ? t.HoverBg : t.Card);
            _choiceBtns[k].BorderBrush = Hex(k == picked ? t.Accent : t.Border);
        }
        QuizFeedbackText.Text = $"เลือกข้อ {picked + 1} แล้ว — กดส่งคำตอบ";
        QuizFeedbackText.Foreground = Hex(t.Accent);
        QuizActionBtn.Background = Hex(t.Accent);
        QuizActionBtn.Foreground = Hex(t.AccentFg);
    }

    private void ActionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedIndex < 0)
        {
            QuizFeedbackText.Text = "กรุณาเลือกคำตอบก่อนกดส่งคำตอบครับ";
            QuizFeedbackText.Foreground = Hex(DataStore.CurrentTheme.Highlight);
            return;
        }

        var cur = _questions[_index];
        bool isCorrect = _selectedIndex == _correctIndex;
        if (isCorrect)
        {
            _score++;
            _store.UpdateQuizWordResult(cur.Id, true);
        }
        else
        {
            _wrongCount++;
            _missed.Add((cur, _choiceTxts[_selectedIndex].Text));
            _store.UpdateQuizWordResult(cur.Id, false);
        }

        _index++;
        if (_index >= _questions.Count) ShowResults();
        else LoadQuestion();
    }

    private void ShowResults()
    {
        QuizQuestionPanel.Visibility = Visibility.Collapsed;
        QuizResultPanel.Visibility = Visibility.Visible;
        int total = _questions.Count;
        var quizzedIds = _questions.Select(q => q.Id).ToList();
        _store.MarkBatchQuizDone(quizzedIds);
        int committedIgnores = _store.CommitPendingIgnores(quizzedIds);

        QuizScoreText.Text = $"ถูก: {_score}  |  ผิด: {_wrongCount}";
        QuizScoreBadge.Visibility = Visibility.Visible;
        QuizFinalScoreText.Text = $"คุณได้ {_score} / {total} คะแนน";

        QuizMissedPanel.Children.Clear();
        var stNow = _store.GetActiveState();
        bool batchCompleted = DataStore.TestBatchCompleted(stNow);
        QuizNewBatchBtn.Visibility = batchCompleted ? Visibility.Visible : Visibility.Collapsed;

        var t = DataStore.CurrentTheme;
        if (_missed.Count > 0)
        {
            var suffix = committedIgnores > 0 ? $" (ซ่อนคำที่เลือก {committedIgnores} คำถาวรแล้ว)" : "";
            QuizFinalSubText.Text = $"ตอบผิด {_missed.Count} คำ{suffix}";
            QuizFinalSubText.Foreground = Hex(t.Muted);

            foreach (var (mw, selectedMeaning) in _missed)
            {
                var card = new Border
                {
                    Background = Hex(t.Card),
                    BorderBrush = Hex(t.Border),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(18, 14, 18, 14),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                var sp = new StackPanel();
                var font = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle);

                var wordRow = new WrapPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                wordRow.Children.Add(new TextBlock
                {
                    Text = mw.Word,
                    Foreground = Hex(t.Text),
                    FontSize = 22,
                    FontWeight = FontWeights.Bold,
                    FontFamily = font,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Bottom
                });
                if (_store.GetSettings().ShowLevelBadge && !string.IsNullOrWhiteSpace(mw.Level))
                    wordRow.Children.Add(DataStore.CreateLevelBadge(mw.Level, 11, new Thickness(8, 0, 0, 4), _store.GetLevelCount(mw.Level)));
                sp.Children.Add(wordRow);

                var meta = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 12) };
                if (!string.IsNullOrWhiteSpace(mw.ReadingTh))
                    meta.Children.Add(new TextBlock { Text = mw.ReadingTh, Foreground = Hex(t.Highlight), FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = font });
                if (!string.IsNullOrWhiteSpace(mw.Phonetic))
                    meta.Children.Add(new TextBlock { Text = $"  ({mw.Phonetic})", Foreground = Hex(t.Muted), FontSize = 14, FontFamily = font });
                if (!string.IsNullOrWhiteSpace(mw.Pos))
                {
                    meta.Children.Add(new TextBlock { Text = "  •  ", Foreground = Hex(t.Border), FontSize = 14, FontFamily = font });
                    meta.Children.Add(new TextBlock { Text = mw.Pos, Foreground = Hex(t.Accent), FontSize = 14, FontStyle = FontStyles.Italic, FontFamily = font });
                }
                sp.Children.Add(meta);

                sp.Children.Add(new Border
                {
                    Height = 1,
                    Background = Hex(t.Border),
                    Margin = new Thickness(0, 0, 0, 10)
                });

                sp.Children.Add(new TextBlock
                {
                    Text = "ความหมายที่ถูกต้อง",
                    Foreground = Hex(t.SuccessFg),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = font
                });
                sp.Children.Add(new TextBlock
                {
                    Text = mw.MeaningTh,
                    Foreground = Hex(t.Text),
                    FontSize = 17,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = font,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 8)
                });

                var wrongRow = new TextBlock
                {
                    FontSize = 13,
                    FontFamily = font,
                    TextWrapping = TextWrapping.Wrap
                };
                wrongRow.Inlines.Add(new System.Windows.Documents.Run("ที่คุณตอบ: ") { Foreground = Hex(t.Muted) });
                wrongRow.Inlines.Add(new System.Windows.Documents.Run(selectedMeaning) { Foreground = Hex(t.DangerFg) });
                sp.Children.Add(wrongRow);

                card.Child = sp;
                QuizMissedPanel.Children.Add(card);
            }
        }
        else
        {
            QuizFinalSubText.Text = batchCompleted
                ? (committedIgnores > 0
                    ? $"สอบผ่านครบทุกคำแล้ว! (บันทึกซ่อนคำที่เลือกไว้ {committedIgnores} คำถาวรในชุดถัดไป)"
                    : "สอบผ่านครบทุกคำแล้ว! สามารถกดเริ่มชุดใหม่ได้เลย")
                : "ตอบถูกครบทุกข้อในรอบนี้! (กลับไปอ่านคำที่เหลือให้ครบเพื่อเริ่มชุดใหม่)";
            QuizFinalSubText.Foreground = Hex(t.SuccessFg);
        }
    }

    private void SpeakBtn_Click(object sender, RoutedEventArgs e) => _app.Speak(_questions[_index].Word);

    private void NewBatch_Click(object sender, RoutedEventArgs e)
    {
        _store.StartNewDailyBatch();
        Close();
        _app.RefreshMainPopup(selectFirstUnread: true, applySettings: false);
    }

    private void CloseQuiz_Click(object sender, RoutedEventArgs e) => Close();
}
