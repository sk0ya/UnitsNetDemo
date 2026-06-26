# UnitsNet デモ集 — 単位を型で守る

[UnitsNet](https://github.com/angularsen/UnitsNet) を使うと、物理量を「ただの数値」ではなく
**単位付きの型** として扱えます。これにより、単位の取り違えという古典的なバグを
コンパイル時・実行時に防げます。

このリポジトリは、その威力を体感できる **WPF (.NET 9)** デスクトップアプリです。
4 つのインタラクティブなデモをタブで切り替えながら試せます。

## 必要環境

- .NET 9 SDK
- Windows（WPF アプリのため）

## 実行方法

```bash
dotnet run
```

## デモ一覧

### 🛰 火星探査機 事故シミュレーション
1999 年の **Mars Climate Orbiter** 喪失事故を再現します。地上ソフトが
ポンド力秒 (lbf·s) で出力した力積を、飛行ソフトがニュートン秒 (N·s) と
誤解釈したことで約 4.45 倍のズレが生じ、探査機は火星大気で燃え尽きました。
単位変換の ON / OFF を切り替えて、近火点高度がどう変わるかを観察できます。
（ロジック: `Simulation.cs`）

### 📏 長さスケール変換デモ
アリから地球・月までの実写画像を並べ、同じ「長さ」を mm から光年まで
さまざまな単位で表示します。`Length` 型を一貫して使い、表示単位だけを
切り替えています。（`LengthScaleView`）

### ⚗️ 次元アルゲブラ・ラボ
物理量どうしを掛ける／割ると、UnitsNet の演算子オーバーロードによって
別の物理量の **型** が返ります（例: `Length / Duration → Speed`）。
次元の合わない組み合わせは演算子が存在せず、本来ならコンパイルエラーに
なる — その様子も再現して見せます。（ロジック: `DimensionalLab.cs`）

### 🧰 テキスト & 実行時ツールボックス
実際の UnitsNet API をそのまま叩く 3 つのツール:
- **自然言語パース** — `"15 km"` のような単位付き文字列を `TryParse` で量に変換
- **万能コンバータ** — 量・単位を実行時に指定して `UnitConverter.ConvertByName` で変換（135 種の量に対応）
- **書式 & ローカライズ** — 文化ごとの表記やカスタム略称（`MapUnitToDefaultAbbreviation`）

（ロジック: `ToolboxModel.cs`）

## 構成

| ファイル | 役割 |
|---|---|
| `MainWindow.xaml(.cs)` | タブによるデモ切り替えのシェル |
| `Simulation.cs` | 火星探査機シミュレーションのモデル |
| `MarsThrusterView` | 火星探査機デモの画面 |
| `LengthScaleView` | 長さスケールデモの画面 |
| `DimensionalLab.cs` / `DimensionalLabView` | 次元アルゲブラ・ラボ |
| `ToolboxModel.cs` / `ToolboxView` | テキスト & 実行時ツールボックス |
| `CodeHighlighter.cs` / `CodeSnippets.cs` | ライブコード表示用のシンタックスハイライト |

## 使用ライブラリ

- [UnitsNet](https://www.nuget.org/packages/UnitsNet) 5.75.0

## 画像クレジット

長さスケールデモで使用している実写画像は Wikimedia Commons から取得したものです。
著作者・ライセンス・出典は [`Images/CREDITS.md`](Images/CREDITS.md) を参照してください。
再配布・公開時は各ライセンスの条件に従ってください。
