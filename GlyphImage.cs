using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MarsThrusterDemo;

/// <summary>
/// 文字・絵文字を高解像度ビットマップにレンダリングするヘルパー。
/// 3D シーンのビルボード用テクスチャや、現在値ピルの画像化に使う。
/// WPF のテキスト描画パイプライン（dc.DrawText）をそのまま通すので、
/// 画面に出る絵文字と同じ見た目のまま画像（BitmapSource）になる。
/// </summary>
public static class GlyphImage
{
    const double Dpi = 288;   // 3倍解像度（96 * 3）で焼いて拡大に耐える

    /// <summary>
    /// テキスト/絵文字を BitmapSource にする。
    /// bg を指定すると角丸の背景（ピル）も一緒に描く。
    /// </summary>
    public static BitmapSource Text(
        string text, double fontSize, Brush fg,
        string fontFamily = "Segoe UI Emoji",
        Brush? bg = null, double padX = 0, double padY = 0, double corner = 0)
    {
        var typeface = new Typeface(
            new FontFamily(fontFamily), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        var ft = new FormattedText(
            text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            typeface, fontSize, fg, 1.0);

        double tw = ft.WidthIncludingTrailingWhitespace;
        double th = ft.Height;
        double w = Math.Max(1, tw + padX * 2);
        double h = Math.Max(1, th + padY * 2);

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (bg != null)
                dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, w, h), corner, corner);
            dc.DrawText(ft, new Point(padX, padY));
        }

        double scale = Dpi / 96.0;
        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale),
            Dpi, Dpi, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}
