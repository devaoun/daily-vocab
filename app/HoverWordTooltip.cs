using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace DailyVocab;

public sealed class HoverWordTooltip
{
    private readonly Popup _popup;
    private readonly Border _card;
    private readonly TextBlock _wordText;
    private readonly TextBlock _readingText;
    private readonly TextBlock _meaningText;
    private string _activeWord = "";

    private static MediaBrush Hex(string hex) => new SolidBrush((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    public HoverWordTooltip()
    {
        var font = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle);
        _wordText = new TextBlock { Foreground = Hex("#38BDF8"), FontSize = 15, FontWeight = FontWeights.Bold, FontFamily = font };
        _readingText = new TextBlock { Foreground = Hex("#FDE68A"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, FontFamily = font, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(7, 0, 0, 1) };
        _meaningText = new TextBlock { Foreground = Hex("#F1F5F9"), FontSize = 13.5, FontFamily = font, TextWrapping = TextWrapping.Wrap, MaxWidth = 280, Margin = new Thickness(0, 3, 0, 0) };

        var header = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        header.Children.Add(_wordText);
        header.Children.Add(_readingText);

        var body = new StackPanel();
        body.Children.Add(header);
        body.Children.Add(_meaningText);

        _card = new Border
        {
            Background = Hex("#0F172A"),
            BorderBrush = Hex("#334155"),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(6),
            IsHitTestVisible = false,
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Opacity = 0.6 },
            Child = body
        };

        _popup = new Popup
        {
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Placement = PlacementMode.Mouse,
            HorizontalOffset = 6,
            VerticalOffset = 8,
            StaysOpen = true,
            Child = _card
        };
    }

    public void Show(DataStore store, UIElement placementTarget, string rawWord)
    {
        var clean = rawWord.Trim('\'', '’', '-', '"');
        if (string.IsNullOrWhiteSpace(clean)) return;

        _activeWord = clean;
        _popup.PlacementTarget = placementTarget;

        var t = DataStore.CurrentTheme;
        _card.Background = DataStore.MakeBrush(t.Card);
        _card.BorderBrush = DataStore.MakeBrush(t.Border);
        _wordText.Foreground = DataStore.MakeBrush(t.Accent);
        _readingText.Foreground = DataStore.MakeBrush(t.Highlight);
        _meaningText.Foreground = DataStore.MakeBrush(t.Text);

        var local = store.LookupWordLocal(clean);
        if (local is not null)
        {
            _wordText.Text = clean;
            _readingText.Text = string.IsNullOrWhiteSpace(local.ReadingTh) ? "" : $"({local.ReadingTh})";
            _meaningText.Text = local.MeaningTh;
            _popup.IsOpen = true;
            return;
        }

        _wordText.Text = clean;
        _readingText.Text = "";
        _meaningText.Text = "กำลังแปล...";
        _popup.IsOpen = true;

        _ = Task.Run(async () =>
        {
            var th = await store.TranslateSingleWordAsync(clean);
            placementTarget.Dispatcher.Invoke(() =>
            {
                if (_popup.IsOpen && _activeWord.Equals(clean, StringComparison.OrdinalIgnoreCase))
                    _meaningText.Text = string.IsNullOrWhiteSpace(th) ? "ไม่พบคำแปล" : th;
            });
        });
    }

    public void Hide()
    {
        _activeWord = "";
        _popup.IsOpen = false;
    }
}
