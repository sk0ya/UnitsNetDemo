using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MarsThrusterDemo;

/// <summary>
/// 火星探査機スラスター事故シミュレーション。
/// 同じ入力値から「単位を取り違えた探査機(赤)」と
/// 「UnitsNet で正しく換算した探査機(シアン)」を同時に飛ばして対比する。
/// </summary>
public partial class MarsThrusterView : UserControl
{
    // --- キャンバス座標系 (論理サイズ 660 x 600) ---
    const double CanvasW = 660, CanvasH = 600;
    const double Cx = 360, Cy = 300;     // 火星の中心
    const double MarsR = 88;             // 火星の見かけ半径(px)
    const double AltScale = 0.6;         // 高度 1km あたりの px(視認性のため誇張)
    const double ApproachExtra = 150;    // 接近時に外側へ膨らむ量(px)

    double AtmosphereR => MarsR + Simulation.BurnUpAltitude.Kilometers * AltScale;
    double OrbitR => MarsR + Simulation.TargetPeriapsis.Kilometers * AltScale;

    // 史実の地上ソフト出力値(本来の単位は lbf·s)。事故は値ではなく単位の取り違えが原因。
    const double GroundValue = 1.0;

    readonly DispatcherTimer _timer;
    readonly Random _rng = new();

    // 動的に描く要素(リセットで作り直す)
    Polyline? _buggyTrail, _safeTrail;
    FrameworkElement? _buggyProbe, _safeProbe;
    List<Point> _buggyPath = new(), _safePath = new();
    readonly List<Point> _safeTrailPts = new();   // 正常機が実際に通った点(周回のラップをまたいでも連続する尾)
    int _buggyIndex, _safeIndex;
    int _buggyExplodeIndex;
    int _safeApproachCount, _safeOrbitCount;
    bool _running, _exploded;

    public MarsThrusterView()
    {
        InitializeComponent();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnTick;

        Loaded += (_, _) =>
        {
            BuildStaticScene();
            BuildPaths();
            ResetProbes();
            UpdateNumbers();
            ShowCode(CodeSnippets.Buggy, "事故当時のような書き方。型も変数名も単位を持たないため、コンパイラは取り違えを検出できません。");
        };
    }

    // ============================================================
    //  静的シーン(星・火星・軌道リング)
    // ============================================================
    void BuildStaticScene()
    {
        SpaceCanvas.Children.Clear();

        // 星
        for (int i = 0; i < 150; i++)
        {
            double size = _rng.NextDouble() * 2.2 + 0.4;
            var star = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = Brushes.White,
                Opacity = _rng.NextDouble() * 0.7 + 0.15
            };
            Canvas.SetLeft(star, _rng.NextDouble() * CanvasW);
            Canvas.SetTop(star, _rng.NextDouble() * CanvasH);
            SpaceCanvas.Children.Add(star);

            // 一部の星はゆっくり瞬かせる
            if (i % 5 == 0)
            {
                var anim = new DoubleAnimation(star.Opacity, 0.1,
                    new Duration(TimeSpan.FromSeconds(_rng.NextDouble() * 2 + 1.5)))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                star.BeginAnimation(OpacityProperty, anim);
            }
        }

        // 大気圏(燃失)リング — 赤
        AddRing(AtmosphereR, Color.FromRgb(0xFF, 0x6B, 0x4D), 0.55);
        AddRingLabel("大気圏 — これより低いと燃失 (80km)", AtmosphereR, "#FFFF8A6B", below: true);

        // 目標軌道リング — シアン
        AddRing(OrbitR, Color.FromRgb(0x35, 0xE0, 0xC8), 0.55);
        AddRingLabel("目標の周回軌道 (226km)", OrbitR, "#FF9DEFE2", below: false);

        // 火星本体
        var marsGlow = new Ellipse
        {
            Width = MarsR * 2 + 40,
            Height = MarsR * 2 + 40,
            Fill = new RadialGradientBrush(Color.FromArgb(0x55, 0xC8, 0x5A, 0x32), Colors.Transparent)
        };
        Canvas.SetLeft(marsGlow, Cx - MarsR - 20);
        Canvas.SetTop(marsGlow, Cy - MarsR - 20);
        SpaceCanvas.Children.Add(marsGlow);

