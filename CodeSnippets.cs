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
}
