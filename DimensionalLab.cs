using System.Globalization;
using UnitsNet;
using UnitsNet.Units;

namespace MarsThrusterDemo;

/// <summary>
/// 「次元アルゲブラ・ラボ」の計算モデル。
/// 物理量どうしを掛ける/割ると、UnitsNet の演算子オーバーロードによって
/// 別の物理量の『型』が返る。次元が合わない組み合わせはそもそも演算子が
/// 定義されておらず、本来ならコンパイルエラーになる — それを再現して見せる。
/// ここで計算している値は、すべて実際の UnitsNet の演算子で求めたもの。
/// </summary>
public static class DimensionalLab
{
    /// <summary>パレットに並べる物理量1種。Var/Ctor はライブコード表示にそのまま使う。</summary>
    public record Operand(string Type, string Glyph, string Var, string Ctor, string Sample);

    /// <summary>演算の結果。成功なら結果の型と実値、失敗ならコンパイルエラー文。</summary>
    public record Reaction(
        bool Ok, string ResultType, string ResultGlyph, string ResultValue,
        string Equation, string Code, string Error, string Note);

    // 画面のパレットに並ぶ物理量(順番＝表示順)
    public static readonly IReadOnlyList<Operand> Palette = new List<Operand>
    {
        new("Length",       "📏", "distance", "Length.FromKilometers(100)",                  "100 km"),
        new("Duration",     "⏱",  "time",     "Duration.FromHours(2)",                       "2 h"),
        new("Mass",         "⚖️",  "mass",     "Mass.FromKilograms(1500)",                    "1,500 kg"),
        new("Speed",        "🚗", "speed",    "Speed.FromKilometersPerHour(50)",             "50 km/h"),
        new("Acceleration", "⬇️",  "accel",    "Acceleration.FromMetersPerSecondSquared(9.80665)", "9.81 m/s²"),
        new("Force",        "💪", "force",    "Force.FromKilonewtons(14.71)",                "14.71 kN"),
        new("Area",         "🟦",  "area",     "Area.FromSquareMeters(50)",                   "50 m²"),
        new("Volume",       "🧊", "volume",   "Volume.FromCubicMeters(20)",                  "20 m³"),
        new("Power",        "🔌", "power",    "Power.FromKilowatts(1.5)",                    "1.5 kW"),
        new("Energy",       "⚡", "energy",   "Energy.FromKilowattHours(5)",                 "5 kWh"),
        new("Density",      "🧱", "density",  "Density.FromKilogramsPerCubicMeter(1000)",    "1,000 kg/m³"),
    };

    // パレットの Sample 表記と一致する、計算用のサンプル量
    static readonly Length L = Length.FromKilometers(100);
    static readonly Duration T = Duration.FromHours(2);
    static readonly Mass M = Mass.FromKilograms(1500);
    static readonly Speed V = Speed.FromKilometersPerHour(50);
    static readonly Acceleration G = Acceleration.FromMetersPerSecondSquared(9.80665);
    static readonly Force F = Force.FromKilonewtons(14.71);
    static readonly Area Ar = Area.FromSquareMeters(50);
    static readonly Volume Vo = Volume.FromCubicMeters(20);
    static readonly Power Pw = Power.FromKilowatts(1.5);
    static readonly Energy En = Energy.FromKilowattHours(5);
    static readonly Density De = Density.FromKilogramsPerCubicMeter(1000);

