namespace MarsThrusterDemo;

/// <summary>
/// 画面に常時表示するコード断片。実際に Simulation.cs で動いているロジックと対応している。
/// </summary>
public static class CodeSnippets
{
    // UnitsNet を使わない、事故当時のような書き方(裸の double)
    public const string Buggy =
@"// ❌ 単位なしの数値(double)で力積を扱う
// 地上ソフトは lbf·s で出力。でも変数名にも型にも単位は無い。
double impulse = 1.0;          // ← これは何の単位?

// 飛行ソフト側はニュートン秒(N·s)のつもりで使ってしまう
double deltaV = impulse / spacecraftMass;
ApplyCorrection(deltaV);

// コンパイラは何も警告しない。
// 4.45倍のズレに誰も気づかないまま火星へ…";

    // UnitsNet を使う、型安全な書き方
    public const string Safe =
@"// ✅ UnitsNet なら『単位付きの量』として扱う
using UnitsNet;

// 地上ソフトの出力は ポンド力秒。型と生成メソッドに単位が明示される。
Impulse impulse = Impulse.FromPoundForceSeconds(1.0);

// 別単位で取り出すと UnitsNet が自動換算 (1 lbf·s = 4.4482 N·s)
double newtonSeconds = impulse.NewtonSeconds;   // → 4.4482

// 違う単位どうしは型レベルで混ざらない。取り違えはコンパイルで防げる。
ApplyCorrection(impulse);";

    // UnitsNet の便利さを示す追加デモ
    public const string Bonus =
@"// 💡 UnitsNet のいろいろな使い方

// さまざまな単位から生成
Length altitude = Length.FromKilometers(226);
Mass    mass    = Mass.FromKilograms(338);
Duration burn   = Duration.FromSeconds(40);

// 単位をまたいだ変換も簡単
double miles = altitude.Miles;        // 140.4 マイル
double feet  = altitude.Feet;         // 741,469 フィート

// 量どうしの演算は次元が合っていないとコンパイルエラー
Speed v = Length.FromKilometers(100) / Duration.FromHours(2);  // 50 km/h

// 比較・整形もそのまま
if (altitude < Simulation.BurnUpAltitude)
    Console.WriteLine($""危険: {altitude.ToUnit(LengthUnit.Kilometer)}"");";

    // ─────────────────────────────────────────────
    //  長さスケール変換デモ用
    // ─────────────────────────────────────────────

    // 選んだ単位から1つの Length を作る
    public const string LengthCreate =
@"// 入力された数値と単位から、単位付きの Length を1つ作る
// (mm, cm, m, km, インチ, フィート, マイル, 光年 … 何でも可)
double value = 333;
LengthUnit unit = LengthUnit.Meter;

Length length = Length.From(value, unit);

// 元が何だったかに関係なく、Length は同じ『量』を表す。
// 内部表現は1つ。あとはどの単位で取り出すかだけの問題。";

    // 1つの Length をあらゆる単位へ
    public const string LengthConvert =
@"// 1つの Length は、好きな単位のプロパティで読み出せる。
// 換算係数を自分で書く必要はない(UnitsNet が保証)。
Length length = Length.FromMeters(333);   // 東京タワー

double mm  = length.Millimeters;   // 333000
double km  = length.Kilometers;    // 0.333
double ft  = length.Feet;          // 1092.5
double mi  = length.Miles;         // 0.207
double ly  = length.LightYears;    // 3.52e-14

// 任意の単位で整形表示
string s = length.ToUnit(LengthUnit.Foot).ToString(""N1"");";

    // 量どうしの比較・演算
    public const string LengthCompare =
@"// 長さ同士は型安全に比較・演算できる。
Length tower = Length.FromMeters(333);        // 東京タワー
Length fuji  = Length.FromKilometers(3.776);  // 富士山

// 単位が違っても自動でそろえて比較
bool taller = fuji > tower;        // true

// 『富士山は東京タワー何個ぶん?』も割り算で
double ratio = fuji / tower;       // 11.3 個ぶん

// 足し算・スケール倍もそのまま
Length total = tower + fuji;       // 4,109 m
Length tenTowers = tower * 10;     // 3,330 m";
}
