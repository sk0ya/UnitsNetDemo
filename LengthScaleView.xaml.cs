using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using UnitsNet;
using UnitsNet.Units;

namespace MarsThrusterDemo;

/// <summary>
/// 長さスケール変換デモ。
/// 入力された1つの値を UnitsNet の <see cref="Length"/> にして、
/// あらゆる単位へ同時換算し、対数スケール上での位置と身近な物との比較を見せる。
/// 換算係数のハードコードは一切なく、すべて UnitsNet が計算する。
/// </summary>
public partial class LengthScaleView : UserControl
{
    // 入力欄の単位プルダウンに並べる単位
    static readonly (string Label, LengthUnit Unit)[] InputUnits =
    {
        ("ミリメートル (mm)", LengthUnit.Millimeter),
        ("センチメートル (cm)", LengthUnit.Centimeter),
        ("メートル (m)", LengthUnit.Meter),
        ("キロメートル (km)", LengthUnit.Kilometer),
        ("インチ (in)", LengthUnit.Inch),
        ("フィート (ft)", LengthUnit.Foot),
        ("マイル (mi)", LengthUnit.Mile),
        ("海里 (NM)", LengthUnit.NauticalMile),
        ("光年 (ly)", LengthUnit.LightYear),
    };

    // 同時換算して並べる単位
    static readonly (string Label, string Symbol, LengthUnit Unit)[] ConvertUnits =
    {
        ("ミリメートル", "mm", LengthUnit.Millimeter),
        ("センチメートル", "cm", LengthUnit.Centimeter),
        ("メートル", "m", LengthUnit.Meter),
        ("キロメートル", "km", LengthUnit.Kilometer),
        ("インチ", "in", LengthUnit.Inch),
        ("フィート", "ft", LengthUnit.Foot),
        ("ヤード", "yd", LengthUnit.Yard),
        ("マイル", "mi", LengthUnit.Mile),
        ("海里", "NM", LengthUnit.NauticalMile),
        ("光年", "ly", LengthUnit.LightYear),
    };

    // 対数スケール定規に置く身近な基準物（メートル）
    static readonly (string Emoji, string Name, double Meters)[] References =
    {
        ("🐜", "アリ", 0.008),
        ("✋", "手のひら", 0.18),
        ("🧍", "人", 1.7),
        ("🦒", "キリン", 5.5),
        ("🗼", "東京タワー", 333),
        ("🗻", "富士山", 3776),
        ("🏔", "エベレスト", 8849),
        ("🏃", "マラソン", 42195),
        ("🌍", "地球の直径", 12_742_000),
        ("🌙", "月までの距離", 384_400_000),
    };

    const double LogMin = -3;   // 1 mm
    const double LogMax = 9;    // 1,000,000 km
    const double AxisLeft = 36, AxisRight = 624, BarY = 84, BarH = 9;

    // 10のべき乗ごとの目盛ラベル（1つおきに表示）
    static readonly Dictionary<int, string> DecadeLabels = new()
    {
        [-3] = "1mm", [-1] = "10cm", [1] = "10m", [3] = "1km",
        [5] = "100km", [7] = "1万km", [9] = "100万km",
    };

    bool _updating;
    Line? _markerLine;
    Border? _markerDot;
    Border? _markerPill;
    TextBlock? _markerPillText;

    public LengthScaleView()
    {
        InitializeComponent();

        foreach (var (label, _) in InputUnits)
            UnitBox.Items.Add(new ComboBoxItem { Content = label });

        Loaded += (_, _) =>
        {
            UnitBox.SelectedIndex = 2;     // メートル
            BuildRuler();
            Recompute(Length.FromMeters(333));
            ShowCode(CodeSnippets.LengthCreate, "入力された数値と単位から Length を1つ作ります。元の単位が何でも、内部では同じ『量』になります。");
        };
    }

    LengthUnit SelectedUnit => InputUnits[Math.Max(0, UnitBox.SelectedIndex)].Unit;