    // 「左 op 右」→(結果の型, 実値を返す関数)。値はすべて UnitsNet の演算子で算出。
    static readonly Dictionary<string, (string Type, Func<string> Val)> Combos = new()
    {
        ["Length÷Duration"]    = ("Speed",        () => Fmt(L / T, SpeedUnit.KilometerPerHour)),
        ["Speed×Duration"]     = ("Length",       () => Fmt(V * T, LengthUnit.Kilometer)),
        ["Duration×Speed"]     = ("Length",       () => Fmt(T * V, LengthUnit.Kilometer)),
        ["Length÷Speed"]       = ("Duration",     () => Fmt(L / V, DurationUnit.Hour)),
        ["Speed÷Duration"]     = ("Acceleration", () => Fmt(V / T, AccelerationUnit.MeterPerSecondSquared)),
        ["Mass×Acceleration"]  = ("Force",        () => Fmt(M * G, ForceUnit.Kilonewton)),
        ["Acceleration×Mass"]  = ("Force",        () => Fmt(G * M, ForceUnit.Kilonewton)),
        ["Force÷Mass"]         = ("Acceleration", () => Fmt(F / M, AccelerationUnit.MeterPerSecondSquared)),
        ["Force÷Area"]         = ("Pressure",     () => Fmt(F / Ar, PressureUnit.Pascal)),
        ["Power×Duration"]     = ("Energy",       () => Fmt(Pw * T, EnergyUnit.KilowattHour)),
        ["Duration×Power"]     = ("Energy",       () => Fmt(T * Pw, EnergyUnit.KilowattHour)),
        ["Energy÷Duration"]    = ("Power",        () => Fmt(En / T, PowerUnit.Kilowatt)),
        ["Energy÷Power"]       = ("Duration",     () => Fmt(En / Pw, DurationUnit.Hour)),
        ["Mass÷Volume"]        = ("Density",      () => Fmt(M / Vo, DensityUnit.KilogramPerCubicMeter)),
        ["Density×Volume"]     = ("Mass",         () => Fmt(De * Vo, MassUnit.Kilogram)),
        ["Volume×Density"]     = ("Mass",         () => Fmt(Vo * De, MassUnit.Kilogram)),
        ["Area×Length"]        = ("Volume",       () => Fmt(Ar * L, VolumeUnit.CubicMeter)),
        ["Length×Area"]        = ("Volume",       () => Fmt(L * Ar, VolumeUnit.CubicMeter)),
    };

    // 結果の型 → 絵文字(パレット外の Pressure などもここで補う)
    static readonly Dictionary<string, string> Glyphs = new()
    {
        ["Pressure"] = "🎈",
    };

    static string Fmt(IQuantity q, Enum unit)
        => q.ToUnit(unit).ToString("g3", CultureInfo.InvariantCulture);

    static Operand Find(string type) => Palette.First(p => p.Type == type);

    static string GlyphOf(string type)
        => Palette.FirstOrDefault(p => p.Type == type)?.Glyph
           ?? (Glyphs.TryGetValue(type, out var g) ? g : "✨");

    /// <summary>左右の物理量と演算子(× / ÷)から、型安全な演算の結果を求める。</summary>
    public static Reaction Combine(string left, string op, string right)
    {
        var a = Find(left);
        var b = Find(right);
        string sym = op == "×" ? "*" : "/";
        string key = $"{left}{op}{right}";

        if (Combos.TryGetValue(key, out var c))
        {
            string disp = c.Val();
            string code =
$@"{a.Type} {a.Var} = {a.Ctor};
{b.Type} {b.Var} = {b.Ctor};

// 次元が一致するので {c.Type} 型が返る
{c.Type} result = {a.Var} {sym} {b.Var};   // → {disp}";

            return new Reaction(
                Ok: true,
                ResultType: c.Type,
                ResultGlyph: GlyphOf(c.Type),
                ResultValue: disp,
                Equation: $"{a.Sample}  {op}  {b.Sample}  =  {disp}",
                Code: code,
                Error: "",
                Note: $"{left} {op} {right} の次元は {c.Type} と一致。UnitsNet が演算子を提供し、結果も {c.Type} 型で受け取れます。");
        }

        // 演算子が定義されていない＝コンパイルエラーになる組み合わせ
        string err = $"error CS0019: 演算子 '{sym}' を型 '{left}' と '{right}' に適用することはできません";
        string badCode =
$@"{a.Type} {a.Var} = {a.Ctor};
{b.Type} {b.Var} = {b.Ctor};

var result = {a.Var} {sym} {b.Var};
// {err}";

        return new Reaction(
            Ok: false,
            ResultType: "",
            ResultGlyph: "🚫",
            ResultValue: "",
            Equation: $"{a.Sample}  {op}  {b.Sample}  =  ？",
            Code: badCode,
            Error: err,
            Note: $"{left} と {right} を {op} しても意味のある次元になりません。UnitsNet は演算子を用意しておらず、実行する前にコンパイルで弾かれます。");
    }
}
