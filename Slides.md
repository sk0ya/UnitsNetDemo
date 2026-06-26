---
marp: true
theme: default
paginate: true
title: UnitsNet 入門 — 単位を型で守る
---

<!-- _paginate: false -->

# UnitsNet 入門
## 単位を「型」で守る

物理量の取り違えバグを、コンパイル時・実行時に防ぐ .NET ライブラリ

---

<!-- _paginate: false -->

# 今日の流れ

1. **問題** — なぜ「ただの数値」は危ないのか
2. **UnitsNet とは** — 単位を型にするという発想
3. **使い方** — 作る・変換する・計算する
4. **導入とまとめ**

---

<!-- _class: lead -->

# 1. 問題
## なぜ「ただの数値」は危ないのか

---

# 数値には単位の情報が無い

```csharp
double distance = 100;   // ← m? km? マイル?
double time     = 2;     // ← 秒? 時間?
double speed    = distance / time;   // 単位は…？
```

- 変数名やコメントに頼るしかない
- 単位を間違えても **コンパイラは何も言わない**
- レビューでも気づきにくい

> 単位は「人間の頭の中」にしか無い。

---

# 代償は現実に起きた — Mars Climate Orbiter

<small>1999年9月23日 — 探査機を喪失（被害額 約3.3億ドル）</small>

- 地上ソフトはスラスター力積を **ポンド力秒 (lbf·s)** で出力
- 飛行ソフトはそれを **ニュートン秒 (N·s)** と解釈
- **1 lbf·s = 4.4482 N·s** — 約4.45倍のズレが軌道補正に蓄積
- 近火点高度 226km の予定が約57kmまで降下 → 火星大気で燃え尽きた

> 原因は、たった一つの「単位の取り違え」。

---

<!-- _class: lead -->

# 2. UnitsNet とは
## 単位を型にするという発想

---

# 物理量を「数値 + 単位」の型で扱う

```csharp
double  x = 100;                    // ただの数値

Length  L = Length.FromMeters(100); // 「長さ100m」という量
```

- `Length` `Mass` `Speed` `Duration` … **物理量ごとに型**がある
- 内部表現は1つ。「どの単位で読むか」は後から選ぶだけ
- 違う物理量は **型レベルで混ざらない**

> 単位をコメントではなく、型に持たせる。

---

# Before / After

<div class="columns">

```csharp
// ❌ 単位なし
double impulse = 1.0;   // 何の単位?

// N·s のつもりで使ってしまう
Apply(impulse);

// コンパイラは何も言わない
// → 4.45倍のズレに気づけない
```

```csharp
// ✅ 単位付きの型
Impulse impulse =
    Impulse.FromPoundForceSeconds(1.0);

// 別単位は自動換算
double ns = impulse.NewtonSeconds; // 4.4482

// 取り違えはコンパイルで防げる
Apply(impulse);
```

</div>

---

<!-- _class: lead -->

# 3. 使い方
## 作る・変換する・計算する

---

# 作る・変換する

```csharp
// さまざまな単位から生成
Length   altitude = Length.FromKilometers(226);
Mass     mass     = Mass.FromKilograms(338);

// 単位をまたいだ変換も簡単（換算係数を自分で書かない）
double miles = altitude.Miles;   // 140.4 マイル
double feet  = altitude.Feet;    // 741,469 フィート
```

> 換算の正しさは UnitsNet が保証する。

---

# 比較・演算も型安全に

```csharp
Length tower = Length.FromMeters(333);        // 東京タワー
Length fuji  = Length.FromKilometers(3.776);  // 富士山

bool   taller = fuji > tower;   // 単位が違っても自動でそろえて比較 → true
double ratio  = fuji / tower;   // 富士山は東京タワー約11.3個ぶん
Length total  = tower + fuji;   // 4,109 m
```

---

# 次元アルゲブラ — 計算すると型が変わる

```csharp
Speed v = Length.FromKilometers(100) / Duration.FromHours(2);  // 50 km/h
```

- `Length / Duration` → **Speed**
- `Speed * Duration` → **Length**
- 次元の合わない組み合わせは **演算子が無い＝そもそも書けない**

> 物理法則がそのまま型システムに乗る。

---

# その他の機能

- **自然言語パース** — `Length.TryParse("15 km", out var len)`
- **万能コンバータ** — `UnitConverter.ConvertByName`（135種の量に対応）
- **書式 & ローカライズ** — 文化ごとの表記・カスタム略称
- 比較演算子・四則演算・`ToString` 書式指定をフルサポート

---

<!-- _class: lead -->

# 4. 導入とまとめ

---

# 導入はかんたん

- NuGet で入れるだけ — `dotnet add package UnitsNet`
- `double` を `Length` / `Mass` / `Speed` … に置き換えていく
- 既存コードとの境界では `.Meters` 等で `double` に戻せる

> 小さく導入して、危ないところから型で固める。

---

# まとめ

- **単位の取り違えは現実に重大事故を起こす**（Mars Climate Orbiter）
- UnitsNet は物理量を「単位付きの型」として扱う
  - 生成・変換・比較・演算がすべて型安全
  - 次元の合わない計算はコンパイルエラー
- 導入は `double` を物理量の型に置き換えるだけ

> 単位はコメントではなく、型で守る。

<small>UnitsNet: https://github.com/angularsen/UnitsNet</small>

---

<style>
.columns {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 1rem;
}
section.lead h1 { font-size: 2.2em; }
</style>
