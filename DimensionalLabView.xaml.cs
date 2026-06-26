using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MarsThrusterDemo;

/// <summary>
/// 次元アルゲブラ・ラボ。物理量タイルを2つ選び、× / ÷ で掛け合わせると、
/// UnitsNet の演算子オーバーロードがどんな『型』を返すか(または型エラーになるか)を見せる。
/// </summary>
public partial class DimensionalLabView : UserControl
{
    string _slotA = "Length";
    string _slotB = "Duration";
    string _op = "÷";
    bool _fillA = true;   // 次にタイルをクリックしたとき、どちらのスロットへ入れるか

    static readonly Brush OkBrush  = Brush("#6635E0C8");
    static readonly Brush OkBg     = Brush("#2235E0C8");
    static readonly Brush ErrBrush = Brush("#66FF6B4D");
    static readonly Brush ErrBg    = Brush("#22FF6B4D");

    public DimensionalLabView()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            BuildPalette();
            BuildPresets();
            Recompute();
        };
    }

    // ============================================================
    //  パレット / プリセットの生成
    // ============================================================
    void BuildPalette()
    {
        foreach (var op in DimensionalLab.Palette)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock
            {
                Text = op.Glyph,
                FontSize = 22,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center
            });
            panel.Children.Add(new TextBlock
            {
                Text = op.Type,
                Foreground = Brushes.White,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            });
            panel.Children.Add(new TextBlock
            {
                Text = op.Sample,
                Foreground = Brush("#FF8FB6FF"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                TextAlignment = TextAlignment.Center
            });

            var btn = new Button
            {
                Style = (Style)Resources["QtyTile"],
                Content = panel,
                Tag = op.Type
            };
            btn.Click += Tile_Click;
            PaletteHost.Children.Add(btn);
        }
    }

    void BuildPresets()
    {
        (string A, string Op, string B, string Caption)[] presets =
        {
            ("Length", "÷", "Duration", "距離 ÷ 時間"),
            ("Mass", "×", "Acceleration", "質量 × 加速度"),
            ("Force", "÷", "Area", "力 ÷ 面積"),
            ("Power", "×", "Duration", "仕事率 × 時間"),
            ("Mass", "÷", "Volume", "質量 ÷ 体積"),
            ("Length", "×", "Mass", "長さ × 質量 (✗)"),
        };

        foreach (var p in presets)
        {
            var btn = new Button
            {
                Style = (Style)Resources["PresetChip"],
                Content = p.Caption,
                Tag = $"{p.A}|{p.Op}|{p.B}"
            };
            btn.Click += Preset_Click;
            PresetHost.Children.Add(btn);
        }
    }

    // ============================================================
    //  イベント
    // ============================================================
    void Tile_Click(object sender, RoutedEventArgs e)
    {
        var type = (string)((Button)sender).Tag;
        if (_fillA) _slotA = type;
        else        _slotB = type;
        _fillA = !_fillA;
        UpdateHint();
        Recompute();
    }

    void Preset_Click(object sender, RoutedEventArgs e)
    {
        var parts = ((string)((Button)sender).Tag).Split('|');
        _slotA = parts[0];
        _op = parts[1];
        _slotB = parts[2];
        _fillA = true;
        if (_op == "×") OpMul.IsChecked = true; else OpDiv.IsChecked = true;
        UpdateHint();
        Recompute();
    }

    void Op_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _op = sender == OpMul ? "×" : "÷";
        Recompute();
    }

    void UpdateHint()
    {
        SlotHint.Text = _fillA ? "(クリックすると左の枠に入ります)"
                               : "(クリックすると右の枠に入ります)";
    }

    // ============================================================
    //  反応(演算)の実行と描画
    // ============================================================
    void Recompute()
    {
        FillSlot(_slotA, SlotAGlyph, SlotAName, SlotASample);
        FillSlot(_slotB, SlotBGlyph, SlotBName, SlotBSample);

        var r = DimensionalLab.Combine(_slotA, _op, _slotB);

        EquationText.Text = r.Equation;
        CodeHighlighter.Render(CodeText, r.Code);
        NoteText.Text = r.Note;

        ResGlyph.Text = r.ResultGlyph;
        if (r.Ok)
        {
            ResName.Text = r.ResultType;
            ResValue.Text = r.ResultValue;
            ResName.Foreground = Brushes.White;
            ResValue.Foreground = Brush("#FF9DEFE2");
            ResultSlot.Background = OkBg;
            ResultSlot.BorderBrush = OkBrush;
            NoteBorder.Background = OkBg;
            NoteBorder.BorderBrush = OkBrush;
            PopResult();
        }
        else
        {
            ResName.Text = "コンパイルエラー";
            ResValue.Text = "型が合いません";
            ResName.Foreground = Brush("#FFFF9A82");
            ResValue.Foreground = Brush("#FFFF9A82");
            ResultSlot.Background = ErrBg;
            ResultSlot.BorderBrush = ErrBrush;
            NoteBorder.Background = ErrBg;
            NoteBorder.BorderBrush = ErrBrush;
            ShakeResult();
        }
    }

    void FillSlot(string type, TextBlock glyph, TextBlock name, TextBlock sample)
    {
        var op = DimensionalLab.Palette.First(p => p.Type == type);
        glyph.Text = op.Glyph;
        name.Text = op.Type;
        sample.Text = op.Sample;
    }

    // 成功時: 結果タイルをポンッと弾ませる
    void PopResult()
    {
        var pop = new DoubleAnimation(0.82, 1, TimeSpan.FromMilliseconds(360))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 }
        };
        ResultScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        ResultScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    // 失敗時: 横に小さく揺らす
    void ShakeResult()
    {
        var shake = new DoubleAnimationUsingKeyFrames();
        foreach (var (t, v) in new (double, double)[]
                 { (0, 1), (0.2, 1.06), (0.4, 0.94), (0.6, 1.04), (0.8, 0.97), (1, 1) })
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromPercent(t)));
        shake.Duration = TimeSpan.FromMilliseconds(320);
        ResultScale.BeginAnimation(ScaleTransform.ScaleXProperty, shake);
    }

    static Brush Brush(string hex)
        => (Brush)new BrushConverter().ConvertFromString(hex)!;
}
