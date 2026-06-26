using UnitsNet;

namespace MarsThrusterDemo;

/// <summary>
/// 火星探査機 Mars Climate Orbiter (1999) のスラスター事故を再現する簡易モデル。
///
/// 史実: 地上の軌道計算ソフト(ロッキード社製)はスラスターの力積を
///       ポンド力秒 (lbf·s) で出力していたが、飛行ソフト(NASA/JPL製)は
///       それをニュートン秒 (N·s) として読み込んでいた。
///       1 lbf·s = 4.4482 N·s。約4.45倍のズレが軌道補正に蓄積し、
///       探査機は予定の近火点高度 226km ではなく約57kmまで降下、
///       火星大気で燃え尽きた (1999年9月23日)。
///
/// UnitsNet を使うと「数値」ではなく「単位付きの量」を扱うため、
/// この種の単位取り違えがそもそも起こらない。
/// </summary>
public static class Simulation
{
    /// <summary>安全に周回できる目標の近火点高度。</summary>
    public static readonly Length TargetPeriapsis = Length.FromKilometers(226);

    /// <summary>これより低いと火星大気で燃え尽きる高度のしきい値。</summary>
    public static readonly Length BurnUpAltitude = Length.FromKilometers(80);

    public record Result(
        double GroundValue,        // 地上ソフトが出力した「数値」(単位の表記なし)
        Impulse CorrectImpulse,    // 正しく lbf·s として解釈した力積
        Impulse AppliedImpulse,    // 飛行ソフトが実際に適用した力積
        Length Periapsis,          // 結果として到達した近火点高度
        bool Survived);            // 探査機は生き残ったか

    /// <summary>
    /// 地上ソフトが出力した力積の数値(本来の単位は lbf·s)を受け取り、
    /// 「正しく単位変換した場合」と「単位を取り違えた場合」の両方を計算する。
    /// </summary>
    /// <param name="groundValue">地上ソフトの出力値。史実では 1.0 (lbf·s)。</param>
    /// <param name="convertUnits">true なら lbf·s → N·s に正しく変換する(UnitsNetの正しい使い方)。</param>
    public static Result Run(double groundValue, bool convertUnits)
    {
        // 地上ソフトが本来意図していた力積。単位は ポンド力秒 (lbf·s)。
        Impulse correctImpulse = Impulse.FromPoundForceSeconds(groundValue);

        Impulse appliedImpulse;
        if (convertUnits)
        {
            // 正しい使い方: lbf·s として受け取り、そのまま N·s に換算して使う。
            // UnitsNet が 1 lbf·s = 4.4482 N·s の換算を自動で行う。
            appliedImpulse = correctImpulse;
        }
        else
        {
            // 事故の再現: 地上ソフトの「数値」をそのまま N·s だと思い込んで使った。
            // 数値は同じ 1.0 でも、単位が違うので力積は約 4.45 分の 1 になる。
            appliedImpulse = Impulse.FromNewtonSeconds(groundValue);
        }

        // 軌道補正がどれだけ効いたかで近火点高度が決まる(簡略化した比例モデル)。
        // 必要な力積を 100% 適用できれば目標の 226km に乗る。
        double effectiveness = appliedImpulse.NewtonSeconds / correctImpulse.NewtonSeconds;
        Length periapsis = TargetPeriapsis * effectiveness;

        bool survived = periapsis >= BurnUpAltitude;

        return new Result(groundValue, correctImpulse, appliedImpulse, periapsis, survived);
    }
}