        var mars = new Ellipse
        {
            Width = MarsR * 2,
            Height = MarsR * 2,
            Fill = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.35, 0.32),
                Center = new Point(0.35, 0.32),
                RadiusX = 0.85,
                RadiusY = 0.85,
                GradientStops =
                {
                    new GradientStop(Color.FromRgb(0xE8, 0x8B, 0x5A), 0),
                    new GradientStop(Color.FromRgb(0xC4, 0x5A, 0x32), 0.5),
                    new GradientStop(Color.FromRgb(0x7A, 0x2E, 0x1C), 1)
                }
            }
        };
        Canvas.SetLeft(mars, Cx - MarsR);
        Canvas.SetTop(mars, Cy - MarsR);
        SpaceCanvas.Children.Add(mars);

        // ちょっとしたクレーター
        AddCrater(Cx - 28, Cy - 18, 22);
        AddCrater(Cx + 30, Cy + 22, 16);
        AddCrater(Cx + 8, Cy - 40, 12);

        var marsName = new TextBlock
        {
            Text = "MARS",
            Foreground = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
            FontSize = 13,
            FontWeight = FontWeights.Bold
        };
        Canvas.SetLeft(marsName, Cx - 20);
        Canvas.SetTop(marsName, Cy + MarsR - 26);
        SpaceCanvas.Children.Add(marsName);
    }

    void AddRing(double r, Color c, double opacity)
    {
        var ring = new Ellipse
        {
            Width = r * 2,
            Height = r * 2,
            Stroke = new SolidColorBrush(c),
            StrokeThickness = 1.4,
            StrokeDashArray = new DoubleCollection { 5, 6 },
            Opacity = opacity
        };
        Canvas.SetLeft(ring, Cx - r);
        Canvas.SetTop(ring, Cy - r);
        SpaceCanvas.Children.Add(ring);
    }

    void AddRingLabel(string text, double r, string hex, bool below)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            Foreground = (Brush)new BrushConverter().ConvertFromString(hex)!
        };
        Canvas.SetLeft(tb, Cx - 70);
        Canvas.SetTop(tb, below ? Cy + r + 4 : Cy - r - 20);
        SpaceCanvas.Children.Add(tb);
    }

    void AddCrater(double cx, double cy, double d)
    {
        var crater = new Ellipse
        {
            Width = d,
            Height = d * 0.8,
            Fill = new SolidColorBrush(Color.FromArgb(0x33, 0x40, 0x14, 0x0A))
        };
        Canvas.SetLeft(crater, cx - d / 2);
        Canvas.SetTop(crater, cy - d * 0.4);
        SpaceCanvas.Children.Add(crater);
    }

    // ============================================================
    //  軌道パスの生成
    // ============================================================
    void BuildPaths()
    {
        var buggy = Simulation.Run(GroundValue, convertUnits: false);
        var safe = Simulation.Run(GroundValue, convertUnits: true);

        // --- 事故機: 近火点が大気圏より低い → 接近の途中で燃失 ---
        double buggyPeriapsisR = MarsR + buggy.Periapsis.Kilometers * AltScale;
        _buggyPath = new List<Point>();
        _buggyExplodeIndex = int.MaxValue;
        for (double a = 180; a >= 60; a -= 0.6)
        {
            double cos = Math.Cos(a * Math.PI / 180);
            double r = buggyPeriapsisR + ApproachExtra * cos * cos;
            _buggyPath.Add(Polar(a, r));
            if (r <= AtmosphereR && _buggyExplodeIndex == int.MaxValue)
                _buggyExplodeIndex = _buggyPath.Count - 1;   // 大気圏に突入した瞬間
        }

        // --- 正常機: 近火点で目標リングに乗り、そのまま周回 ---
        double safePeriapsisR = OrbitR;
        _safePath = new List<Point>();
        for (double a = 180; a >= 90; a -= 0.6)   // 接近
        {
            double cos = Math.Cos(a * Math.PI / 180);
            double r = safePeriapsisR + ApproachExtra * cos * cos;
            _safePath.Add(Polar(a, r));
        }
        _safeApproachCount = _safePath.Count;
        for (double a = 90; a > 90 - 360; a -= 0.6)   // 周回(1周ぶん)
            _safePath.Add(Polar(a, safePeriapsisR));
        _safeOrbitCount = _safePath.Count - _safeApproachCount;
    }

    Point Polar(double angleDeg, double r)
    {
        double a = angleDeg * Math.PI / 180;
        return new Point(Cx + r * Math.Cos(a), Cy - r * Math.Sin(a));
    }

    // ============================================================
    //  探査機(動的要素)のリセット
    // ============================================================
    void ResetProbes()
    {
        _timer.Stop();
        _running = false;
        _exploded = false;
        _buggyIndex = 0;
        _safeIndex = 0;
        _safeTrailPts.Clear();

        // 既存の動的要素を消す
        foreach (var el in SpaceCanvas.Children.OfType<FrameworkElement>()
                     .Where(e => e.Tag as string == "dynamic").ToList())
            SpaceCanvas.Children.Remove(el);

        _buggyTrail = MakeTrail(Color.FromRgb(0xFF, 0x6B, 0x4D));
        _safeTrail = MakeTrail(Color.FromRgb(0x35, 0xE0, 0xC8));
        SpaceCanvas.Children.Add(_buggyTrail);
        SpaceCanvas.Children.Add(_safeTrail);

        _buggyProbe = MakeProbe(Color.FromRgb(0xFF, 0x8A, 0x6B));
        _safeProbe = MakeProbe(Color.FromRgb(0x6B, 0xF0, 0xDE));
        SpaceCanvas.Children.Add(_buggyProbe);
        SpaceCanvas.Children.Add(_safeProbe);

        PlaceProbe(_buggyProbe, _buggyPath[0]);
        PlaceProbe(_safeProbe, _safePath[0]);

        RunButton.Content = "▶  シミュレーション開始";
    }

    Polyline MakeTrail(Color c) => new()
    {
        Stroke = new SolidColorBrush(Color.FromArgb(0xCC, c.R, c.G, c.B)),
        StrokeThickness = 2.4,
        StrokeLineJoin = PenLineJoin.Round,
        Tag = "dynamic",
        Effect = new DropShadowEffect { Color = c, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.8 }
    };

    FrameworkElement MakeProbe(Color c)
    {
        var dot = new Ellipse
        {
            Width = 13,
            Height = 13,
            Fill = new SolidColorBrush(c),
            Stroke = Brushes.White,
            StrokeThickness = 1.5,
            Tag = "dynamic",
            Effect = new DropShadowEffect { Color = c, BlurRadius = 16, ShadowDepth = 0, Opacity = 1 }
        };
        return dot;
    }

    void PlaceProbe(FrameworkElement probe, Point p)
    {
        Canvas.SetLeft(probe, p.X - probe.Width / 2);
        Canvas.SetTop(probe, p.Y - probe.Height / 2);
    }

    // ============================================================
    //  アニメーション
    // ============================================================
    void OnTick(object? sender, EventArgs e)
    {
        double step = SpeedSlider.Value * 1.6;

        // --- 事故機 ---
        if (!_exploded)
        {
            _buggyIndex = (int)Math.Min(_buggyIndex + step, _buggyPath.Count - 1);
            if (_buggyIndex >= _buggyExplodeIndex)
            {
                Explode(_buggyPath[Math.Min(_buggyExplodeIndex, _buggyPath.Count - 1)]);
            }
            else
            {
                PlaceProbe(_buggyProbe!, _buggyPath[_buggyIndex]);
                ExtendTrail(_buggyTrail!, _buggyPath, 0, _buggyIndex, int.MaxValue);
            }
        }

        // --- 正常機(到達後は周回し続ける) ---
        int safeMax = _safePath.Count - 1;
        double next = _safeIndex + step;
        if (next > safeMax)
            next = _safeApproachCount + ((next - _safeApproachCount) % _safeOrbitCount);
        _safeIndex = (int)next;
        PlaceProbe(_safeProbe!, _safePath[_safeIndex]);

        // 彗星のような尾: 実際に通過した点を順に貯め、直近 240 点だけ残す。
        // 絶対インデックスではなく通過順で持つので、周回のラップをまたいでも尾が連続する。
        const int TrailLen = 240;
        _safeTrailPts.Add(_safePath[_safeIndex]);
        if (_safeTrailPts.Count > TrailLen)
            _safeTrailPts.RemoveRange(0, _safeTrailPts.Count - TrailLen);
        _safeTrail!.Points = new PointCollection(_safeTrailPts);
    }

    void ExtendTrail(Polyline trail, List<Point> path, int from, int to, int max)
    {
        var pts = new PointCollection();
        int start = Math.Max(0, to - max);
        start = Math.Max(start, from);
        for (int i = start; i <= to && i < path.Count; i++)
            pts.Add(path[i]);
        trail.Points = pts;
    }

    void Explode(Point at)
    {
        if (_exploded) return;
        _exploded = true;

        SpaceCanvas.Children.Remove(_buggyProbe);

        // 衝撃波リング
        for (int i = 0; i < 3; i++)
        {
            var ring = new Ellipse
            {
                Width = 6,
                Height = 6,
                Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x4D)),
                StrokeThickness = 3,
                Tag = "dynamic"
            };
            Canvas.SetLeft(ring, at.X - 3);
            Canvas.SetTop(ring, at.Y - 3);
            SpaceCanvas.Children.Add(ring);
            AnimateBurst(ring, at, 70 + i * 26, 0.5 + i * 0.12);
        }

        // 中心のフラッシュ
        var flash = new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = new RadialGradientBrush(Color.FromRgb(0xFF, 0xE0, 0x9A), Color.FromArgb(0, 0xFF, 0x4D, 0x2E)),
            Tag = "dynamic"
        };
        Canvas.SetLeft(flash, at.X - 5);
        Canvas.SetTop(flash, at.Y - 5);
        SpaceCanvas.Children.Add(flash);
        AnimateBurst(flash, at, 90, 0.0);

        var label = new TextBlock
        {
            Text = "💥 探査機消失",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x6B)),
            Tag = "dynamic"
        };
        Canvas.SetLeft(label, at.X - 30);
        Canvas.SetTop(label, at.Y - 44);
        SpaceCanvas.Children.Add(label);

        StatusText.Text = "💥 単位を取り違えた探査機は高度 " +
            Simulation.Run(GroundValue, false).Periapsis.ToUnit(UnitsNet.Units.LengthUnit.Kilometer).ToString("N1") +
            " で大気圏に突入し燃え尽きました。一方、UnitsNet 機は周回軌道へ。";
    }

    void AnimateBurst(Shape shape, Point center, double targetSize, double endOpacity)
    {
        var dur = new Duration(TimeSpan.FromSeconds(0.9));
        var grow = new DoubleAnimation(shape.Width, targetSize, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var growH = new DoubleAnimation(shape.Height, targetSize, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var fade = new DoubleAnimation(1, endOpacity, dur);

        grow.Completed += (_, _) => { };
        shape.BeginAnimation(WidthProperty, grow);
        shape.BeginAnimation(HeightProperty, growH);
        shape.BeginAnimation(OpacityProperty, fade);

        // サイズ変化に合わせて中心を保つ
        var moveX = new DoubleAnimation(center.X - 3, center.X - targetSize / 2, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var moveY = new DoubleAnimation(center.Y - 3, center.Y - targetSize / 2, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        shape.BeginAnimation(Canvas.LeftProperty, moveX);
        shape.BeginAnimation(Canvas.TopProperty, moveY);
    }

    // ============================================================
    //  数値表示(UnitsNet で実計算)
    // ============================================================
    void UpdateNumbers()
    {
        var buggy = Simulation.Run(GroundValue, convertUnits: false);
        var safe = Simulation.Run(GroundValue, convertUnits: true);

        BuggyApplied.Text = $"適用した力積: {buggy.AppliedImpulse.NewtonSeconds:N3} N·s";
        BuggyPeriapsis.Text = $"到達近火点: {buggy.Periapsis.Kilometers:N1} km";
        BuggyResult.Text = buggy.Survived ? "✅ 周回成功" : "💥 火星大気で燃え尽きた";

        SafeApplied.Text = $"適用した力積: {safe.AppliedImpulse.NewtonSeconds:N3} N·s";
        SafePeriapsis.Text = $"到達近火点: {safe.Periapsis.Kilometers:N1} km";
        SafeResult.Text = safe.Survived ? "✅ 予定どおり周回軌道に投入" : "💥 燃失";
    }

    // ============================================================
    //  イベントハンドラ
    // ============================================================
    void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            _timer.Stop();
            _running = false;
            RunButton.Content = "▶  再開";
            return;
        }

        // 既に終わっていれば最初から
        if (_exploded || _safeIndex >= _safePath.Count - 1)
        {
            BuildPaths();
            ResetProbes();
        }

        _running = true;
        RunButton.Content = "❚❚  一時停止";
        StatusText.Text = "🛰 2機の探査機が火星へ接近中… 同じ入力値でも、単位の扱いだけで運命が分かれます。";
        _timer.Start();
    }

    void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        BuildPaths();
        ResetProbes();
        UpdateNumbers();
        StatusText.Text = "「▶ シミュレーション開始」を押すと、同じ入力値から2機の探査機が火星へ向かいます。";
    }

    void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (sender == TabBuggy)
            ShowCode(CodeSnippets.Buggy, "事故当時のような書き方。型も変数名も単位を持たないため、コンパイラは取り違えを検出できません。");
        else if (sender == TabSafe)
            ShowCode(CodeSnippets.Safe, "UnitsNet 版。単位は型に埋め込まれ、別単位の値を混同しようとするとコンパイルエラーになります。");
        else
            ShowCode(CodeSnippets.Bonus, "UnitsNet は長さ・質量・速度など数百の物理量に対応。生成・変換・演算・比較がすべて型安全です。");
    }

    void ShowCode(string code, string note)
    {
        CodeHighlighter.Render(CodeText, code);
        CodeNote.Text = note;
    }
}
