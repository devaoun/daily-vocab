using System.Windows;
using System.Windows.Input;
using MediaColor = System.Windows.Media.Color;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace DailyVocab;

public partial class AppModal : Window
{
    public enum ModalKind { Info, Confirm, Warning }

    private bool _confirmed;

    private static SolidBrush Hex(string hex) => new((MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    private AppModal(Window? owner, string title, string message, ModalKind kind, string okText, string cancelText)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        OkBtn.Content = okText;
        CancelBtn.Content = cancelText;

        var t = DataStore.CurrentTheme;
        if (kind == ModalKind.Confirm)
        {
            CancelBtn.Visibility = Visibility.Visible;
            IconGlyph.Text = "?";
            IconBadge.Background = DataStore.MakeBrush(t.WarnBg);
            IconGlyph.Foreground = DataStore.MakeBrush(t.WarnFg);
        }
        else if (kind == ModalKind.Warning)
        {
            IconGlyph.Text = "!";
            IconBadge.Background = DataStore.MakeBrush(t.DangerBg);
            IconGlyph.Foreground = DataStore.MakeBrush(t.DangerFg);
            OuterBorder.BorderBrush = Hex("#EF4444");
            OkBtn.Background = Hex("#DC2626");
            OkBtn.Foreground = Hex("#FFFFFF");
        }

        if (owner is not null && owner.IsLoaded && owner.IsVisible)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { _confirmed = true; Close(); e.Handled = true; }
            else if (e.Key == Key.Escape) { _confirmed = false; Close(); e.Handled = true; }
        };
    }

    private void OkBtn_Click(object sender, RoutedEventArgs e)
    {
        _confirmed = true;
        Close();
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        _confirmed = false;
        Close();
    }

