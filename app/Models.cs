using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DailyVocab;

public sealed class VocabItem
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("word")] public string Word { get; set; } = "";
    [JsonPropertyName("reading_th")] public string ReadingTh { get; set; } = "";
    [JsonPropertyName("phonetic")] public string Phonetic { get; set; } = "";
    [JsonPropertyName("pos")] public string Pos { get; set; } = "";
    [JsonPropertyName("meaning_th")] public string MeaningTh { get; set; } = "";
    [JsonPropertyName("example")] public string Example { get; set; } = "";
    [JsonPropertyName("example_th")] public string ExampleTh { get; set; } = "";
    [JsonPropertyName("extra_examples")] public List<ExtraExample> ExtraExamples { get; set; } = [];
}

public sealed record ExtraExample(
    [property: JsonPropertyName("en")] string En,
    [property: JsonPropertyName("th")] string Th);

public sealed record ThemeSpec(
    string Id, string Name, string Desc,
    string Bg, string Card, string Border,
    string BtnBg, string BtnFg,
    string Accent, string AccentFg,
    string Text, string Muted, string Highlight,
    string SuccessBg, string SuccessFg,
    string WarnBg, string WarnFg,
    string DangerBg, string DangerFg,
    string HoverBg)
{
    public bool IsLight => DataStore.IsLightHex(Bg);
}

public static class ThemePresets
{
    public static readonly ThemeSpec[] All =
    [
        new("ocean", "Ocean Slate", "โทนน้ำเงินเข้มคลาสสิก (ค่าเริ่มต้น)",
            "#1E293B", "#0F172A", "#334155",
            "#334155", "#F8FAFC",
            "#0284C7", "#FFFFFF",
            "#F8FAFC", "#94A3B8", "#FDE68A",
            "#064E3B", "#6EE7B7",
            "#78350F", "#FDE68A",
            "#2D1116", "#FCA5A5",
            "#1E3A8A"),
        new("midnight", "Midnight Dark", "โทนมืดสนิท คมชัด สบายตา",
            "#111827", "#030712", "#1F2937",
            "#1F2937", "#F9FAFB",
            "#2563EB", "#FFFFFF",
            "#F9FAFB", "#9CA3AF", "#FCD34D",
            "#064E3B", "#6EE7B7",
            "#78350F", "#FDE68A",
            "#2D1116", "#FCA5A5",
            "#1E3A8A"),
        new("emerald", "Forest Emerald", "โทนเขียวมรกต สดชื่น มีสมาธิ",
            "#13221D", "#0A1511", "#1E3A2F",
            "#1E3A2F", "#ECFDF5",
            "#059669", "#FFFFFF",
            "#ECFDF5", "#86EFAC", "#FDE68A",
            "#065F46", "#A7F3D0",
            "#78350F", "#FDE68A",
            "#2D1116", "#FCA5A5",
            "#064E3B"),
        new("teal", "Deep Teal", "โทนเขียวอมฟ้า สุขุม สบายตา",
            "#0F2429", "#08171B", "#1D4048",
            "#16363E", "#F0FDFA",
            "#0D9488", "#FFFFFF",
            "#F0FDFA", "#81B3B0", "#FDE68A",
            "#064E3B", "#6EE7B7",
            "#78350F", "#FDE68A",
            "#2D1116", "#FCA5A5",
            "#134E4A"),
        new("indigo", "Royal Indigo", "โทนม่วงคราม นุ่มนวล ดูพรีเมียม",
            "#1B192B", "#11101C", "#312E4A",
            "#312E4A", "#F5F3FF",
            "#7C3AED", "#FFFFFF",
            "#F5F3FF", "#A1A1AA", "#FDE68A",
            "#064E3B", "#6EE7B7",
            "#78350F", "#FDE68A",
            "#2D1116", "#FCA5A5",
            "#4C1D95"),
        new("crimson", "Velvet Crimson", "โทนแดงเบอร์กันดี เข้มขรึม มีพลัง",
            "#241418", "#160B0E", "#45232B",
            "#381C23", "#FFF1F2",
            "#E11D48", "#FFFFFF",
            "#FFF1F2", "#C99DA6", "#FDE68A",
            "#064E3B", "#6EE7B7",
            "#78350F", "#FDE68A",
            "#4C0519", "#FDA4AF",
            "#881337"),
        new("amber", "Warm Espresso", "โทนน้ำตาล-อำพัน อบอุ่น ลดแสงจ้า",
            "#231A14", "#16100C", "#443328",
            "#36281F", "#FEF3C7",
            "#D97706", "#FFFFFF",
            "#FFFBEB", "#C4A88B", "#FCD34D",
            "#064E3B", "#6EE7B7",
            "#78350F", "#FDE68A",
            "#2D1116", "#FCA5A5",
            "#78350F"),
        new("light", "Clean Light", "โทนขาวสว่างสะอาดตา อ่านง่ายตอนกลางวัน",
            "#F1F5F9", "#FFFFFF", "#CBD5E1",
            "#E2E8F0", "#1E293B",
            "#0284C7", "#FFFFFF",
            "#0F172A", "#64748B", "#B45309",
            "#DCFCE7", "#166534",
            "#FEF3C7", "#92400E",
            "#FEE2E2", "#991B1B",
            "#DBEAFE"),
        new("cream_note", "Warm Paper", "สีกระดาษสมุดโน้ตครีมนวล ถนอมสายตา",
            "#F4EBD5", "#FCF7EA", "#D3C2A3",
            "#E6DAC0", "#3A2618",
            "#8B2635", "#FFFDF8",
            "#2A1C11", "#7A634E", "#9A3412",
            "#DCECE0", "#1E5631",
            "#F3E2C0", "#7C4A03",
            "#F5D6D3", "#8B1E1E",
            "#EDE0C8"),
        new("sticky_note", "Sticky Note", "สีกระดาษโน้ตเหลืองพาสเทล สดใสเหมือนสมุดจด",
            "#FEF9C3", "#FEFCE8", "#E2D48B",
            "#F3E8A6", "#3F3412",
            "#CA8A04", "#FFFFFF",
            "#2E2408", "#786730", "#9A3412",
            "#DCFCE7", "#166534",
            "#FFEDD5", "#9A3412",
            "#FEE2E2", "#991B1B",
            "#FEF08A"),
        new("nord", "Nordic Frost", "โทนฟ้าเทาหม่นสไตล์นอร์ดิก นุ่มนวล อ่านนานไม่ล้าตา",
            "#2E3440", "#242933", "#434C5E",
            "#3B4252", "#ECEFF4",
            "#5E81AC", "#FFFFFF",
            "#ECEFF4", "#A5B1C2", "#EBCB8B",
            "#1E3A2F", "#A3BE8C",
            "#4C3A1E", "#EBCB8B",
            "#3B1D22", "#FCA5A5",
            "#4C566A"),
        new("plum", "Twilight Plum", "โทนม่วงพลัมเข้มละมุนตา ดูทันสมัย",
            "#1E1B2E", "#151221", "#363052",
            "#2C2644", "#F3E8FF",
            "#A855F7", "#FFFFFF",
            "#F5F3FF", "#B5A8D5", "#FDE68A",
            "#064E3B", "#6EE7B7",
            "#78350F", "#FDE68A",
            "#3B1124", "#FDA4AF",
            "#4C1D95"),
        new("sakura", "Sakura Pastel", "โทนชมพูซากุระพาสเทล น่ารัก สดใส อ่านสบาย",
            "#FDF2F8", "#FFFFFF", "#FBCFE8",
            "#FCE7F3", "#500724",
            "#DB2777", "#FFFFFF",
            "#3B0722", "#9D174D", "#B45309",
            "#DCFCE7", "#166534",
            "#FEF3C7", "#92400E",
            "#FFE4E6", "#9F1239",
            "#FCE7F3"),
        new("matcha", "Matcha Latte", "โทนเขียวมัทฉะอ่อนสบายตา สไตล์สมุดโน้ตญี่ปุ่น",
            "#ECF3EB", "#F8FBF7", "#BDD2BC",
            "#DCE8DA", "#1A2E1C",
            "#2F6B3F", "#FFFFFF",
            "#172819", "#4E6B52", "#9A3412",
            "#D1FAE5", "#065F46",
            "#FEF3C7", "#92400E",
            "#FEE2E2", "#991B1B",
            "#D7E8D5")
    ];

