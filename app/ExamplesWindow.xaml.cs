using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace DailyVocab;

public partial class ExamplesWindow : Window
{
    private readonly DataStore _store;
    private readonly App _app;
    private readonly HoverWordTooltip _hoverTip = new();
    private string _popoverWord = "";

    private static MediaBrush Hex(string hex) => new SolidBrush((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    public ExamplesWindow(DataStore store, App app, VocabItem word, List<ExtraExample> extras, bool topmost)
    {
        InitializeComponent();
        _store = store;
        _app = app;
        Topmost = topmost;

        WordTitleText.Text = word.Word;
        DataStore.ApplyLevelBadge(LevelBadge, LevelText, word.Level,
            _store.GetSettings().ShowLevelBadge, _store.GetLevelCount(word.Level));
        ReadingText.Text = string.IsNullOrWhiteSpace(word.ReadingTh) ? "" : word.ReadingTh;
        MeaningHeaderText.Text = word.MeaningTh;

        var all = new List<(string En, string Th)> { (word.Example, word.ExampleTh) };
        foreach (var ex in extras.Take(2))
            all.Add((ex.En, ex.Th));

        var cards = new List<Border>();
        for (int i = 0; i < all.Count; i++)
        {
            var card = BuildSentenceCard(i + 1, all[i].En, all[i].Th, word.Word);
            cards.Add(card);
            SentencesPanel.Children.Add(card);
        }

        DataStore.ApplyStyleToSurface(
            RootBorder, MainContentGrid, ThemeOrnamentLayer,
            cards.ToArray(), "DAILY VOCAB  •  EXAMPLES", "examples.sh");

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && e.OriginalSource is not Run)
                DragMove();
        };

        Closed += (_, _) => _hoverTip.Hide();
        Deactivated += (_, _) => _hoverTip.Hide();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };
    }

    private Border BuildSentenceCard(int index, string en, string th, string targetWord)
    {
        var font = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle);
        var res = System.Windows.Application.Current?.Resources;
        var cardBrush = res?["ThemeCardBrush"] as MediaBrush ?? Hex("#0F172A");
        var bgBrush = res?["ThemeBgBrush"] as MediaBrush ?? Hex("#1E293B");
        var accentBrush = res?["ThemeAccentBrush"] as MediaBrush ?? Hex("#38BDF8");
        var textBrush = res?["ThemeTextBrush"] as MediaBrush ?? Hex("#F1F5F9");
        var mutedBrush = res?["ThemeMutedBrush"] as MediaBrush ?? Hex("#94A3B8");

        var card = new Border
        {
            Background = cardBrush,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var root = new StackPanel();

        var topRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badge = new Border
        {
            Background = bgBrush,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 2, 8, 2),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        badge.Child = new TextBlock
        {
            Text = $"ประโยคที่ {index}",
            Foreground = accentBrush,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            FontFamily = font
        };
        topRow.Children.Add(badge);

        var spkBtn = new System.Windows.Controls.Button
        {
            Padding = new Thickness(10, 4, 10, 4),
            Background = bgBrush,
            Foreground = textBrush,
            BorderThickness = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            FontFamily = font,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "ฟังเสียงประโยคนี้"
        };
        var spkContent = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var vb = new Viewbox { Width = 13, Height = 13, Margin = new Thickness(0, 0, 5, 0) };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new Path
        {
            Fill = textBrush,
            Data = Geometry.Parse("M3,9V15H7L12,20V4L7,9H3M16.5,12C16.5,10.23 15.48,8.71 14,7.97V16.02C15.48,15.29 16.5,13.77 16.5,12M14,3.23V5.29C16.89,6.15 19,8.83 19,12C19,15.17 16.89,17.85 14,18.71V20.77C18.01,19.86 21,16.28 21,12C21,7.72 18.01,4.14 14,3.23Z")
        });
        vb.Child = canvas;
        spkContent.Children.Add(vb);
        spkContent.Children.Add(new TextBlock { Text = "ฟังเสียง", VerticalAlignment = VerticalAlignment.Center });
        spkBtn.Content = spkContent;
        spkBtn.Click += (_, _) => _app.Speak(en);
        Grid.SetColumn(spkBtn, 1);
        topRow.Children.Add(spkBtn);
        root.Children.Add(topRow);

        var enTb = new TextBlock
        {
            Foreground = textBrush,
            FontSize = 16.5,
            FontWeight = FontWeights.SemiBold,
            FontFamily = font,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 24
        };
        MainPopup.BuildInteractiveExample(enTb, en, targetWord, ShowWordPopover,
            word => _hoverTip.Show(_store, enTb, word),
            () => _hoverTip.Hide());
        root.Children.Add(enTb);

        if (!string.IsNullOrWhiteSpace(th))
        {
            root.Children.Add(new TextBlock
            {
                Text = th,
                Foreground = mutedBrush,
                FontSize = 14.5,
                FontFamily = font,
                Padding = new Thickness(0, 3, 0, 3),
                LineHeight = 24,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        card.Child = root;
        return card;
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

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
