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

    // 対数スケールを 3D 空間の Z（奥行き）軸へ写す。手前=小さい、奥=大きい。
    const double NearZ = 9;     // log = LogMin（小さい値）→ カメラに近い
    const double FarZ = -13;    // log = LogMax（大きい値）→ 奥へ遠ざかる
    const double RailHalfX = 0.5;   // 中央を走る発光レールの半幅
    const double RailTopY = 0.12;   // レール天面の高さ（基準物・マーカーはここから立つ）
    const double FloorHalfX = 6.5;  // 発光グリッド床の半幅

    // 10のべき乗ごとの目盛ラベル（1つおきに表示）
    static readonly Dictionary<int, string> DecadeLabels = new()
    {
        [-3] = "1mm", [-1] = "10cm", [1] = "10m", [3] = "1km",
        [5] = "100km", [7] = "1万km", [9] = "100万km",
    };

    bool _updating;

    // 3D シーンの現在地マーカー（Z 方向に平行移動して現在地を表す）
    ModelVisual3D? _markerVisual;
    TranslateTransform3D? _markerTranslate;
    ModelVisual3D? _valueHolder;
    ScaleTransform3D? _orbScale;          // オーブの脈動アニメ用
    LinearGradientBrush? _pillarBrush;    // 光の柱の明滅アニメ用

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

        // ===== カメラ：手前上方から俯瞰し、奥へ消失するスケールを画面いっぱいに捉える =====
        Scene3D.Camera = new PerspectiveCamera
        {
            Position = new Point3D(0, 7.8, 13.0),
            LookDirection = new Vector3D(0, -6.6, -15.8),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 60,
            NearPlaneDistance = 0.05
        };

        // ===== ライト：オーブに陰影と立体感。発光面（床・レール・ビルボード）には影響しない =====
        var lights = new Model3DGroup();
        lights.Children.Add(new AmbientLight(Col("#FF2A3050")));
        lights.Children.Add(new DirectionalLight(Col("#FFBFD0FF"), new Vector3D(-0.4, -1, -0.55)));
        Scene3D.Children.Add(new ModelVisual3D { Content = lights });

        double zNear = NearZ + 1.5, zFar = FarZ - 1.5;

        BuildGridFloor(zNear, zFar);
        BuildRail(zNear, zFar);
        BuildDecades();
        BuildReferences();
        BuildMarker();
    }

    // ===== 奥へ収束する発光グリッドの床（シンセウェーブ調・距離フェード付き） =====
    void BuildGridFloor(double zNear, double zFar)
    {
        // 縦線（Z方向に走る）：0.5 間隔で密に。手前で明るく、奥へほのかにフェード。
        for (double x = -FloorHalfX; x <= FloorHalfX + 0.001; x += 0.5)
        {
            bool center = Math.Abs(x) < 0.001;
            double w = center ? 0.02 : 0.012;
            var fade = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            };
            fade.GradientStops.Add(new GradientStop(Col(center ? "#B05CF0FF" : "#6042D8FF"), 0));
            fade.GradientStops.Add(new GradientStop(Col("#1828B8FF"), 1));
            AddModel(FloorQuad(x - w, x + w, zNear, zFar, 0.004), Glow(fade));
        }

        // 横線（X方向）：奥行きに応じて1本ずつ距離フェード（10のべき乗ごと＝対数の桁）
        for (int p = (int)LogMin; p <= (int)LogMax; p++)
        {
            double z = ZForLog(p);
            var br = new SolidColorBrush(Col("#7A55F0FF")) { Opacity = 0.55 + 0.45 * FadeForZ(z) };
            AddModel(FloorQuad(-FloorHalfX, FloorHalfX, z + 0.014, z - 0.014, 0.005), Glow(br));
        }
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

    // ===== 10 のべき乗ごとの目盛リング + ラベル =====
    void BuildDecades()
    {
        for (int p = (int)LogMin; p <= (int)LogMax; p++)
        {
            double z = ZForLog(p);
            double f = FadeForZ(z);

            // レールを横切る発光目盛
            AddModel(FloorQuad(-RailHalfX, RailHalfX, z + 0.018, z - 0.018, RailTopY + 0.004),
                     Glow(new SolidColorBrush(Col("#FFFFFFFF")) { Opacity = 0.5 * f }));

            if (DecadeLabels.TryGetValue(p, out var lbl))
            {
                var labelBmp = GlyphImage.Text(lbl, 30, Hex("#FFBcD0F5"), "Yu Gothic UI");
                AddModel(BillboardMesh(labelBmp, RailHalfX + 0.55, 0.26, z, 0.36),
                         Glow(new ImageBrush(labelBmp) { Stretch = Stretch.Fill, Opacity = f }));
            }
        }
    }

    // ===== 基準物：アイコンの大きさを「対数スケール上の大きさ」に比例させる =====
    //  各桁（10倍）ごとにアイコンが一定ずつ大きくなる＝対数を視覚化。
    //  アリは小さく、月までの距離は大きく、レール上に立って奥へ伸びていく。
    void BuildReferences()
    {
        const double minSize = 0.42, maxSize = 2.6;   // 最小（mm 級）→ 最大（百万km 級）

        for (int idx = 0; idx < References.Length; idx++)
        {
            var (emoji, name, meters) = References[idx];
            double z = ZForMeters(meters);
            double f = FadeForZ(z);

            // 対数位置 t（0..1）に比例した大きさ
            double t = Math.Clamp((Math.Log10(meters) - LogMin) / (LogMax - LogMin), 0, 1);
            double size = minSize + (maxSize - minSize) * t;
            double cy = RailTopY + size / 2 + 0.04;   // レール上に立たせる

            // 足元の放射状グロー（大きさに応じて広がる）
            double pad = 0.3 + 0.45 * size;
            AddModel(FloorQuad(-pad, pad, z + pad, z - pad, RailTopY + 0.006),
                     Glow(RadialGlow("#3367F0FF", f)));

            // 絵文字ビルボード（対数サイズ。ホログラム調シアンで発光。クリックでジャンプ）
            var emojiBmp = GlyphImage.Text(emoji, 64, Hex("#FFD6F7FF"), "Segoe UI Emoji");
            var emojiModel = AddModel(BillboardMesh(emojiBmp, 0, cy, z, size),
                                      Glow(new ImageBrush(emojiBmp) { Stretch = Stretch.Fill, Opacity = f }));
            _hitMap[emojiModel] = meters;

            // 名前ビルボード（アイコンの真上・サイズは一定でクリック可）
            var nameBmp = GlyphImage.Text(name, 26, Hex("#FFCFE0FF"), "Yu Gothic UI");
            double nameY = cy + size / 2 + 0.16;
            var nameModel = AddModel(BillboardMesh(nameBmp, 0, nameY, z, 0.32),
                                     Glow(new ImageBrush(nameBmp) { Stretch = Stretch.Fill, Opacity = f }));
            _hitMap[nameModel] = meters;
        }
    }

    // ===== 現在地マーカー（光の柱＋脈動オーブ＋値ピル）を z=0 基準で作り、Z 平行移動で動かす =====
    void BuildMarker()
    {
        _markerTranslate = new TranslateTransform3D(0, 0, 0);
        _markerVisual = new ModelVisual3D { Transform = _markerTranslate };

        // 足元のグローパッド（マーカー位置を床に焼き付ける）
        _markerVisual.Children.Add(new ModelVisual3D
        {
            Content = new GeometryModel3D(
                FloorQuad(-0.7, 0.7, 0.7, -0.7, RailTopY + 0.007),
                Glow(RadialGlow("#5535E0C8", 1.0)))
        });

        // そびえ立つ光の柱（下=明るい→上=透明、明滅アニメ）
        _pillarBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 1), EndPoint = new Point(0, 0)
        };
        _pillarBrush.GradientStops.Add(new GradientStop(Col("#CC35E0C8"), 0));
        _pillarBrush.GradientStops.Add(new GradientStop(Col("#5535E0C8"), 0.35));
        _pillarBrush.GradientStops.Add(new GradientStop(Col("#0035E0C8"), 1));
        _markerVisual.Children.Add(new ModelVisual3D
        {
            Content = new GeometryModel3D(QuadXY(0, RailTopY, 3.4, 0.28, 0), Glow(_pillarBrush))
            {
                BackMaterial = Glow(_pillarBrush)
            }
        });

        // 脈動する発光オーブ（拡散＋発光で立体感と輝き）
        var sphereMat = new MaterialGroup();
        sphereMat.Children.Add(new DiffuseMaterial(Hex("#FF35E0C8")));
        sphereMat.Children.Add(new EmissiveMaterial(Hex("#8835E0C8")));
        double orbY = RailTopY + 0.5;
        _orbScale = new ScaleTransform3D(1, 1, 1, 0, orbY, 0);
        var sphere = new GeometryModel3D(SphereMesh(0.32), sphereMat) { BackMaterial = sphereMat };
        _markerVisual.Children.Add(new ModelVisual3D
        {
            Content = sphere,
            Transform = new Transform3DGroup
            {
                Children = { new TranslateTransform3D(0, orbY, 0), _orbScale }
            }
        });

        // 値ピル（更新のたびに差し替える入れ物）
        _valueHolder = new ModelVisual3D();
        _markerVisual.Children.Add(_valueHolder);

        Scene3D.Children.Add(_markerVisual);

        StartMarkerAnimations();
    }

    // オーブの脈動と光の柱の明滅をループ再生
    void StartMarkerAnimations()
    {
        var pulse = new DoubleAnimation(0.86, 1.16, new System.Windows.Duration(TimeSpan.FromSeconds(1.3)))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        _orbScale!.BeginAnimation(ScaleTransform3D.ScaleXProperty, pulse);
        _orbScale.BeginAnimation(ScaleTransform3D.ScaleYProperty, pulse);
        _orbScale.BeginAnimation(ScaleTransform3D.ScaleZProperty, pulse);

        var flicker = new DoubleAnimation(0.55, 1.0, new System.Windows.Duration(TimeSpan.FromSeconds(1.7)))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        _pillarBrush!.BeginAnimation(Brush.OpacityProperty, flicker);
    }

    void UpdateMarker(Length length)
    {
        if (_markerTranslate == null || _valueHolder == null) return;

        // 現在地まで滑らかにスライド（発表映えする演出）
        double targetZ = ZForMeters(length.Meters);
        var glide = new DoubleAnimation(targetZ, new System.Windows.Duration(TimeSpan.FromSeconds(0.5)))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };
        _markerTranslate.BeginAnimation(TranslateTransform3D.OffsetZProperty, glide);

        // 現在値ピルを画像として焼き直してビルボードに載せる
        var pill = GlyphImage.Text(
            FormatNumber(length.Meters) + " m", 30, Hex("#FF05161A"), "Consolas",
            bg: Hex("#FF35E0C8"), padX: 16, padY: 8, corner: 14);
        _valueHolder.Content = new GeometryModel3D(
            BillboardMesh(pill, 0, 1.55, 0, 0.36),
            Glow(new ImageBrush(pill) { Stretch = Stretch.Fill }));
    }

    void Scene3D_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var hit = VisualTreeHelper.HitTest(Scene3D, e.GetPosition(Scene3D));
        if (hit is RayMeshGeometry3DHitTestResult r && _hitMap.TryGetValue(r.ModelHit, out double meters))
            JumpTo(meters);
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

    // 縦方向グロー（支柱用：下=明るい→上=透明）
    static Brush VerticalGlow(string bottomHex, string topHex, double fade)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0), Opacity = fade };
        b.GradientStops.Add(new GradientStop(Col(bottomHex), 0));
        b.GradientStops.Add(new GradientStop(Col(topHex), 1));
        return b;
    }

    GeometryModel3D AddModel(MeshGeometry3D mesh, Material material)
    {
        var model = new GeometryModel3D(mesh, material) { BackMaterial = material };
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

    // UV 球（現在地マーカー用）
    static MeshGeometry3D SphereMesh(double r, int stacks = 18, int slices = 28)
    {
        var m = new MeshGeometry3D();
        for (int i = 0; i <= stacks; i++)
        {
            double phi = Math.PI * i / stacks;
            double y = Math.Cos(phi) * r, rr = Math.Sin(phi) * r;
            for (int j = 0; j <= slices; j++)
            {
                double th = 2 * Math.PI * j / slices;
                double x = rr * Math.Cos(th), z = rr * Math.Sin(th);
                m.Positions.Add(new Point3D(x, y, z));
                var n = new Vector3D(x, y, z); n.Normalize();
                m.Normals.Add(n);
            }
        }
        int cols = slices + 1;
        for (int i = 0; i < stacks; i++)
            for (int j = 0; j < slices; j++)
            {
                int a = i * cols + j, b = a + 1, c = a + cols, d = c + 1;
                m.TriangleIndices.Add(a); m.TriangleIndices.Add(c); m.TriangleIndices.Add(b);
                m.TriangleIndices.Add(b); m.TriangleIndices.Add(c); m.TriangleIndices.Add(d);
            }
        return m;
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
