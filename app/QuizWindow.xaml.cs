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
    private List<VocabItem> _missed = [];
    private int _index;
    private int _score;
    private int _wrongCount;
    private int _selectedIndex = -1;
    private bool _answered;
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
        QuizResultPanel.Visibility = Visibility.Collapsed;
        QuizQuestionPanel.Visibility = Visibility.Visible;
        LoadQuestion();
    }

    private void LoadQuestion()
    {
        var q = _questions[_index];
        _answered = false;
        _selectedIndex = -1;
        QuizProgressText.Text = $"ข้อ {_index + 1} / {_questions.Count}";
        QuizScoreText.Text = $"ถูก: {_score}  |  ผิด: {_wrongCount}";
        QuizWordText.Text = q.Word;
        QuizFeedbackText.Text = "คลิกเลือกคำตอบ แล้วกดยืนยัน";
        QuizFeedbackText.Foreground = Hex("#94A3B8");
        QuizActionBtn.Content = "ยืนยันคำตอบ";
        QuizActionBtn.Background = Hex("#334155");
        QuizActionBtn.Foreground = Hex("#94A3B8");

        var options = new List<VocabItem> { q };
        options.AddRange(_store.GetDistractors(q, 3));
        options = options.OrderBy(_ => _rng.Next()).ToList();

        for (int k = 0; k < options.Count && k < 4; k++)
        {
            _choiceTxts[k].Text = options[k].MeaningTh;
            _choiceBtns[k].Cursor = System.Windows.Input.Cursors.Hand;
            _choiceBtns[k].Background = Hex("#0F172A");
            _choiceBtns[k].BorderBrush = Hex("#334155");
            if (options[k].Id == q.Id) _correctIndex = k;
        }
    }

    private void ChoiceBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_answered || sender is not System.Windows.Controls.Button btn) return;
        if (!int.TryParse(btn.Tag?.ToString(), out int picked)) return;

        _selectedIndex = picked;
        for (int k = 0; k < 4; k++)
        {
            _choiceBtns[k].Background = Hex(k == picked ? "#1E3A8A" : "#0F172A");
            _choiceBtns[k].BorderBrush = Hex(k == picked ? "#38BDF8" : "#334155");
        }
        QuizFeedbackText.Text = $"เลือกข้อ {picked + 1} แล้ว — กดยืนยันคำตอบ";
        QuizFeedbackText.Foreground = Hex("#38BDF8");
        QuizActionBtn.Background = Hex("#0284C7");
        QuizActionBtn.Foreground = Hex("#FFFFFF");
    }

    private void ActionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_answered)
        {
            if (_selectedIndex < 0)
            {
                QuizFeedbackText.Text = "กรุณาเลือกคำตอบก่อนกดยืนยันครับ";
                QuizFeedbackText.Foreground = Hex("#FDE68A");
                return;
            }

            _answered = true;
            var cur = _questions[_index];
            foreach (var b in _choiceBtns) b.Cursor = System.Windows.Input.Cursors.Arrow;

            _choiceBtns[_correctIndex].Background = Hex("#065F46");
            _choiceBtns[_correctIndex].BorderBrush = Hex("#10B981");

            if (_selectedIndex == _correctIndex)
            {
                _score++;
                _store.UpdateQuizWordResult(cur.Id, true);
                QuizFeedbackText.Text = "ถูกต้อง!";
                QuizFeedbackText.Foreground = Hex("#6EE7B7");
            }
            else
            {
                _wrongCount++;
                _choiceBtns[_selectedIndex].Background = Hex("#7F1D1D");
                _choiceBtns[_selectedIndex].BorderBrush = Hex("#EF4444");
                _missed.Add(cur);
                _store.UpdateQuizWordResult(cur.Id, false);
                QuizFeedbackText.Text = "ยังไม่ถูก — คำนี้จะถูกเก็บไว้ทบทวน";
                QuizFeedbackText.Foreground = Hex("#FCA5A5");
            }

            QuizScoreText.Text = $"ถูก: {_score}  |  ผิด: {_wrongCount}";
            QuizActionBtn.Content = _index == _questions.Count - 1 ? "ดูผลคะแนน" : "ข้อถัดไป ▶";
            QuizActionBtn.Background = Hex("#0284C7");
            QuizActionBtn.Foreground = Hex("#FFFFFF");
        }
        else
        {
            _index++;
            if (_index >= _questions.Count) ShowResults();
            else LoadQuestion();
        }
    }

    private void ShowResults()
    {
        QuizQuestionPanel.Visibility = Visibility.Collapsed;
        QuizResultPanel.Visibility = Visibility.Visible;
        int total = _questions.Count;
        int committedIgnores = _store.CommitPendingIgnores(_questions.Select(q => q.Id));
        QuizFinalScoreText.Text = $"คุณได้ {_score} / {total} คะแนน";

        QuizMissedPanel.Children.Clear();
        QuizRetestMissedBtn.Visibility = Visibility.Collapsed;
        QuizNewBatchBtn.Visibility = Visibility.Collapsed;

        if (_missed.Count > 0)
        {
            QuizFinalSubText.Text = $"ยังมีคำที่ตอบผิด {_missed.Count} คำ — ทบทวนความหมายที่ถูกต้องแล้วกดสอบซ้ำได้ครับ";
            QuizFinalSubText.Foreground = Hex("#FCA5A5");
            QuizRetestText.Text = $"สอบซ้ำคำที่ผิด ({_missed.Count})";
            QuizRetestMissedBtn.Visibility = Visibility.Visible;

            foreach (var mw in _missed)
            {
                var card = new Border
                {
                    Background = Hex("#450A0A"),
                    BorderBrush = Hex("#EF4444"),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = $"{mw.Word}  ({mw.ReadingTh})",
                    Foreground = Hex("#FECACA"),
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI")
                });
                sp.Children.Add(new TextBlock
                {
                    Text = $"ความหมายที่ถูกต้อง: {mw.MeaningTh}",
                    Foreground = Hex("#F8FAFC"),
                    FontSize = 14,
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                });
                card.Child = sp;
                QuizMissedPanel.Children.Add(card);
            }
        }
        else
        {
            var stNow = _store.GetActiveState();
            if (DataStore.TestBatchCompleted(stNow))
            {
                QuizFinalSubText.Text = committedIgnores > 0
                    ? $"สอบผ่านครบทุกคำแล้ว! (บันทึกซ่อนคำที่เลือกไว้ {committedIgnores} คำถาวรในชุดถัดไป)"
                    : "สอบผ่านครบทุกคำแล้ว! สามารถกดเริ่มชุดใหม่ได้เลย";
                QuizFinalSubText.Foreground = Hex("#6EE7B7");
                QuizNewBatchBtn.Visibility = Visibility.Visible;
            }
            else
            {
                QuizFinalSubText.Text = "ตอบถูกครบทุกข้อในรอบนี้! (กลับไปอ่านคำที่เหลือให้ครบเพื่อเริ่มชุดใหม่)";
                QuizFinalSubText.Foreground = Hex("#6EE7B7");
            }
        }
    }

    private void SpeakBtn_Click(object sender, RoutedEventArgs e) => _app.Speak(_questions[_index].Word);
    private void RetestMissed_Click(object sender, RoutedEventArgs e) => StartRound([.. _missed]);
    private void RetryAll_Click(object sender, RoutedEventArgs e) => StartRound(_originalWords);

    private void NewBatch_Click(object sender, RoutedEventArgs e)
    {
        _store.StartNewDailyBatch();
        Close();
        _app.RefreshMainPopup(selectFirstUnread: true, applySettings: false);
    }

    private void CloseQuiz_Click(object sender, RoutedEventArgs e) => Close();
}
