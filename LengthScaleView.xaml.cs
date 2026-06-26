using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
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

    // 対数スケール定規に置く身近な基準物（実写画像つき・メートル）
    static readonly (string Image, string Emoji, string Name, double Meters)[] References =
    {
        ("ant.jpg",         "🐜", "アリ", 0.008),
        ("hand.jpg",        "✋", "手のひら", 0.18),
        ("person.JPG",      "🧍", "人", 1.7),
        ("giraffe.jpg",     "🦒", "キリン", 5.5),
        ("tokyo_tower.jpg", "🗼", "東京タワー", 333),
        ("fuji.jpg",        "🗻", "富士山", 3776),
        ("everest.jpg",     "🏔", "エベレスト", 8849),
        ("marathon.jpg",    "🏃", "マラソン", 42195),
        ("earth.jpg",       "🌍", "地球の直径", 12_742_000),
        ("moon.jpg",        "🌙", "月までの距離", 384_400_000),
    };

    const double LogMin = -3;   // 1 mm
    const double LogMax = 9;    // 1,000,000 km

    // 対数スケールを 3D 空間の Z（奥行き）軸へ写す。手前=小さい、奥=大きい。
    const double NearZ = 9;     // log = LogMin（小さい値）→ カメラに近い
    const double FarZ = -13;    // log = LogMax（大きい値）→ 奥へ遠ざかる
    const double RailHalfX = 0.42;  // 中央を走る発光レールの半幅
    const double RailTopY = 0.12;   // レール天面の高さ（基準物・マーカーはここから立つ）
    const double FloorHalfX = 7.8;  // レール脇の発光ラインの広がり
    // Z奥行きをX方向へ振る量。負＝奥（大きい値）を右へ、手前（小さい値）を左へ流す。
    // → スケール軸が「左下＝小さい / 右上＝大きい」の対角線を描き、掃引で絵が上から左下へ流れる。
    const double DiagonalSlope = -0.32;

    bool _updating;

    // 3D シーンの現在地マーカー（Z 方向に平行移動して現在地を表す）
    ModelVisual3D? _markerVisual;
    TranslateTransform3D? _markerTranslate;
    ModelVisual3D? _worldVisual;
    TranslateTransform3D? _worldTranslate;
    ModelVisual3D? _valueHolder;
    double _featuredMeters = double.NaN;

    // クリックでジャンプするため、ヒットした 3D モデル → メートル値 の対応表
    readonly Dictionary<Model3D, double> _hitMap = new();

    public LengthScaleView()
    {
        InitializeComponent();

        foreach (var (label, _) in InputUnits)
            UnitBox.Items.Add(new ComboBoxItem { Content = label });

        Loaded += (_, _) =>
        {
            UnitBox.SelectedIndex = 2;     // メートル
            BuildScene();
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
        UpdateFeaturedReference(length);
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
    //  対数スケール 3D シーン
    //  対数値を Z（奥行き）へ写し、現在地を発光する球で表す。
    //  手前ほど小さいスケール、奥ほど大きいスケール。
    // ============================================================
    static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    static Color Col(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    // 対数値 → Z（奥行き）
    double ZForLog(double log)
    {
        double t = Math.Clamp((log - LogMin) / (LogMax - LogMin), 0, 1);
        return NearZ + t * (FarZ - NearZ);
    }
    double ZForMeters(double meters) => ZForLog(Math.Log10(meters));

    void BuildScene()
    {
        Scene3D.Children.Clear();
        _hitMap.Clear();
        _worldTranslate = new TranslateTransform3D(0, 0, 0);
        _worldVisual = new ModelVisual3D
        {
            Transform = new Transform3DGroup
            {
                Children =
                {
                    new MatrixTransform3D(new Matrix3D(
                        1, 0, 0, 0,
                        0, 1, 0, 0,
                        DiagonalSlope, 0, 1, 0,
                        0, 0, 0, 1)),
                    _worldTranslate
                }
            }
        };

        // ===== カメラ：レールを正面から見下ろし、絵が対角に流れる様子を捉える =====
        Scene3D.Camera = new PerspectiveCamera
        {
            Position = new Point3D(0, 5.4, 13.8),
            LookDirection = new Vector3D(0, -3.4, -15.2),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 52,
            NearPlaneDistance = 0.05
        };

        // ===== ライト：発光面（レール・ビルボード）には影響しない、控えめな環境光 =====
        var lights = new Model3DGroup();
        lights.Children.Add(new AmbientLight(Col("#FF2A3050")));
        lights.Children.Add(new DirectionalLight(Col("#FFBFD0FF"), new Vector3D(-0.4, -1, -0.55)));
        Scene3D.Children.Add(new ModelVisual3D { Content = lights });
        Scene3D.Children.Add(_worldVisual);

        double zNear = NearZ + 1.5, zFar = FarZ - 1.5;

        BuildRail(zNear, zFar);
        BuildDecades();
        BuildReferences();
        BuildMarker();
    }

    // ===== 中央を走る発光レール（青→ティールのグラデーション） =====
    void BuildRail(double zNear, double zFar)
    {
        // 側面に厚みを持たせて立体に
        AddModel(BoxMesh(-RailHalfX, RailHalfX, 0.0, RailTopY, zFar, zNear), Lit("#FF0E1A38"));

        // 天面グラデーション（手前=青、奥=ティール）
        var topMesh = new MeshGeometry3D();
        AddTopQuad(topMesh, RailTopY + 0.002, RailHalfX, zNear, zFar);
        var topBrush = new LinearGradientBrush(Col("#FF2E6BFF"), Col("#FF35E0C8"),
            new Point(0, 0), new Point(0, 1));
        AddModel(topMesh, Glow(topBrush));

        // レール脇の発光エッジ（細いネオンライン）
        foreach (double sx in new[] { -RailHalfX, RailHalfX })
            AddModel(FloorQuad(sx - 0.02, sx + 0.02, zNear, zFar, RailTopY + 0.003),
                     Glow(new SolidColorBrush(Col("#AA67F0FF"))));
    }

    // ===== 対数ルーラー：×10 ごとのメジャー目盛 ＋ 2〜9 のマイナー目盛 =====
    //  マイナー目盛を対数位置(p+log10 m)に打つと、各桁の中で上側へ詰まって並び、
    //  「これは対数スケールだ」というひと目で分かる表情が出る。
    void BuildDecades()
    {
        for (int p = (int)LogMin; p <= (int)LogMax; p++)
        {
            double z = ZForLog(p);
            double f = FadeForZ(z);

            // メジャー目盛（×10 の節）：レール幅いっぱいの明るい線
            AddModel(FloorQuad(-RailHalfX, RailHalfX, z + 0.022, z - 0.022, RailTopY + 0.006),
                     Glow(new SolidColorBrush(Col("#FFFFFFFF")) { Opacity = 0.7 * f }));

            // マイナー目盛（2,3,…,9）：対数位置に詰めて打つ
            if (p < (int)LogMax)
                for (int mm = 2; mm <= 9; mm++)
                {
                    double mz = ZForLog(p + Math.Log10(mm));
                    double mf = FadeForZ(mz);
                    double half = RailHalfX * (mm == 5 ? 0.62 : 0.42);   // 5 はやや長く
                    AddModel(FloorQuad(-half, half, mz + 0.008, mz - 0.008, RailTopY + 0.006),
                             Glow(new SolidColorBrush(Col("#FF8FE9FF")) { Opacity = 0.34 * mf }));
                }

            // 10ⁿ m ラベル（右側に立てる）
            var labelBmp = GlyphImage.Text($"10{Sup(p)} m", 30, Hex("#FFCFE6FF"), "Yu Gothic UI");
            AddModel(BillboardMesh(labelBmp, RailHalfX + 1.7, 0.34, z, 0.36),
                     Glow(new ImageBrush(labelBmp) { Stretch = Stretch.Fill, Opacity = 0.5 + 0.5 * f }));
        }
    }

    // 整数を上付き文字へ（10⁻³, 10⁹ など。対象は -3〜9 の1桁＋符号）
    static string Sup(int n)
    {
        const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        string s = n < 0 ? "⁻" : "";
        foreach (char c in Math.Abs(n).ToString()) s += digits[c - '0'];
        return s;
    }

    // ===== 基準物：レール上には実写を置かず、発光ドット＋名前ラベルだけを対角に並べる =====
    //  掃引すると、現在地は中央で固定されたまま、ラベルが上（奥）から左下（手前）へ流れていく。
    //  実写は左上のカードにだけ大きく出す。ラベルはクリックでその位置へジャンプ。
    void BuildReferences()
    {
        foreach (var (_, _, name, meters) in References)
        {
            double z = ZForMeters(meters);
            double f = FadeForZ(z);

            // レール上のスケール位置を示す発光ドット
            AddModel(FloorQuad(-0.12, 0.12, z + 0.12, z - 0.12, RailTopY + 0.012),
                     Glow(RadialGlow("#7035E0C8", f)));

            // 名前＋メートルのラベル（クリックでジャンプ）
            var capBmp = GlyphImage.Text(
                $"{name}　{FormatNumber(meters)} m", 22, Hex("#FFEAF8FF"), "Yu Gothic UI",
                bg: Hex("#DD07111F"), padX: 14, padY: 7, corner: 8);
            var capModel = AddModel(BillboardMesh(capBmp, 0, RailTopY + 0.36, z, 0.3),
                     Glow(new ImageBrush(capBmp) { Stretch = Stretch.Fill, Opacity = 0.5 + 0.5 * f }));
            _hitMap[capModel] = meters;
        }
    }

    // ===== 現在地マーカー：一本の太い光の柱だけで「ここ」を指す。
    //  脈動・明滅はやめ、ぶれない単純で力強い光に。z=0 基準で作り、世界側を流して相対移動させる。 =====
    void BuildMarker()
    {
        _markerTranslate = new TranslateTransform3D(0, 0, 0);
        _markerVisual = new ModelVisual3D { Transform = _markerTranslate };

        // 現在地を指す床のスリムライン（控えめに。眩しい塊にしない）
        _markerVisual.Children.Add(new ModelVisual3D
        {
            Content = new GeometryModel3D(
                FloorQuad(-2.4, 2.4, 0.02, -0.02, RailTopY + 0.02),
                Glow(new SolidColorBrush(Col("#FF35E0C8")) { Opacity = 0.32 }))
        });

        // そびえ立つ一本の光の柱（下=ほどよく光る → 上へ消える）。
        // 直交する2枚で組み、どの角度からも一本の細い光として立たせる。柱は絵の少し後ろに置く。
        var beamBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 1), EndPoint = new Point(0, 0)
        };
        beamBrush.GradientStops.Add(new GradientStop(Col("#993FE8D0"), 0));
        beamBrush.GradientStops.Add(new GradientStop(Col("#6635E0C8"), 0.4));
        beamBrush.GradientStops.Add(new GradientStop(Col("#0035E0C8"), 1));

        const double beamTop = 3.6, beamHalfW = 0.09, beamZ = -0.35;
        var beam = new Model3DGroup();
        beam.Children.Add(new GeometryModel3D(QuadXY(0, RailTopY, beamTop, beamHalfW, beamZ), Glow(beamBrush))
        {
            BackMaterial = Glow(beamBrush)
        });
        beam.Children.Add(new GeometryModel3D(QuadZY(beamZ, RailTopY, beamTop, beamHalfW), Glow(beamBrush))
        {
            BackMaterial = Glow(beamBrush)
        });
        _markerVisual.Children.Add(new ModelVisual3D { Content = beam });

        // 値ラベル（更新のたびに差し替える入れ物）
        _valueHolder = new ModelVisual3D();
        _markerVisual.Children.Add(_valueHolder);

        Scene3D.Children.Add(_markerVisual);
    }

    void UpdateMarker(Length length)
    {
        if (_markerTranslate == null || _valueHolder == null) return;

        // 現在地バーは固定し、スケール映像側を斜め奥へ流す。
        // ホイール掃引に追従できるよう、短め・出だしの速い EaseOut でキビキビ動かす。
        double targetZ = ZForMeters(length.Meters);
        var duration = new System.Windows.Duration(TimeSpan.FromSeconds(0.22));
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var glideZ = new DoubleAnimation(-targetZ, duration)
        {
            EasingFunction = easing
        };
        var glideX = new DoubleAnimation(-targetZ * DiagonalSlope, duration)
        {
            EasingFunction = easing
        };
        _worldTranslate?.BeginAnimation(TranslateTransform3D.OffsetZProperty, glideZ);
        _worldTranslate?.BeginAnimation(TranslateTransform3D.OffsetXProperty, glideX);

        // 現在値ラベルを画像として焼き直してビルボードに載せる（大きく・太く・1要素で力強く）
        var pill = GlyphImage.Text(
            FormatNumber(length.Meters) + " m", 44, Hex("#FF021014"), "Consolas",
            bg: Hex("#FF35E0C8"), padX: 24, padY: 11, corner: 16);
        _valueHolder.Content = new GeometryModel3D(
            BillboardMesh(pill, 0, 2.0, 0, 0.48),
            Glow(new ImageBrush(pill) { Stretch = Stretch.Fill }));
    }

    void UpdateFeaturedReference(Length length)
    {
        var nearest = NearestReference(length.Meters);
        bool changed = double.IsNaN(_featuredMeters) || Math.Abs(nearest.Meters - _featuredMeters) > nearest.Meters * 0.0001;
        _featuredMeters = nearest.Meters;

        FeaturedImage.Source = LoadImage(nearest.Image);
        FeaturedName.Text = nearest.Name;
        FeaturedMeters.Text = FormatNumber(nearest.Meters) + " m";

        if (!changed) return;

        var duration = new System.Windows.Duration(TimeSpan.FromSeconds(0.28));
        FeaturedPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 0.96, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        FeaturedPanelShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-28, 0, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    void Scene3D_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var hit = VisualTreeHelper.HitTest(Scene3D, e.GetPosition(Scene3D));
        if (hit is RayMeshGeometry3DHitTestResult r && _hitMap.TryGetValue(r.ModelHit, out double meters))
            JumpTo(meters);
    }

    // ホイールでスケールを掃引（対数軸上を1ノッチ＝0.25桁ずつ移動）。上＝大きい方へ。
    void ScalePanel_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!IsLoaded) return;
        double step = e.Delta / 120.0 * 0.45;
        // ScaleSlider.Value（＝現在の対数位置）を動かすと ValueChanged が入力欄と再計算を行う。
        ScaleSlider.Value = Math.Clamp(ScaleSlider.Value + step, ScaleSlider.Minimum, ScaleSlider.Maximum);
        e.Handled = true;
    }

    void JumpTo(double meters)
    {
        _updating = true;
        UnitBox.SelectedIndex = 2;     // メートル表示にそろえる
        ValueBox.Text = FormatNumber(meters);
        ScaleSlider.Value = Math.Clamp(Math.Log10(meters), LogMin, LogMax);
        _updating = false;
        Recompute(Length.FromMeters(meters));
    }

    // ============================================================
    //  3D メッシュ・マテリアルのヘルパー
    // ============================================================

    // 手前=1.0、奥=0.45 へ落とす距離フェード（大気遠近で奥行きを出しつつ奥も視認可能に）
    static double FadeForZ(double z)
    {
        double t = Math.Clamp((NearZ - z) / (NearZ - FarZ), 0, 1);
        return 1.0 - 0.55 * t;
    }

    // 陰影の付く立体用（両面）
    static Material Lit(string hex) => new DiffuseMaterial(Hex(hex));
    // ライトに依存せず常に発光する面用（床・レール・ビルボード）
    static Material Glow(Brush brush) => new EmissiveMaterial(brush);

    // 放射状グロー（足元に落ちる光）。中心=指定色 → 外周=透明。
    static Brush RadialGlow(string coreHex, double fade)
    {
        var c = Col(coreHex);
        var mid = Color.FromArgb((byte)(c.A * 0.4), c.R, c.G, c.B);
        var edge = Color.FromArgb(0, c.R, c.G, c.B);
        return new RadialGradientBrush
        {
            Opacity = fade,
            GradientStops =
            {
                new GradientStop(c, 0),
                new GradientStop(mid, 0.5),
                new GradientStop(edge, 1)
            }
        };
    }

    GeometryModel3D AddModel(MeshGeometry3D mesh, Material material)
    {
        var model = new GeometryModel3D(mesh, material) { BackMaterial = material };
        if (_worldVisual != null)
            _worldVisual.Children.Add(new ModelVisual3D { Content = model });
        else
            Scene3D.Children.Add(new ModelVisual3D { Content = model });
        return model;
    }

    // 軸並行の直方体メッシュ（面ごとに法線を持たせて陰影を出す）
    static MeshGeometry3D BoxMesh(double x0, double x1, double y0, double y1, double z0, double z1)
    {
        var m = new MeshGeometry3D();
        void Quad(Point3D a, Point3D b, Point3D c, Point3D d)
        {
            int i = m.Positions.Count;
            m.Positions.Add(a); m.Positions.Add(b); m.Positions.Add(c); m.Positions.Add(d);
            var n = Vector3D.CrossProduct(b - a, c - a);
            n.Normalize();
            for (int k = 0; k < 4; k++) m.Normals.Add(n);
            m.TriangleIndices.Add(i); m.TriangleIndices.Add(i + 1); m.TriangleIndices.Add(i + 2);
            m.TriangleIndices.Add(i); m.TriangleIndices.Add(i + 2); m.TriangleIndices.Add(i + 3);
        }
        Point3D P(double x, double y, double z) => new(x, y, z);
        Quad(P(x0, y0, z1), P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z1)); // +Z
        Quad(P(x1, y0, z0), P(x0, y0, z0), P(x0, y1, z0), P(x1, y1, z0)); // -Z
        Quad(P(x0, y0, z0), P(x0, y0, z1), P(x0, y1, z1), P(x0, y1, z0)); // -X
        Quad(P(x1, y0, z1), P(x1, y0, z0), P(x1, y1, z0), P(x1, y1, z1)); // +X
        Quad(P(x0, y1, z1), P(x1, y1, z1), P(x1, y1, z0), P(x0, y1, z0)); // +Y
        Quad(P(x0, y0, z0), P(x1, y0, z0), P(x1, y0, z1), P(x0, y0, z1)); // -Y
        return m;
    }

    // 床に寝かせた水平な四角形（Z 方向に V が進む）。グラデーション/グローを貼る前提。
    static MeshGeometry3D FloorQuad(double x0, double x1, double zNear, double zFar, double y)
    {
        var m = new MeshGeometry3D();
        m.Positions.Add(new Point3D(x0, y, zNear)); m.TextureCoordinates.Add(new Point(0, 0));
        m.Positions.Add(new Point3D(x1, y, zNear)); m.TextureCoordinates.Add(new Point(1, 0));
        m.Positions.Add(new Point3D(x1, y, zFar)); m.TextureCoordinates.Add(new Point(1, 1));
        m.Positions.Add(new Point3D(x0, y, zFar)); m.TextureCoordinates.Add(new Point(0, 1));
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(1); m.TriangleIndices.Add(2);
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(2); m.TriangleIndices.Add(3);
        return m;
    }

    // レール天面（Z 方向に V が進むのでグラデーションが奥へ流れる）
    static void AddTopQuad(MeshGeometry3D m, double y, double halfX, double zNear, double zFar)
    {
        m.Positions.Add(new Point3D(-halfX, y, zNear)); m.TextureCoordinates.Add(new Point(0, 0));
        m.Positions.Add(new Point3D(halfX, y, zNear)); m.TextureCoordinates.Add(new Point(1, 0));
        m.Positions.Add(new Point3D(halfX, y, zFar)); m.TextureCoordinates.Add(new Point(1, 1));
        m.Positions.Add(new Point3D(-halfX, y, zFar)); m.TextureCoordinates.Add(new Point(0, 1));
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(1); m.TriangleIndices.Add(2);
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(2); m.TriangleIndices.Add(3);
    }

    // 立てた四角形（XY 平面、法線 +Z）。光の柱・支柱などグラデーション面に。
    static MeshGeometry3D QuadXY(double cx, double y0, double y1, double halfW, double z)
    {
        var m = new MeshGeometry3D();
        m.Positions.Add(new Point3D(cx - halfW, y0, z)); m.TextureCoordinates.Add(new Point(0, 1));
        m.Positions.Add(new Point3D(cx + halfW, y0, z)); m.TextureCoordinates.Add(new Point(1, 1));
        m.Positions.Add(new Point3D(cx + halfW, y1, z)); m.TextureCoordinates.Add(new Point(1, 0));
        m.Positions.Add(new Point3D(cx - halfW, y1, z)); m.TextureCoordinates.Add(new Point(0, 0));
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(1); m.TriangleIndices.Add(2);
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(2); m.TriangleIndices.Add(3);
        return m;
    }

    // 立てた四角形（ZY 平面、法線 ±X）。光の柱を十字に組むための直交面。
    static MeshGeometry3D QuadZY(double cx, double y0, double y1, double halfW)
    {
        var m = new MeshGeometry3D();
        m.Positions.Add(new Point3D(cx, y0, -halfW)); m.TextureCoordinates.Add(new Point(0, 1));
        m.Positions.Add(new Point3D(cx, y0, halfW)); m.TextureCoordinates.Add(new Point(1, 1));
        m.Positions.Add(new Point3D(cx, y1, halfW)); m.TextureCoordinates.Add(new Point(1, 0));
        m.Positions.Add(new Point3D(cx, y1, -halfW)); m.TextureCoordinates.Add(new Point(0, 0));
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(1); m.TriangleIndices.Add(2);
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(2); m.TriangleIndices.Add(3);
        return m;
    }

    // カメラに正対する四角形（XY 平面、法線 +Z）。画像をテクスチャに貼る前提でアスペクト比を保つ。
    static MeshGeometry3D BillboardMesh(BitmapSource bmp, double cx, double cy, double cz, double height)
    {
        double aspect = (double)bmp.PixelWidth / bmp.PixelHeight;
        double hw = height * aspect / 2, hh = height / 2;
        var m = new MeshGeometry3D();
        m.Positions.Add(new Point3D(cx - hw, cy - hh, cz));
        m.Positions.Add(new Point3D(cx + hw, cy - hh, cz));
        m.Positions.Add(new Point3D(cx + hw, cy + hh, cz));
        m.Positions.Add(new Point3D(cx - hw, cy + hh, cz));
        m.TextureCoordinates.Add(new Point(0, 1));
        m.TextureCoordinates.Add(new Point(1, 1));
        m.TextureCoordinates.Add(new Point(1, 0));
        m.TextureCoordinates.Add(new Point(0, 0));
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(1); m.TriangleIndices.Add(2);
        m.TriangleIndices.Add(0); m.TriangleIndices.Add(2); m.TriangleIndices.Add(3);
        return m;
    }

    // Images/ 配下の実写画像を読み込む（凍結してキャッシュ）。
    static readonly Dictionary<string, BitmapImage> _imageCache = new();
    static BitmapImage LoadImage(string file)
    {
        if (!_imageCache.TryGetValue(file, out var bmp))
        {
            bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri($"pack://application:,,,/Images/{file}");
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            _imageCache[file] = bmp;
        }
        return bmp;
    }

    // ============================================================
    //  身近な物との比較文
    // ============================================================
    string DescribeComparison(Length length)
    {
        double meters = length.Meters;
        var nearest = NearestReference(meters);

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

    static (string Image, string Emoji, string Name, double Meters) NearestReference(double meters)
    {
        var nearest = References[0];
        double best = double.MaxValue;
        foreach (var r in References)
        {
            double d = Math.Abs(Math.Log10(meters) - Math.Log10(r.Meters));
            if (d < best) { best = d; nearest = r; }
        }
        return nearest;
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