    public static bool? ShowWithBlur(Window dialog, Window? owner)
    {
        DataStore.ApplyDialogScale(dialog);
        if (owner is not null && owner.IsLoaded && owner.IsVisible)
        {
            UIElement? target = owner.Content is System.Windows.Controls.Border b && b.Child is not null
                ? b.Child
                : owner.Content as UIElement;
            if (target is not null)
            {
                var prevEffect = target.Effect;
                var prevOpacity = target.Opacity;
                target.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 12 };
                target.Opacity = 0.45;
                try
                {
                    return dialog.ShowDialog();
                }
                finally
                {
                    target.Effect = prevEffect;
                    target.Opacity = prevOpacity;
                }
            }
        }
        return dialog.ShowDialog();
    }

    public sealed record StatHero(string Label, string MainValue, string BadgeText, double ProgressRatio, string? SubValue = null, string? SubValueColorHex = null);
    public sealed record StatRow(string Label, string Value, string BgHex, string FgHex, bool DividerBefore = false, object? BadgeToolTip = null);

    public static void ShowStats(Window? owner, string title, IReadOnlyList<StatRow> rows, StatHero? hero = null, string okText = "ตกลง", string? footerNote = null)
    {
        var modal = new AppModal(owner, title, string.Empty, ModalKind.Info, okText, "ยกเลิก") { Width = 470 };
        modal.MessageText.Visibility = Visibility.Collapsed;
        modal.StatsPanel.Visibility = Visibility.Visible;

        if (hero is not null)
        {
            var heroGrid = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 8) };
            heroGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

            var leftStack = new System.Windows.Controls.StackPanel();
            var lbl = new System.Windows.Controls.TextBlock
            {
                Text = hero.Label,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle)
            };
            lbl.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeMutedBrush");

            var mainVal = new System.Windows.Controls.TextBlock
            {
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle),
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            mainVal.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeTextBrush");
            mainVal.Inlines.Add(new System.Windows.Documents.Run(hero.MainValue));
            if (!string.IsNullOrEmpty(hero.SubValue))
            {
                var subRun = new System.Windows.Documents.Run($"  {hero.SubValue}")
                {
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold
                };
                if (!string.IsNullOrEmpty(hero.SubValueColorHex))
                    subRun.Foreground = DataStore.MakeBrush(hero.SubValueColorHex);
                else
                    subRun.SetResourceReference(System.Windows.Documents.Run.ForegroundProperty, "ThemeMutedBrush");
                mainVal.Inlines.Add(subRun);
            }

            leftStack.Children.Add(lbl);
            leftStack.Children.Add(mainVal);
            System.Windows.Controls.Grid.SetColumn(leftStack, 0);

            var pctBadge = new System.Windows.Controls.Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4, 10, 4),
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            pctBadge.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ThemeAccentBrush");
            var pctText = new System.Windows.Controls.TextBlock
            {
                Text = hero.BadgeText,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle)
            };
            pctText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeAccentFgBrush");
            pctBadge.Child = pctText;
            System.Windows.Controls.Grid.SetColumn(pctBadge, 1);

            heroGrid.Children.Add(leftStack);
            heroGrid.Children.Add(pctBadge);
            modal.StatsPanel.Children.Add(heroGrid);

            double clamped = Math.Clamp(hero.ProgressRatio, 0.0, 1.0);
            var barTrack = new System.Windows.Controls.Grid { Height = 6, Margin = new Thickness(0, 0, 0, 10) };
            var trackBg = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(3) };
            trackBg.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ThemeBorderBrush");
            barTrack.Children.Add(trackBg);

            var barGrid = new System.Windows.Controls.Grid();
            barGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(clamped, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1.0 - clamped, GridUnitType.Star) });
            var fill = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(3) };
            fill.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ThemeAccentBrush");
            if (clamped <= 0) fill.Visibility = Visibility.Collapsed;
            System.Windows.Controls.Grid.SetColumn(fill, 0);
            barGrid.Children.Add(fill);
            barTrack.Children.Add(barGrid);
            modal.StatsPanel.Children.Add(barTrack);

            var heroSep = new System.Windows.Controls.Border { Height = 1, Margin = new Thickness(0, 0, 0, 8) };
            heroSep.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ThemeBorderBrush");
            modal.StatsPanel.Children.Add(heroSep);
        }

        foreach (var row in rows)
        {
            if (row.DividerBefore)
            {
                var sep = new System.Windows.Controls.Border
                {
                    Height = 1,
                    Margin = new Thickness(0, 8, 0, 8)
                };
                sep.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ThemeBorderBrush");
                modal.StatsPanel.Children.Add(sep);
            }

            var grid = new System.Windows.Controls.Grid { Margin = new Thickness(0, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

            var badge = new System.Windows.Controls.Border
            {
                Background = DataStore.MakeBrush(row.BgHex),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 3, 9, 3),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                ToolTip = row.BadgeToolTip
            };
            if (row.BadgeToolTip is not null)
                badge.Cursor = System.Windows.Input.Cursors.Help;
            badge.Child = new System.Windows.Controls.TextBlock
            {
                Text = row.Label,
                Foreground = DataStore.MakeBrush(row.FgHex),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle)
            };
            System.Windows.Controls.Grid.SetColumn(badge, 0);

            var val = new System.Windows.Controls.TextBlock
            {
                Text = row.Value,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle),
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(12, 0, 0, 0)
            };
            val.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeTextBrush");
            System.Windows.Controls.Grid.SetColumn(val, 1);

            grid.Children.Add(badge);
            grid.Children.Add(val);
            modal.StatsPanel.Children.Add(grid);
        }

        if (!string.IsNullOrWhiteSpace(footerNote))
        {
            var note = new System.Windows.Controls.TextBlock
            {
                Text = footerNote,
                FontSize = 11.5,
                FontFamily = DataStore.GetStyleFontFamily(DataStore.CurrentUiStyle),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            note.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeMutedBrush");
            modal.StatsPanel.Children.Add(note);
        }

        ShowWithBlur(modal, owner);
    }

    public static void ShowInfo(Window? owner, string title, string message, ModalKind kind = ModalKind.Info, string okText = "ตกลง")
    {
        ShowWithBlur(new AppModal(owner, title, message, kind, okText, "ยกเลิก"), owner);
    }

    public static bool Confirm(Window? owner, string title, string message, string okText = "ยืนยัน", string cancelText = "ยกเลิก")
    {
        var modal = new AppModal(owner, title, message, ModalKind.Confirm, okText, cancelText);
        ShowWithBlur(modal, owner);
        return modal._confirmed;
    }

    public static (bool Confirmed, bool OptionChecked) ConfirmWithOption(
        Window? owner, string title, string message, string optionText, bool initialChecked,
        string okText = "ยืนยัน", string cancelText = "ยกเลิก")
    {
        var modal = new AppModal(owner, title, message, ModalKind.Confirm, okText, cancelText);
        modal.OptionCheckText.Text = optionText;
        modal.OptionCheck.IsChecked = initialChecked;
        modal.OptionCheck.Visibility = Visibility.Visible;
        ShowWithBlur(modal, owner);
        return (modal._confirmed, modal.OptionCheck.IsChecked == true);
    }
}