    public static ThemeSpec Get(string? id) =>
        All.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}

public sealed class AppSettings
{
    [JsonPropertyName("interval_minutes")] public int IntervalMinutes { get; set; } = 60;
    [JsonPropertyName("words_per_day")] public int WordsPerDay { get; set; } = 1;
    [JsonPropertyName("auto_speak")] public bool AutoSpeak { get; set; } = false;
    [JsonPropertyName("speech_rate")] public int SpeechRate { get; set; } = -2;
    [JsonPropertyName("window_position")] public string WindowPosition { get; set; } = "CenterScreen";
    [JsonPropertyName("font_scale")] public string FontScale { get; set; } = "Large";
    [JsonPropertyName("topmost")] public bool Topmost { get; set; } = true;
    [JsonPropertyName("remind_until_quiz_done")] public bool RemindUntilQuizDone { get; set; } = true;
    [JsonPropertyName("theme_id")] public string ThemeId { get; set; } = "sticky_note";
    [JsonPropertyName("ui_style")] public string UiStyle { get; set; } = "notebook";
}

public sealed class AppState
{
    [JsonPropertyName("current_word_id")] public int CurrentWordId { get; set; }
    [JsonPropertyName("current_date")] public string CurrentDate { get; set; } = "";
    [JsonPropertyName("is_read")] public bool IsRead { get; set; }
    [JsonPropertyName("read_ids")] public List<int> ReadIds { get; set; } = [];
    [JsonPropertyName("today_read_ids")] public List<int> TodayReadIds { get; set; } = [];
    [JsonPropertyName("today_word_ids")] public List<int> TodayWordIds { get; set; } = [];
    [JsonPropertyName("review_queue_ids")] public List<int> ReviewQueueIds { get; set; } = [];
    [JsonPropertyName("quiz_passed_ids")] public List<int> QuizPassedIds { get; set; } = [];
    [JsonPropertyName("quiz_missed_ids")] public List<int> QuizMissedIds { get; set; } = [];
    [JsonPropertyName("quiz_done_date")] public string QuizDoneDate { get; set; } = "";
    [JsonPropertyName("batch_quiz_done")] public bool BatchQuizDone { get; set; }
    [JsonPropertyName("ignored_ids")] public List<int> IgnoredIds { get; set; } = [];
    [JsonPropertyName("pending_ignore_ids")] public List<int> PendingIgnoreIds { get; set; } = [];
    [JsonPropertyName("total_wrong_answers")] public int TotalWrongAnswers { get; set; }
    [JsonPropertyName("ever_missed_ids")] public List<int> EverMissedIds { get; set; } = [];
}

