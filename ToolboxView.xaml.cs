using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UnitsNet;

namespace MarsThrusterDemo;

/// <summary>
/// テキスト &amp; 実行時ツールボックス。3つのサブタブで UnitsNet の
/// パース / 動的変換 / 書式・ローカライズ を見せる。
/// </summary>
public partial class ToolboxView : UserControl
{
    static readonly Brush OkBg     = Brush("#2235E0C8");
    static readonly Brush OkBorder = Brush("#3335E0C8");
    static readonly Brush ErrBg    = Brush("#22FF6B4D");
    static readonly Brush ErrBorder= Brush("#55FF6B4D");

    bool _ready;

    public ToolboxView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (_ready) return;
            InitParse();
            InitConvert();
            _ready = true;
            ShowSub(SubParse);
        };
    }

    // ============================================================
    //  サブタブ切り替え
    // ============================================================
    void Sub_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        ShowSub((RadioButton)sender);
    }

    void ShowSub(RadioButton tab)
    {
        PanelParse.Visibility   = tab == SubParse   ? Visibility.Visible : Visibility.Collapsed;
        PanelConvert.Visibility = tab == SubConvert ? Visibility.Visible : Visibility.Collapsed;
        PanelFormat.Visibility  = tab == SubFormat  ? Visibility.Visible : Visibility.Collapsed;

        if (tab == SubParse)        { HeaderBadge.Text = "⌨️ Parse / TryParse"; RunParse(); }
        else if (tab == SubConvert) { HeaderBadge.Text = "🔄 UnitConverter.ConvertByName"; RunConvert(); }
        else                        { HeaderBadge.Text = "🎨 CultureInfo / 略称登録"; RunFormat(); }
    }

    // ============================================================
    //  ① 自然言語パース
    // ============================================================
    void InitParse()
    {
        foreach (var k in ToolboxModel.ParseKinds)
            ParseTypeBox.Items.Add(k.Name);
        ParseTypeBox.SelectedIndex = 0;
    }

    void ParseTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var kind = ToolboxModel.ParseKinds[ParseTypeBox.SelectedIndex];
        ParseInput.Text = kind.Example;   // 例文を入れる → TextChanged で RunParse
    }

    void ParseInput_TextChanged(object sender, TextChangedEventArgs e) { if (_ready) RunParse(); }

    void RunParse()
    {
        if (ParseTypeBox.SelectedIndex < 0) return;
        var kind = ToolboxModel.ParseKinds[ParseTypeBox.SelectedIndex];
        string input = ParseInput.Text;
        var (ok, value) = kind.Parse(input);

        ParseGrid.Children.Clear();

        if (ok && value is not null)
        {
            ParseStatus.Text = $"✅ パース成功 → {kind.Name} 型として「{value.ToString(ToolboxModel.Invariant)}」と解釈されました。";
            ParseStatusBorder.Background = OkBg;
            ParseStatusBorder.BorderBrush = OkBorder;

            foreach (var (unit, val) in ToolboxModel.Expand(value))
                ParseGrid.Children.Add(Card(unit, val));
        }
        else
        {
            ParseStatus.Text = $"❌ TryParse は false。「{input}」は {kind.Name} として解釈できませんでした(例: {kind.Example})。";
            ParseStatusBorder.Background = ErrBg;
            ParseStatusBorder.BorderBrush = ErrBorder;
        }

        CodeHighlighter.Render(CodeText,
$@"// 単位つきの文字列をそのまま量に変換する
string text = ""{input}"";

if ({kind.Name}.TryParse(text, out {kind.Name} value))
    Console.WriteLine(value);   // {(ok ? value!.ToString(ToolboxModel.Invariant) : "(パース失敗)")}
else
    Console.WriteLine(""解釈できない入力"");");
        CodeNote.Text = "TryParse は入力ミスを例外でなく false で返すので、ユーザー入力の検証に向いています。";
    }

    // ============================================================
    //  ② 万能コンバータ
    // ============================================================
    void InitConvert()
    {
        ConvHeadline.Text =
            $"UnitsNet が標準で知っている物理量は {ToolboxModel.QuantityCount} 種、単位は合計 {ToolboxModel.UnitCount} 個。" +
            "どれも実行時に名前で選んで変換できます(下のコンボはすべて Quantity.Infos から動的生成)。";

        foreach (var name in ToolboxModel.QuantityNames)
            QtyBox.Items.Add(name);
        QtyBox.SelectedItem = "Length";
        if (QtyBox.SelectedIndex < 0) QtyBox.SelectedIndex = 0;
    }

    void QtyBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (QtyBox.SelectedItem is not string qty) return;
        var units = ToolboxModel.UnitNamesOf(qty);

        FromBox.Items.Clear();
        ToBox.Items.Clear();
        foreach (var u in units) { FromBox.Items.Add(u); ToBox.Items.Add(u); }

        // 既定: 先頭 → 2番目(無ければ先頭)
        FromBox.SelectedIndex = 0;
        ToBox.SelectedIndex = units.Length > 1 ? 1 : 0;
        if (qty == "Length")
        {
            SelectIfPresent(FromBox, "Kilometer");
            SelectIfPresent(ToBox, "Mile");
        }
        RunConvert();
    }

    static void SelectIfPresent(ComboBox box, string item)
    {
        if (box.Items.Contains(item)) box.SelectedItem = item;
    }

    void Conv_Changed(object sender, RoutedEventArgs e) { if (_ready) RunConvert(); }

    void RunConvert()
    {
        if (QtyBox.SelectedItem is not string qty ||
            FromBox.SelectedItem is not string from ||
            ToBox.SelectedItem is not string to) return;

        bool numOk = double.TryParse(ConvValue.Text, NumberStyles.Any,
                                     ToolboxModel.Invariant, out double value);

        if (!numOk)
        {
            ConvResult.Text = "数値を入力";
            ConvSub.Text = "";
            return;
        }

        var (ok, result, error) = ToolboxModel.Convert(value, qty, from, to);
        if (ok)
        {
            ConvResult.Text = $"{value.ToString("g6", ToolboxModel.Invariant)} {from}\n= {result.ToString("g6", ToolboxModel.Invariant)} {to}";
            ConvSub.Text = $"{qty} を実行時に名前で変換しました。";
        }
        else
        {
            ConvResult.Text = "変換できません";
            ConvSub.Text = error;
        }

        CodeHighlighter.Render(CodeText,
$@"// 量も単位も『文字列』で指定 — 型を知らなくても変換できる
double result = UnitConverter.ConvertByName(
    {value.ToString("g6", ToolboxModel.Invariant)},          // 値
    ""{qty}"",      // 物理量の名前
    ""{from}"",     // 変換元の単位
    ""{to}"");      // 変換先の単位
// → {(ok ? result.ToString("g6", ToolboxModel.Invariant) : "(エラー)")}");
        CodeNote.Text = "設定ファイルや API から渡ってくる『文字列の単位』を、型を分岐せずに処理できます。";
    }

    // ============================================================
    //  ③ 書式 & ローカライズ
    // ============================================================
    void Fmt_Changed(object sender, TextChangedEventArgs e) { if (_ready) RunFormat(); }

    void RunFormat()
    {
        double meters = double.TryParse(FmtInput.Text, NumberStyles.Any,
                                        ToolboxModel.Invariant, out var m) ? m : 0;

        FmtPanel.Children.Clear();
        foreach (var (label, text) in ToolboxModel.FormatShowcase(meters))
            FmtPanel.Children.Add(FormatRow(label, text));

        CodeHighlighter.Render(CodeText,
$@"// 同じ Length を、文化やカスタム略称で表記し分ける
Length length = Length.FromMeters({meters.ToString("g6", ToolboxModel.Invariant)})
                      .ToUnit(LengthUnit.Kilometer);

length.ToString(CultureInfo.GetCultureInfo(""de-DE""));  // 小数点はカンマ

// 独自の略称を既定として登録(英語ロケールに無い日本語表記も足せる)
UnitAbbreviationsCache.Default.MapUnitToDefaultAbbreviation(
    LengthUnit.Kilometer, jaJP, ""キロメートル"");

length.ToString(jaJP);   // → 〜 キロメートル");
        CodeNote.Text = "表示は CultureInfo 任せ。標準に無い略称も MapUnitToAbbreviation で追加できます。";
    }

    // ============================================================
    //  小物
    // ============================================================
    static Border Card(string label, string value)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = Brush("#FF8FA6CC"),
            FontSize = 12
        });
        sp.Children.Add(new TextBlock
        {
            Text = value,
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 2, 0, 0)
        });
        return new Border
        {
            CornerRadius = new CornerRadius(9),
            Background = Brush("#220E1430"),
            BorderBrush = Brush("#22597DFF"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 8, 8),
            Child = sp
        };
    }

    static Border FormatRow(string label, string text)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var l = new TextBlock
        {
            Text = label,
            Foreground = Brush("#FF8FA6CC"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        var v = new TextBlock
        {
            Text = text,
            Foreground = Brush("#FF9DEFE2"),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(v, 1);
        grid.Children.Add(l);
        grid.Children.Add(v);

        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = Brush("#180E1430"),
            BorderBrush = Brush("#22597DFF"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 8),
            Child = grid
        };
    }

    static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
}
