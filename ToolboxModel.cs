using System.Globalization;
using UnitsNet;
using UnitsNet.Units;

namespace MarsThrusterDemo;

/// <summary>
/// 「テキスト & 実行時ツールボックス」3デモ分の UnitsNet ロジック。
///   ① 自然言語パース  : 単位付き文字列 → 量(TryParse)
///   ② 万能コンバータ  : 量・単位を実行時に指定して変換(UnitConverter.ConvertByName)
///   ③ 書式 & ローカライズ: 文化ごとの表記 / カスタム略称(MapUnitToAbbreviation)
/// いずれも実際の UnitsNet API をそのまま呼んでいる。
/// </summary>
public static class ToolboxModel
{
    public static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // ============================================================
    //  ① 自然言語パース
    // ============================================================
    public record ParseKind(string Name, string Example, Func<string, (bool ok, IQuantity? value)> Parse);

    public static readonly IReadOnlyList<ParseKind> ParseKinds = new List<ParseKind>
    {
        new("Length",      "15 km",   s => { var ok = Length.TryParse(s, Invariant, out var q);      return (ok, ok ? q : null); }),
        new("Mass",        "150 lb",  s => { var ok = Mass.TryParse(s, Invariant, out var q);        return (ok, ok ? q : null); }),
        new("Speed",       "90 km/h", s => { var ok = Speed.TryParse(s, Invariant, out var q);       return (ok, ok ? q : null); }),
        new("Duration",    "1.5 h",   s => { var ok = Duration.TryParse(s, Invariant, out var q);    return (ok, ok ? q : null); }),
        new("Temperature", "72 °F",   s => { var ok = Temperature.TryParse(s, Invariant, out var q); return (ok, ok ? q : null); }),
        new("Pressure",    "30 psi",  s => { var ok = Pressure.TryParse(s, Invariant, out var q);    return (ok, ok ? q : null); }),
    };

    /// <summary>パース結果の IQuantity を、その量が持つ代表単位いくつかへ展開する。</summary>
    public static IEnumerable<(string Unit, string Value)> Expand(IQuantity q, int max = 8)
    {
        foreach (var info in q.QuantityInfo.UnitInfos.Take(max))
        {
            string val;
            try { val = q.ToUnit(info.Value).ToString(Invariant); }
            catch { val = "—"; }
            yield return (info.Name, val);
        }
    }

    // ============================================================
    //  ② 万能コンバータ(実行時に量・単位を指定)
    // ============================================================
    public static string[] QuantityNames => Quantity.Names;        // 135 種
    public static int QuantityCount => Quantity.Infos.Length;
    public static int UnitCount => Quantity.Infos.Sum(i => i.UnitInfos.Length);

    public static string[] UnitNamesOf(string quantityName)
        => Quantity.Infos.First(i => i.Name == quantityName)
                         .UnitInfos.Select(u => u.Name).ToArray();

    public static (bool ok, double result, string error) Convert(
        double value, string quantity, string fromUnit, string toUnit)
    {
        try
        {
            double r = UnitConverter.ConvertByName(value, quantity, fromUnit, toUnit);
            return (true, r, "");
        }
        catch (Exception ex)
        {
            return (false, 0, ex.Message);
        }
    }

    // ============================================================
    //  ③ 書式 & ローカライズ
    // ============================================================
    static bool _abbrRegistered;

    /// <summary>キロメートルに日本語の略称「キロメートル」を一度だけ登録する。</summary>
    public static void EnsureJapaneseAbbreviation()
    {
        if (_abbrRegistered) return;
        var ja = CultureInfo.GetCultureInfo("ja-JP");
        // 既定の略称として登録 → その文化での ToString がこの表記を使うようになる
        UnitAbbreviationsCache.Default.MapUnitToDefaultAbbreviation(LengthUnit.Kilometer, ja, "キロメートル");
        _abbrRegistered = true;
    }

    /// <summary>同じ長さを、文化やカスタム略称ごとに表記し分けた一覧を返す。</summary>
    public static IEnumerable<(string Label, string Text)> FormatShowcase(double meters)
    {
        EnsureJapaneseAbbreviation();
        var length = Length.FromMeters(meters).ToUnit(LengthUnit.Kilometer);
        var ja = CultureInfo.GetCultureInfo("ja-JP");

        yield return ("既定 (invariant)", length.ToString(Invariant));
        yield return ("en-US",            length.ToString(CultureInfo.GetCultureInfo("en-US")));
        yield return ("de-DE(小数点= , )", length.ToString(CultureInfo.GetCultureInfo("de-DE")));
        yield return ("fr-FR",            length.ToString(CultureInfo.GetCultureInfo("fr-FR")));
        yield return ("ja-JP + カスタム略称", length.ToString(ja));
        yield return ("既定の略称(記号)",
            UnitAbbreviationsCache.Default.GetDefaultAbbreviation(LengthUnit.Kilometer, Invariant));
    }
}