public sealed class DataStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("DailyVocab/1.0");
        return c;
    }

    public string BaseDir { get; }
    public string VocabPath { get; }
    public string StatePath { get; }
    public string SettingsPath { get; }
    public string CachePath { get; }
    public string ExtraCachePath { get; }
    public string WordCachePath { get; }
    public string StartupShortcutPath { get; }
    public string ExePath { get; }

    public List<VocabItem> VocabList { get; }
    public Dictionary<int, VocabItem> VocabById { get; }
    public Dictionary<string, VocabItem> VocabByWord { get; }
    private readonly Dictionary<int, string> _transCache;
    private readonly Dictionary<int, List<ExtraExample>> _extraCache;
    private readonly Dictionary<string, string> _wordCache;
    private readonly Random _rng = new();

    private AppSettings? _cachedSettings;
    private AppState? _cachedState;

    public DataStore(string baseDir)
    {
        BaseDir = baseDir;
        VocabPath = Path.Combine(baseDir, "vocab.json");
        StatePath = Path.Combine(baseDir, "state.json");
        SettingsPath = Path.Combine(baseDir, "settings.json");
        CachePath = Path.Combine(baseDir, "translations_cache.json");
        ExtraCachePath = Path.Combine(baseDir, "extra_examples_cache.json");
        WordCachePath = Path.Combine(baseDir, "word_cache.json");
        StartupShortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "DailyVocab.lnk");
        ExePath = Environment.ProcessPath ?? Path.Combine(baseDir, "DailyVocab.exe");

        var rawVocab = File.ReadAllText(VocabPath, Utf8NoBom);
        VocabList = JsonSerializer.Deserialize<List<VocabItem>>(rawVocab) ?? [];
        VocabById = new Dictionary<int, VocabItem>(VocabList.Count);
        VocabByWord = new Dictionary<string, VocabItem>(VocabList.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var item in VocabList)
        {
            VocabById[item.Id] = item;
            var key = item.Word.Trim();
            if (!VocabByWord.ContainsKey(key)) VocabByWord[key] = item;
        }

        _wordCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(WordCachePath))
        {
            try
            {
                var loadedWc = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(WordCachePath, Utf8NoBom));
                if (loadedWc is not null)
                {
                    foreach (var kv in loadedWc) _wordCache[kv.Key] = kv.Value;
                }
            }
            catch { }
        }

        _transCache = [];
        if (File.Exists(CachePath))
        {
            try
            {
                var rawCache = File.ReadAllText(CachePath, Utf8NoBom);
                var loaded = JsonSerializer.Deserialize<Dictionary<int, string>>(rawCache);
                if (loaded is not null)
                {
                    foreach (var kv in loaded)
                    {
                        _transCache[kv.Key] = kv.Value;
                        if (VocabById.TryGetValue(kv.Key, out var v) &&
                            (string.IsNullOrWhiteSpace(v.ExampleTh) || v.ExampleTh.StartsWith("ความหมายอังกฤษ:")))
                        {
                            v.ExampleTh = kv.Value;
                        }
                    }
                }
            }
            catch { }
        }

        _extraCache = [];
        if (File.Exists(ExtraCachePath))
        {
            try
            {
                var loadedEx = JsonSerializer.Deserialize<Dictionary<int, List<ExtraExample>>>(File.ReadAllText(ExtraCachePath, Utf8NoBom));
                if (loadedEx is not null)
                {
                    foreach (var kv in loadedEx) _extraCache[kv.Key] = kv.Value;
                }
            }
            catch { }
        }
    }

    public AppSettings GetSettings()
    {
        if (_cachedSettings is not null) return _cachedSettings;
        var s = new AppSettings();
        if (File.Exists(SettingsPath))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath, Utf8NoBom));
                if (loaded is not null)
                {
                    if (loaded.IntervalMinutes >= 1) s.IntervalMinutes = loaded.IntervalMinutes;
                    if (loaded.WordsPerDay >= 1) s.WordsPerDay = loaded.WordsPerDay;
                    s.AutoSpeak = loaded.AutoSpeak;
                    s.SpeechRate = loaded.SpeechRate;
                    if (loaded.WindowPosition is "CenterScreen" or "BottomRight" or "TopRight") s.WindowPosition = loaded.WindowPosition;
                    if (loaded.FontScale is "Normal" or "Large" or "ExtraLarge") s.FontScale = loaded.FontScale;
                    s.Topmost = loaded.Topmost;
                    s.RemindUntilQuizDone = loaded.RemindUntilQuizDone;
                    if (!string.IsNullOrWhiteSpace(loaded.ThemeId))
                        s.ThemeId = ThemePresets.Get(loaded.ThemeId).Id;
                    if (loaded.UiStyle is "modern" or "book" or "notebook" or "flashcard" or "newspaper" or "minimal" or "terminal")
                        s.UiStyle = loaded.UiStyle;
                }
            }
            catch { }
        }
        else
        {
            SaveSettings(s);
        }
        _cachedSettings = s;
        CurrentFontScale = s.FontScale;
        CurrentUiStyle = s.UiStyle;
        return s;
    }

    public static ThemeSpec CurrentTheme { get; private set; } = ThemePresets.Get("sticky_note");
    public static string CurrentFontScale { get; private set; } = "Large";
    public static string CurrentUiStyle { get; private set; } = "notebook";

    public static double GetFontScaleFactor(string? fontScale) =>
        fontScale switch { "Normal" => 0.85, "ExtraLarge" => 1.2, _ => 1.0 };

    public static void ApplyDialogScale(System.Windows.Window win)
    {
        double scale = GetFontScaleFactor(CurrentFontScale);
        if (Math.Abs(scale - 1.0) < 0.001) return;

        if (win.Content is System.Windows.FrameworkElement root &&
            root.LayoutTransform is not System.Windows.Media.ScaleTransform)
        {
            root.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
            var work = System.Windows.SystemParameters.WorkArea;
            if (!double.IsNaN(win.Width))
                win.Width = Math.Min(Math.Round(win.Width * scale), work.Width * 0.94);
            if (win.SizeToContent != System.Windows.SizeToContent.Height &&
                win.SizeToContent != System.Windows.SizeToContent.WidthAndHeight &&
                !double.IsNaN(win.Height))
                win.Height = Math.Min(Math.Round(win.Height * scale), work.Height * 0.94);
        }
    }

    public void SaveSettings(AppSettings s)
    {
        _cachedSettings = s;
        CurrentFontScale = s.FontScale;
        CurrentUiStyle = s.UiStyle;
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s, JsonOpts), Utf8NoBom);
        ApplyThemeToResources(s.ThemeId, s.UiStyle);
    }

    public static bool IsLightHex(string hex)
    {
        var c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 150;
    }

    public static System.Windows.Media.Color ColorWithAlpha(string hex, byte alpha)
    {
        var c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        return System.Windows.Media.Color.FromArgb(alpha, c.R, c.G, c.B);
    }

    public static System.Windows.Media.SolidColorBrush MakeBrush(string hex) =>
        new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    public static System.Windows.Media.DrawingBrush MakeRuledPaperBrush(string paperHex, System.Windows.Media.Color lineColor, double lineSpacing = 26)
    {
        var group = new System.Windows.Media.DrawingGroup();
        group.Children.Add(new System.Windows.Media.GeometryDrawing(
            MakeBrush(paperHex), null, new System.Windows.Media.RectangleGeometry(new System.Windows.Rect(0, 0, 10, lineSpacing))));
        group.Children.Add(new System.Windows.Media.GeometryDrawing(
            null, new System.Windows.Media.Pen(new System.Windows.Media.SolidColorBrush(lineColor), 1.0),
            new System.Windows.Media.LineGeometry(new System.Windows.Point(0, lineSpacing - 0.5), new System.Windows.Point(10, lineSpacing - 0.5))));
        return new System.Windows.Media.DrawingBrush(group)
        {
            TileMode = System.Windows.Media.TileMode.Tile,
            Viewport = new System.Windows.Rect(0, 0, 10, lineSpacing),
            ViewportUnits = System.Windows.Media.BrushMappingMode.Absolute
        };
    }

    public static void ApplyStyleToSurface(
        System.Windows.Controls.Border rootBorder,
        System.Windows.FrameworkElement contentHost,
        System.Windows.Controls.Grid ornamentLayer,
        System.Windows.Controls.Border[] cards,
        string editorialLabel = "DAILY VOCAB  •  EDITORIAL EDITION",
        string terminalTag = "daily-vocab.sh")
    {
        var t = CurrentTheme;
        string style = CurrentUiStyle;
        ornamentLayer.Children.Clear();

        if (style == "book")
        {
            rootBorder.CornerRadius = new System.Windows.CornerRadius(4, 14, 14, 4);
            contentHost.Margin = new System.Windows.Thickness(32, 18, 24, 18);

            ornamentLayer.Children.Add(new System.Windows.Controls.Border
            {
                Width = 18,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Background = new System.Windows.Media.LinearGradientBrush(
                    ColorWithAlpha(t.Border, 150),
                    ColorWithAlpha(t.Border, 0),
                    0)
            });
            ornamentLayer.Children.Add(new System.Windows.Shapes.Path
            {
                Data = System.Windows.Media.Geometry.Parse("M 0,0 L 20,0 L 20,34 L 10,25 L 0,34 Z"),
                Fill = MakeBrush(t.Accent),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(126, 0, 0, 0)
            });

            var cardBrush = MakeBrush(t.Card);
            var borderBrush = MakeBrush(t.Border);
            foreach (var card in cards)
            {
                card.CornerRadius = new System.Windows.CornerRadius(6);
                card.BorderThickness = new System.Windows.Thickness(1);
                card.BorderBrush = borderBrush;
                card.Background = cardBrush;
            }
        }
        else if (style == "notebook")
        {
            rootBorder.CornerRadius = new System.Windows.CornerRadius(6, 12, 12, 6);
            contentHost.Margin = new System.Windows.Thickness(44, 18, 24, 18);

            ornamentLayer.Children.Add(new System.Windows.Controls.Border
            {
                Width = 24,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Background = new System.Windows.Media.SolidColorBrush(ColorWithAlpha(t.Border, 70)),
                BorderBrush = MakeBrush(t.Border),
                BorderThickness = new System.Windows.Thickness(0, 0, 1, 0)
            });

            var rings = new System.Windows.Controls.Primitives.UniformGrid
            {
                Rows = 10,
                Columns = 1,
                Width = 28,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new System.Windows.Thickness(0, 22, 0, 22)
            };
            var holeBrush = new System.Windows.Media.SolidColorBrush(ColorWithAlpha(t.Muted, 130));
            var ringBrush = MakeBrush(t.Muted);
            for (int i = 0; i < 10; i++)
            {
                var slot = new System.Windows.Controls.Grid();
                slot.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = 9,
                    Height = 9,
                    Fill = holeBrush,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    Margin = new System.Windows.Thickness(0, 0, 6, 0)
                });
                slot.Children.Add(new System.Windows.Controls.Border
                {
                    Width = 18,
                    Height = 4,
                    CornerRadius = new System.Windows.CornerRadius(2),
                    Background = ringBrush,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                });
                rings.Children.Add(slot);
            }
            ornamentLayer.Children.Add(rings);

            ornamentLayer.Children.Add(new System.Windows.Controls.Border
            {
                Width = 1.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new System.Windows.Thickness(36, 0, 0, 0),
                Background = new System.Windows.Media.SolidColorBrush(ColorWithAlpha("#EF4444", t.IsLight ? (byte)110 : (byte)85))
            });

            var ruledBrush = MakeRuledPaperBrush(t.Card, ColorWithAlpha(t.Border, t.IsLight ? (byte)170 : (byte)100), 26);
            var borderBrush = MakeBrush(t.Border);
            foreach (var card in cards)
            {
                card.CornerRadius = new System.Windows.CornerRadius(6);
                card.BorderThickness = new System.Windows.Thickness(1);
                card.BorderBrush = borderBrush;
                card.Background = ruledBrush;
            }
        }
        else if (style == "flashcard")
        {
            rootBorder.CornerRadius = new System.Windows.CornerRadius(10);
            contentHost.Margin = new System.Windows.Thickness(24, 22, 24, 18);

            ornamentLayer.Children.Add(new System.Windows.Controls.Border
            {
                Height = 6,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Background = MakeBrush(t.Accent)
            });

            var cardBrush = MakeBrush(t.Card);
            var borderBrush = MakeBrush(t.Border);
            foreach (var card in cards)
            {
                card.CornerRadius = new System.Windows.CornerRadius(8);
                card.BorderThickness = new System.Windows.Thickness(1.5);
                card.BorderBrush = borderBrush;
                card.Background = cardBrush;
            }
        }
        else if (style == "newspaper")
        {
            rootBorder.CornerRadius = new System.Windows.CornerRadius(2);
            contentHost.Margin = new System.Windows.Thickness(24, 24, 24, 18);

            ornamentLayer.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = editorialLabel,
                FontFamily = new System.Windows.Media.FontFamily("Georgia"),
                FontSize = 9,
                FontWeight = System.Windows.FontWeights.Bold,
                Foreground = MakeBrush(t.Muted),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(0, 5, 0, 0)
            });
            ornamentLayer.Children.Add(new System.Windows.Controls.Border
            {
                Height = 1.5,
                Background = new System.Windows.Media.SolidColorBrush(ColorWithAlpha(t.Text, 140)),
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(24, 18, 24, 0)
            });

            var cardBrush = MakeBrush(t.Card);
            var borderBrush = MakeBrush(t.Border);
            foreach (var card in cards)
            {
                card.CornerRadius = new System.Windows.CornerRadius(2);
                card.BorderThickness = new System.Windows.Thickness(0, 1, 0, 1);
                card.BorderBrush = borderBrush;
                card.Background = cardBrush;
            }
        }
        else if (style == "minimal")
        {
            rootBorder.CornerRadius = new System.Windows.CornerRadius(20);
            contentHost.Margin = new System.Windows.Thickness(28, 20, 28, 20);

            var flatBrush = MakeBrush(t.Bg);
            var lineBrush = new System.Windows.Media.SolidColorBrush(ColorWithAlpha(t.Border, 120));
            for (int i = 0; i < cards.Length; i++)
            {
                cards[i].CornerRadius = new System.Windows.CornerRadius(0);
                cards[i].BorderThickness = new System.Windows.Thickness(0, i == 0 ? 1 : 0, 0, 1);
                cards[i].BorderBrush = lineBrush;
                cards[i].Background = flatBrush;
            }
        }
        else if (style == "terminal")
        {
            rootBorder.CornerRadius = new System.Windows.CornerRadius(8);
            contentHost.Margin = new System.Windows.Thickness(24, 24, 24, 18);

            var dots = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(14, 7, 0, 0)
            };
            foreach (var hex in new[] { "#EF4444", "#F59E0B", "#10B981" })
            {
                dots.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Fill = MakeBrush(hex),
                    Margin = new System.Windows.Thickness(0, 0, 5, 0)
                });
            }
            dots.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = terminalTag,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 9.5,
                Foreground = MakeBrush(t.Muted),
                Margin = new System.Windows.Thickness(4, -1, 0, 0)
            });
            ornamentLayer.Children.Add(dots);

            var cardBrush = MakeBrush(t.Card);
            var borderBrush = MakeBrush(t.Border);
            foreach (var card in cards)
            {
                card.CornerRadius = new System.Windows.CornerRadius(4);
                card.BorderThickness = new System.Windows.Thickness(1);
                card.BorderBrush = borderBrush;
                card.Background = cardBrush;
            }
        }
        else
        {
            rootBorder.CornerRadius = new System.Windows.CornerRadius(16);
            contentHost.Margin = new System.Windows.Thickness(24, 18, 24, 18);
            var cardBrush = MakeBrush(t.Card);
            foreach (var card in cards)
            {
                card.CornerRadius = new System.Windows.CornerRadius(12);
                card.BorderThickness = new System.Windows.Thickness(0);
                card.BorderBrush = null;
                card.Background = cardBrush;
            }
        }
    }

    public static System.Windows.Media.FontFamily GetStyleFontFamily(string? uiStyle) => uiStyle switch
    {
        "book" => new(new Uri("pack://application:,,,/"), "./Fonts/#Taviraj"),
        "notebook" => new(new Uri("pack://application:,,,/"), "./Fonts/#Mali"),
        "flashcard" => new(new Uri("pack://application:,,,/"), "./Fonts/#Mitr"),
        "newspaper" => new(new Uri("pack://application:,,,/"), "./Fonts/#Sarabun"),
        "minimal" => new(new Uri("pack://application:,,,/"), "./Fonts/#Prompt"),
        "terminal" => new(new Uri("pack://application:,,,/"), "./Fonts/#IBM Plex Sans Thai"),
        _ => new("Segoe UI")
    };

    public static void ApplyThemeToResources(string? themeId, string? uiStyle = null)
    {
        var t = ThemePresets.Get(themeId);
        CurrentTheme = t;
        if (uiStyle is "modern" or "book" or "notebook" or "flashcard" or "newspaper" or "minimal" or "terminal") CurrentUiStyle = uiStyle;
        var app = System.Windows.Application.Current;
        if (app is null) return;
        app.Resources["ThemeBgBrush"] = MakeBrush(t.Bg);
        app.Resources["ThemeCardBrush"] = MakeBrush(t.Card);
        app.Resources["ThemeBorderBrush"] = MakeBrush(t.Border);
        app.Resources["ThemeBtnBgBrush"] = MakeBrush(t.BtnBg);
        app.Resources["ThemeBtnFgBrush"] = MakeBrush(t.BtnFg);
        app.Resources["ThemeAccentBrush"] = MakeBrush(t.Accent);
        app.Resources["ThemeAccentFgBrush"] = MakeBrush(t.AccentFg);
        app.Resources["ThemeTextBrush"] = MakeBrush(t.Text);
        app.Resources["ThemeMutedBrush"] = MakeBrush(t.Muted);
        app.Resources["ThemeHighlightBrush"] = MakeBrush(t.Highlight);
        app.Resources["ThemeSuccessBgBrush"] = MakeBrush(t.SuccessBg);
        app.Resources["ThemeSuccessFgBrush"] = MakeBrush(t.SuccessFg);
        app.Resources["ThemeWarnBgBrush"] = MakeBrush(t.WarnBg);
        app.Resources["ThemeWarnFgBrush"] = MakeBrush(t.WarnFg);
        app.Resources["ThemeDangerBgBrush"] = MakeBrush(t.DangerBg);
        app.Resources["ThemeDangerFgBrush"] = MakeBrush(t.DangerFg);
        app.Resources["ThemeHoverBgBrush"] = MakeBrush(t.HoverBg);
        app.Resources["ThemePrimaryBtnFgBrush"] = MakeBrush(t.AccentFg);
        app.Resources["ThemeAppFont"] = GetStyleFontFamily(CurrentUiStyle);
    }

    public bool IsStartupEnabled() => File.Exists(StartupShortcutPath);

    public void SetStartupShortcut(bool enabled)
    {
        if (enabled)
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic sc = shell.CreateShortcut(StartupShortcutPath);
            sc.TargetPath = ExePath;
            sc.WorkingDirectory = BaseDir;
            sc.Description = "Daily Vocab - English Word Every Hour Until Read";
            sc.Save();
        }
        else if (File.Exists(StartupShortcutPath))
        {
            try { File.Delete(StartupShortcutPath); } catch { }
        }
    }

    public void SaveState(AppState st)
    {
        _cachedState = st;
        File.WriteAllText(StatePath, JsonSerializer.Serialize(st, JsonOpts), Utf8NoBom);
    }

    public List<int> GetNextWordIds(int count, IEnumerable<int> excludeIds, IEnumerable<int> readIds, IEnumerable<int>? ignoredIds = null)
    {
        var exSet = new HashSet<int>(excludeIds);
        var rdSet = new HashSet<int>(readIds);
        var igSet = ignoredIds is not null ? new HashSet<int>(ignoredIds) : [];
        var pool = new List<int>(VocabList.Count);

        foreach (var v in VocabList)
        {
            if (!exSet.Contains(v.Id) && !rdSet.Contains(v.Id) && !igSet.Contains(v.Id))
                pool.Add(v.Id);
        }
        if (pool.Count < count)
        {
            foreach (var v in VocabList)
            {
                if (!exSet.Contains(v.Id) && rdSet.Contains(v.Id) && !igSet.Contains(v.Id))
                    pool.Add(v.Id);
            }
        }

        var result = new List<int>(count);
        var limit = Math.Min(count, pool.Count);
        for (int i = 0; i < limit; i++)
        {
            int idx = _rng.Next(i, pool.Count);
            (pool[i], pool[idx]) = (pool[idx], pool[i]);
            result.Add(pool[i]);
        }
        return result;
    }

    public AppState GetActiveState()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        if (_cachedState is not null && _cachedState.CurrentDate == today)
            return _cachedState;

        var settings = GetSettings();
        int targetCount = Math.Max(1, settings.WordsPerDay);
        AppState? state = _cachedState;

        if (state is null && File.Exists(StatePath))
        {
            try
            {
                var raw = File.ReadAllText(StatePath, Utf8NoBom);
                if (!string.IsNullOrWhiteSpace(raw))
                    state = JsonSerializer.Deserialize<AppState>(raw);
            }
            catch { state = null; }
        }

        if (state is null || state.CurrentWordId == 0)
        {
            var batch = GetNextWordIds(targetCount, [], []);
            state = new AppState
            {
                CurrentWordId = batch[0],
                CurrentDate = today,
                TodayWordIds = batch
            };
            SaveState(state);
            return state;
        }

        bool dirty = false;

        if (state.CurrentDate != today)
        {
            if (state.IsRead)
            {
                var fromReview = state.ReviewQueueIds.Where(id => !state.ReadIds.Contains(id) && !state.IgnoredIds.Contains(id)).Distinct().Take(targetCount).ToList();
                int needed = targetCount - fromReview.Count;
                int unreadCount = VocabList.Count(v => !state.ReadIds.Contains(v.Id) && !state.IgnoredIds.Contains(v.Id) && !fromReview.Contains(v.Id));
                if (unreadCount < needed) { state.ReadIds.Clear(); state.EverMissedIds.Clear(); state.TotalWrongAnswers = 0; }
                var fresh = needed > 0 ? GetNextWordIds(needed, fromReview, state.ReadIds, state.IgnoredIds) : [];
                state.TodayWordIds = [.. fromReview, .. fresh];
            }
            else
            {
                var carry = state.TodayWordIds.Where(id => !state.TodayReadIds.Contains(id) && !state.ReadIds.Contains(id) && !state.IgnoredIds.Contains(id)).Distinct().ToList();
                if (carry.Count == 0 && state.CurrentWordId > 0 && !state.ReadIds.Contains(state.CurrentWordId) && !state.IgnoredIds.Contains(state.CurrentWordId)) carry.Add(state.CurrentWordId);
                if (carry.Count > targetCount)
                    state.TodayWordIds = carry.Take(targetCount).ToList();
                else if (carry.Count < targetCount)
                    state.TodayWordIds = [.. carry, .. GetNextWordIds(targetCount - carry.Count, carry, state.ReadIds, state.IgnoredIds)];
                else
                    state.TodayWordIds = carry;
            }
            state.TodayReadIds = [];
            state.QuizPassedIds = [];
            state.QuizMissedIds = [];
            state.PendingIgnoreIds = [];
            state.QuizDoneDate = "";
            state.BatchQuizDone = false;
            state.CurrentDate = today;
            state.CurrentWordId = state.TodayWordIds[0];
            state.IsRead = false;
            dirty = true;
        }

        if (state.TodayWordIds.Count == 0)
        {
            var seed = new List<int> { state.CurrentWordId };
            state.TodayWordIds = targetCount > 1
                ? [.. seed, .. GetNextWordIds(targetCount - 1, seed, state.ReadIds, state.IgnoredIds)]
                : seed;
            dirty = true;
        }
        else if (state.TodayWordIds.Count < targetCount)
        {
            var more = GetNextWordIds(targetCount - state.TodayWordIds.Count, state.TodayWordIds, state.ReadIds, state.IgnoredIds);
            state.TodayWordIds.AddRange(more);
            dirty = true;
        }
        else if (state.TodayWordIds.Count > targetCount)
        {
            var kept = state.TodayWordIds.Where(id => state.TodayReadIds.Contains(id));
            var rest = state.TodayWordIds.Where(id => !state.TodayReadIds.Contains(id));
            state.TodayWordIds = kept.Concat(rest).Take(targetCount).ToList();
            dirty = true;
        }

        // Deduplicate TodayWordIds and keep TodayReadIds & QuizPassedIds scoped to TodayWordIds
        var deduped = state.TodayWordIds.Distinct().ToList();
        if (deduped.Count != state.TodayWordIds.Count) { state.TodayWordIds = deduped; dirty = true; }
        int removedRead = state.TodayReadIds.RemoveAll(id => !state.TodayWordIds.Contains(id));
        int removedPass = state.QuizPassedIds.RemoveAll(id => !state.TodayWordIds.Contains(id));
        int removedMiss = state.QuizMissedIds.RemoveAll(id => !state.TodayWordIds.Contains(id));
        if (removedRead > 0 || removedPass > 0 || removedMiss > 0) dirty = true;

        bool goalMet = state.TodayWordIds.Count > 0 && state.TodayWordIds.All(id => state.TodayReadIds.Contains(id));
        if (state.IsRead != goalMet)
        {
            state.IsRead = goalMet;
            dirty = true;
        }

        _cachedState = state;
        if (dirty) SaveState(state);
        return state;
    }

    public AppState SetWordReadStatus(int wordId, bool isRead)
    {
        var st = GetActiveState();
        if (isRead)
        {
            if (!st.TodayReadIds.Contains(wordId)) st.TodayReadIds.Add(wordId);
        }
        else
        {
            st.TodayReadIds.Remove(wordId);
        }
        st.IsRead = st.TodayWordIds.Count > 0 && st.TodayWordIds.All(id => st.TodayReadIds.Contains(id));
        SaveState(st);
        return st;
    }

    public void UpdateQuizWordResult(int wordId, bool correct)
    {
        var st = GetActiveState();
        if (correct)
        {
            if (!st.QuizPassedIds.Contains(wordId)) st.QuizPassedIds.Add(wordId);
            if (!st.ReadIds.Contains(wordId)) st.ReadIds.Add(wordId);
            st.QuizMissedIds.Remove(wordId);
            st.ReviewQueueIds.Remove(wordId);
        }
        else
        {
            st.QuizPassedIds.Remove(wordId);
            if (!st.QuizMissedIds.Contains(wordId)) st.QuizMissedIds.Add(wordId);
            if (!st.EverMissedIds.Contains(wordId)) st.EverMissedIds.Add(wordId);
            st.TotalWrongAnswers++;
            st.ReviewQueueIds.Remove(wordId);
            st.ReadIds.Remove(wordId);
        }
        SaveState(st);
    }

    public void MarkBatchQuizDone(IEnumerable<int> quizzedWordIds)
    {
        var st = GetActiveState();
        var quizzedSet = new HashSet<int>(quizzedWordIds);
        if (st.TodayWordIds.Count > 0 && st.TodayWordIds.All(id => quizzedSet.Contains(id)))
        {
            st.BatchQuizDone = true;
            st.QuizDoneDate = st.CurrentDate;
            SaveState(st);
        }
    }

    public static bool TestBatchCompleted(AppState st)
    {
        if (st.TodayWordIds.Count == 0) return false;
        bool allRead = st.TodayWordIds.All(id => st.TodayReadIds.Contains(id));
        return allRead && st.BatchQuizDone;
    }

    public AppState SetWordPendingIgnore(int wordId, bool pending)
    {
        var st = GetActiveState();
        if (pending)
        {
            if (!st.PendingIgnoreIds.Contains(wordId) && !st.IgnoredIds.Contains(wordId))
                st.PendingIgnoreIds.Add(wordId);
        }
        else
        {
            st.PendingIgnoreIds.Remove(wordId);
            st.IgnoredIds.Remove(wordId);
        }
        SaveState(st);
        return st;
    }

    public int CommitPendingIgnores(IEnumerable<int> quizzedWordIds)
    {
        var st = GetActiveState();
        var quizzedSet = new HashSet<int>(quizzedWordIds);
        int count = 0;
        foreach (int id in st.PendingIgnoreIds.ToList())
        {
            if (!quizzedSet.Contains(id)) continue;
            if (!st.IgnoredIds.Contains(id))
            {
                st.IgnoredIds.Add(id);
                count++;
            }
            st.PendingIgnoreIds.Remove(id);
            st.ReviewQueueIds.Remove(id);
        }
        if (count > 0) SaveState(st);
        return count;
    }

    public AppState StartNewDailyBatch()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var settings = GetSettings();
        int targetCount = Math.Max(1, settings.WordsPerDay);
        var st = GetActiveState();

        var fromReview = st.ReviewQueueIds.Where(id => !st.ReadIds.Contains(id) && !st.IgnoredIds.Contains(id)).Distinct().Take(targetCount).ToList();
        int needed = targetCount - fromReview.Count;
        int unreadCount = VocabList.Count(v => !st.ReadIds.Contains(v.Id) && !st.IgnoredIds.Contains(v.Id) && !fromReview.Contains(v.Id));
        if (unreadCount < needed) { st.ReadIds.Clear(); st.EverMissedIds.Clear(); st.TotalWrongAnswers = 0; }
        var fresh = needed > 0 ? GetNextWordIds(needed, fromReview, st.ReadIds, st.IgnoredIds) : [];
        var newBatch = new List<int>([.. fromReview, .. fresh]).Distinct().ToList();

        st.CurrentDate = today;
        st.TodayWordIds = newBatch;
        st.TodayReadIds = [];
        st.QuizPassedIds = [];
        st.QuizMissedIds = [];
        st.PendingIgnoreIds = [];
        st.QuizDoneDate = "";
        st.BatchQuizDone = false;
        st.CurrentWordId = newBatch[0];
        st.IsRead = false;
        SaveState(st);
        return st;
    }

    public AppState ResetAllProgress()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        int targetCount = Math.Max(1, GetSettings().WordsPerDay);
        var freshBatch = GetNextWordIds(targetCount, [], []);
        var st = new AppState
        {
            CurrentDate = today,
            TodayWordIds = freshBatch,
            CurrentWordId = freshBatch.Count > 0 ? freshBatch[0] : 0
        };
        SaveState(st);
        return st;
    }

    public async Task<string?> TranslateExampleAsync(VocabItem w)
    {
        if (string.IsNullOrWhiteSpace(w.Example)) return null;
        if (!string.IsNullOrWhiteSpace(w.ExampleTh) && !w.ExampleTh.StartsWith("ความหมายอังกฤษ:"))
            return w.ExampleTh;

        try
        {
            var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(w.Example)}&langpair=en|th";
            var json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("responseData", out var rd) &&
                rd.TryGetProperty("translatedText", out var tt))
            {
                var th = (tt.GetString() ?? "").Trim();
                if (!string.IsNullOrWhiteSpace(th) && !th.Contains("MYMEMORY WARNING"))
                {
                    w.ExampleTh = th;
                    _transCache[w.Id] = th;
                    await File.WriteAllTextAsync(CachePath, JsonSerializer.Serialize(_transCache, JsonOpts), Utf8NoBom);
                    return th;
                }
            }
        }
        catch { }
        return null;
    }

    public async Task<List<ExtraExample>> FetchExtraExamplesAsync(VocabItem w)
    {
        if (w.ExtraExamples.Count > 0)
            return w.ExtraExamples;
        if (_extraCache.TryGetValue(w.Id, out var cached) && cached.Count > 0)
            return cached;

        var candidates = new List<(string En, string Th)>(2);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(w.Example)) seen.Add(w.Example.Trim());

        static bool IsGoodSentence(string s)
        {
            if (s.Length is < 12 or > 115) return false;
            if (!char.IsUpper(s[0])) return false;
            char last = s[^1];
            return last is '.' or '!' or '?';
        }

        async Task QueryTatoebaAsync(string queryParam)
        {
            if (candidates.Count >= 2) return;
            var url = $"https://tatoeba.org/en/api_v0/search?from=eng&query={queryParam}&sort=relevance";
            var json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return;

            foreach (var item in arr.EnumerateArray())
            {
                if (candidates.Count >= 2) break;
                var en = item.TryGetProperty("text", out var tEl) ? (tEl.GetString() ?? "").Trim() : "";
                if (string.IsNullOrWhiteSpace(en) || seen.Contains(en) || !IsGoodSentence(en)) continue;

                string th = "";
                if (item.TryGetProperty("translations", out var trArr) && trArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var group in trArr.EnumerateArray())
                    {
                        if (group.ValueKind != JsonValueKind.Array) continue;
                        foreach (var tr in group.EnumerateArray())
                        {
                            var lang = tr.TryGetProperty("lang", out var lEl) ? lEl.GetString() : null;
                            if (lang == "tha" && tr.TryGetProperty("text", out var ttEl))
                            {
                                th = (ttEl.GetString() ?? "").Trim();
                                if (!string.IsNullOrWhiteSpace(th)) break;
                            }
                        }
                        if (!string.IsNullOrWhiteSpace(th)) break;
                    }
                }

                seen.Add(en);
                candidates.Add((en, th));
            }
        }

        try
        {
            var word = w.Word.Trim();
            if (!word.Contains(' '))
                await QueryTatoebaAsync("%3D" + Uri.EscapeDataString(word));
            if (candidates.Count < 2)
                await QueryTatoebaAsync(Uri.EscapeDataString(word));

            var results = await Task.WhenAll(candidates.Select(async c =>
            {
                if (!string.IsNullOrWhiteSpace(c.Th))
                    return new ExtraExample(c.En, c.Th);
                try
                {
                    var mmUrl = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(c.En)}&langpair=en|th";
                    var mmJson = await Http.GetStringAsync(mmUrl);
                    using var mmDoc = JsonDocument.Parse(mmJson);
                    if (mmDoc.RootElement.TryGetProperty("responseData", out var rd) &&
                        rd.TryGetProperty("translatedText", out var mtt))
                    {
                        var th = (mtt.GetString() ?? "").Trim();
                        if (!string.IsNullOrWhiteSpace(th) && !th.Contains("MYMEMORY WARNING"))
                            return new ExtraExample(c.En, th);
                    }
                }
                catch { }
                return new ExtraExample(c.En, "");
            }));

            var list = results.ToList();
            if (list.Count > 0)
            {
                _extraCache[w.Id] = list;
                await File.WriteAllTextAsync(ExtraCachePath, JsonSerializer.Serialize(_extraCache, JsonOpts), Utf8NoBom);
            }
            return list;
        }
        catch { }

        return [];
    }

    public VocabItem? LookupWordLocal(string rawWord)
    {
        var w = rawWord.Trim().Trim('\'', '"', '.', ',', '!', '?', ';', ':', '(', ')').ToLowerInvariant();
        if (string.IsNullOrEmpty(w)) return null;
        if (VocabByWord.TryGetValue(w, out var exact)) return exact;

        // Try common English inflection stripping
        string[] candidates =
        [
            w.EndsWith("ies") && w.Length > 4 ? w[..^3] + "y" : "",
            w.EndsWith("ied") && w.Length > 4 ? w[..^3] + "y" : "",
            w.EndsWith("es") && w.Length > 3 ? w[..^2] : "",
            w.EndsWith("s") && w.Length > 2 ? w[..^1] : "",
            w.EndsWith("ed") && w.Length > 3 ? w[..^2] : "",
            w.EndsWith("ed") && w.Length > 3 ? w[..^1] : "",
            w.EndsWith("ing") && w.Length > 4 ? w[..^3] : "",
            w.EndsWith("ing") && w.Length > 4 ? w[..^3] + "e" : "",
            w.EndsWith("'s") && w.Length > 2 ? w[..^2] : ""
        ];

        foreach (var cand in candidates)
        {
            if (!string.IsNullOrEmpty(cand) && VocabByWord.TryGetValue(cand, out var hit))
                return hit;
        }
        return null;
    }

    public async Task<string?> TranslateSingleWordAsync(string rawWord)
    {
        var w = rawWord.Trim().Trim('\'', '"', '.', ',', '!', '?', ';', ':', '(', ')').ToLowerInvariant();
        if (string.IsNullOrEmpty(w)) return null;
        if (_wordCache.TryGetValue(w, out var cached)) return cached;

        try
        {
            var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(w)}&langpair=en|th";
            var json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("responseData", out var rd) &&
                rd.TryGetProperty("translatedText", out var tt))
            {
                var th = (tt.GetString() ?? "").Trim();
                if (!string.IsNullOrWhiteSpace(th) && !th.Contains("MYMEMORY WARNING"))
                {
                    _wordCache[w] = th;
                    await File.WriteAllTextAsync(WordCachePath, JsonSerializer.Serialize(_wordCache, JsonOpts), Utf8NoBom);
                    return th;
                }
            }
        }
        catch { }
        return null;
    }

    public List<VocabItem> GetDistractors(VocabItem correct, int count)
    {
        var list = new List<VocabItem>(count);
        var used = new HashSet<string> { correct.MeaningTh };
        int attempts = 0;
        while (list.Count < count && attempts < 120)
        {
            attempts++;
            var cand = VocabList[_rng.Next(VocabList.Count)];
            if (cand.Id != correct.Id && used.Add(cand.MeaningTh))
                list.Add(cand);
        }
        return list;
    }
}