    // ============================================================
    //  入力イベント（_updating で相互更新のループを防ぐ）
    // ============================================================
    void ValueBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating || !IsLoaded) return;
        if (TryReadInput(out var length))
            ApplyFromInput(length);
    }

    void UnitBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || !IsLoaded) return;
        if (TryReadInput(out var length))
            ApplyFromInput(length);
    }

    void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || !IsLoaded) return;

        var length = Length.FromMeters(Math.Pow(10, ScaleSlider.Value));

        // スライダー側から動いたので、入力欄を選択中の単位で書き戻す
        _updating = true;
        ValueBox.Text = FormatNumber(length.As(SelectedUnit));
        _updating = false;

        Recompute(length);
    }

    bool TryReadInput(out Length length)
    {
        length = default;
        if (!double.TryParse(ValueBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            || v <= 0)
            return false;

        // ★ ここが UnitsNet の肝: 数値+単位から1つの Length を作る
        length = Length.From(v, SelectedUnit);
        return true;
    }

    void ApplyFromInput(Length length)
    {
        // 入力側から動いたので、スライダーを対応位置へ
        _updating = true;
        ScaleSlider.Value = Math.Clamp(Math.Log10(length.Meters), LogMin, LogMax);
        _updating = false;

        Recompute(length);
    }

    // ============================================================
    //  再計算（変換カード・定規・比較・読み出し表示）
    // ============================================================
    void Recompute(Length length)
    {
        MetersReadout.Text = "= " + FormatNumber(length.Meters) + " m";
        BuildCards(length);
        UpdateMarker(length);
        CompareText.Text = DescribeComparison(length);
    }

    void BuildCards(Length length)
    {
        ConvGrid.Children.Clear();
        foreach (var (label, symbol, unit) in ConvertUnits)
        {
            double value = length.As(unit);   // ← UnitsNet が換算
            bool isBase = unit == SelectedUnit;

            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(3, 3, 3, 3),
                Padding = new Thickness(12, 7, 12, 7),
                Background = (Brush)new BrushConverter().ConvertFromString(isBase ? "#2635E0C8" : "#160E1430")!,
                BorderBrush = (Brush)new BrushConverter().ConvertFromString(isBase ? "#7035E0C8" : "#1E597DFF")!,
                BorderThickness = new Thickness(1)
            };

            var inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // 単位名（左）
            var name = new TextBlock
            {
                Text = label,
                Foreground = (Brush)new BrushConverter().ConvertFromString(isBase ? "#FF9DEFE2" : "#FF8FA6CC")!,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(name, 0);
            inner.Children.Add(name);

            // 値 + 記号（右寄せ・桁を揃える）
            var valueLine = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            valueLine.Children.Add(new TextBlock
            {
                Text = FormatNumber(value),
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 14.5,
                FontWeight = FontWeights.Bold
            });
            valueLine.Children.Add(new TextBlock
            {
                Text = symbol,
                Width = 26,
                TextAlignment = TextAlignment.Right,
                Foreground = (Brush)new BrushConverter().ConvertFromString("#FF6F8FB5")!,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Margin = new Thickness(6, 1, 0, 0)
            });
            Grid.SetColumn(valueLine, 1);
            inner.Children.Add(valueLine);

            card.Child = inner;
            ConvGrid.Children.Add(card);
        }
    }

    // ============================================================
    //  対数スケール定規
    // ============================================================
    double XForMeters(double meters)
    {
        double t = (Math.Log10(meters) - LogMin) / (LogMax - LogMin);
        t = Math.Clamp(t, 0, 1);
        return AxisLeft + t * (AxisRight - AxisLeft);
    }

    static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    void BuildRuler()
    {
        RulerCanvas.Children.Clear();

        // 目盛線（10のべき乗ごと、薄く）
        for (int p = (int)LogMin; p <= (int)LogMax; p++)
        {
            double x = XForMeters(Math.Pow(10, p));
            RulerCanvas.Children.Add(new Line
            {
                X1 = x, Y1 = BarY - 4, X2 = x, Y2 = BarY + BarH + 4,
                Stroke = Hex("#1FFFFFFF"), StrokeThickness = 1
            });

            // 1つおきにラベル（mm 〜 100万km）
            if (DecadeLabels.TryGetValue(p, out var lbl))
            {
                var t = new TextBlock
                {
                    Text = lbl, Foreground = Hex("#FF5C7099"), FontSize = 10.5, Width = 60,
                    TextAlignment = TextAlignment.Center
                };
                Canvas.SetLeft(t, x - 30);
                Canvas.SetTop(t, BarY + BarH + 8);
                RulerCanvas.Children.Add(t);
            }
        }

        // スケールバー本体（角丸グラデーション）
        var bar = new Border
        {
            Width = AxisRight - AxisLeft,
            Height = BarH,
            CornerRadius = new CornerRadius(BarH / 2),
            Background = new LinearGradientBrush(
                Color.FromRgb(0x2E, 0x6B, 0xFF), Color.FromRgb(0x35, 0xE0, 0xC8), 0),
            BorderBrush = Hex("#33FFFFFF"),
            BorderThickness = new Thickness(1)
        };
        Canvas.SetLeft(bar, AxisLeft);
        Canvas.SetTop(bar, BarY);
        RulerCanvas.Children.Add(bar);

        // 基準物（クリックでジャンプ）。上側へ2段で互い違いに配置。
        for (int idx = 0; idx < References.Length; idx++)
        {
            var (emoji, name, meters) = References[idx];
            double x = XForMeters(meters);
            bool high = idx % 2 == 0;
            double topY = high ? 4 : 38;

            // バーへ下ろすひげ線
            RulerCanvas.Children.Add(new Line
            {
                X1 = x, Y1 = topY + 30, X2 = x, Y2 = BarY,
                Stroke = Hex("#22FFFFFF"), StrokeThickness = 1
            });

            // バー上の小さなドット
            var pin = new Ellipse
            {
                Width = 6, Height = 6, Fill = Hex("#88FFFFFF")
            };
            Canvas.SetLeft(pin, x - 3);
            Canvas.SetTop(pin, BarY + BarH / 2 - 3);
            RulerCanvas.Children.Add(pin);

            var group = new StackPanel { Cursor = Cursors.Hand, Tag = meters, Width = 70 };
            group.MouseLeftButtonDown += Reference_Click;
            group.Children.Add(new TextBlock
            {
                Text = emoji, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center
            });
            group.Children.Add(new TextBlock
            {
                Text = name, Foreground = Hex("#FF8FA6CC"), FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            Canvas.SetLeft(group, x - 35);
            Canvas.SetTop(group, topY);
            RulerCanvas.Children.Add(group);
        }

        // ===== 現在地マーカー =====
        // バーまで伸びる縦線
        _markerLine = new Line
        {
            Y1 = BarY - 2, Y2 = BarY + BarH + 2,
            Stroke = Hex("#FF35E0C8"), StrokeThickness = 2
        };
        RulerCanvas.Children.Add(_markerLine);

        // バー上の光るドット
        _markerDot = new Border
        {
            Width = 15, Height = 15, CornerRadius = new CornerRadius(7.5),
            Background = Hex("#FF35E0C8"), BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            Effect = new DropShadowEffect
            {
                Color = (Color)ColorConverter.ConvertFromString("#FF35E0C8")!,
                BlurRadius = 14, ShadowDepth = 0, Opacity = 1
            }
        };
        Canvas.SetTop(_markerDot, BarY + BarH / 2 - 7.5);
        RulerCanvas.Children.Add(_markerDot);

        // 現在値のピル（バー下に表示）
        _markerPill = new Border
        {
            CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 3, 9, 3),
            Background = Hex("#FF35E0C8")
        };
        _markerPillText = new TextBlock
        {
            Foreground = Hex("#FF05161A"), FontFamily = new FontFamily("Consolas"),
            FontSize = 12.5, FontWeight = FontWeights.Bold
        };
        _markerPill.Child = _markerPillText;
        Canvas.SetTop(_markerPill, BarY + BarH + 26);
        RulerCanvas.Children.Add(_markerPill);
    }

    void UpdateMarker(Length length)
    {
        if (_markerLine == null) return;
        double x = XForMeters(length.Meters);

        _markerLine.X1 = _markerLine.X2 = x;
        Canvas.SetLeft(_markerDot, x - 7.5);

        _markerPillText!.Text = FormatNumber(length.Meters) + " m";
        // ピルを中央寄せ（はみ出さないようクランプ）
        _markerPill!.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double pw = _markerPill.DesiredSize.Width;
        double left = Math.Clamp(x - pw / 2, 2, RulerCanvas.Width - pw - 2);
        Canvas.SetLeft(_markerPill, left);
    }

    void Reference_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is double meters)
        {
            _updating = true;
            UnitBox.SelectedIndex = 2;     // メートル表示にそろえる
            ValueBox.Text = FormatNumber(meters);
            ScaleSlider.Value = Math.Clamp(Math.Log10(meters), LogMin, LogMax);
            _updating = false;
            Recompute(Length.FromMeters(meters));
        }
    }

    // ============================================================
    //  身近な物との比較文
    // ============================================================
    string DescribeComparison(Length length)
    {
        double meters = length.Meters;

        // 対数距離が最も近い基準物を探す
        var nearest = References[0];
        double best = double.MaxValue;
        foreach (var r in References)
        {
            double d = Math.Abs(Math.Log10(meters) - Math.Log10(r.Meters));
            if (d < best) { best = d; nearest = r; }
        }

        double ratio = meters / nearest.Meters;
        string howMany = ratio >= 1
            ? $"の約 {FormatNumber(ratio)} 個ぶん"
            : $"の約 {FormatNumber(ratio)} 倍";

        // UnitsNet の比較演算子もそのまま使える例として一言添える
        var human = Length.FromMeters(1.7);
        string vsHuman = length > human
            ? $"人の身長より高い（約 {FormatNumber(length / human)} 倍）"
            : $"人の身長より低い（約 {FormatNumber(length / human)} 倍）";

        return $"{nearest.Emoji} {nearest.Name}（{FormatNumber(nearest.Meters)} m）{howMany}。 {vsHuman}。";
    }

    // ============================================================
    //  数値整形（桁が大きく振れるので適応的に）
    // ============================================================
    static string FormatNumber(double v)
    {
        double abs = Math.Abs(v);
        if (abs == 0) return "0";
        if (abs >= 1e7 || abs < 1e-4)
            return v.ToString("0.000e+0", CultureInfo.InvariantCulture);
        if (abs >= 1000)
            return v.ToString("#,0.##", CultureInfo.InvariantCulture);
        if (abs >= 1)
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        return v.ToString("0.#####", CultureInfo.InvariantCulture);
    }

    // ============================================================
    //  左パネルのタブ（同時変換 / 対数スケール）
    // ============================================================
    void LeftTab_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        bool showScale = sender == LeftTabScale;
        ConvPanel.Visibility = showScale ? Visibility.Collapsed : Visibility.Visible;
        ScalePanel.Visibility = showScale ? Visibility.Visible : Visibility.Collapsed;
    }

    // ============================================================
    //  コードタブ
    // ============================================================
    void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (sender == TabCreate)
            ShowCode(CodeSnippets.LengthCreate, "入力された数値と単位から Length を1つ作ります。元の単位が何でも、内部では同じ『量』になります。");
        else if (sender == TabConvert)
            ShowCode(CodeSnippets.LengthConvert, "左の変換カードはこの通り。プロパティを読むだけで任意の単位へ。係数は UnitsNet が保証します。");
        else
            ShowCode(CodeSnippets.LengthCompare, "下の『身近な物との比較』はこの比較・割り算を使っています。単位が違っても自動でそろいます。");
    }

    void ShowCode(string code, string note)
    {
        CodeHighlighter.Render(CodeText, code);
        CodeNote.Text = note;
    }
}
