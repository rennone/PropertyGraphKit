# PropertyGraphKit

WPF のレベルエディターやプロパティパネル向けに、階層データの編集、Prefab に相当する親子間の継承、変更履歴を扱う C# ライブラリです。Core は UI に依存しません。

## 必要な環境

- .NET SDK 9.0 以降。型付きモデルの `partial` プロパティには C# 13 以降を使用します。
- WPF プロジェクトを含むソリューション全体のビルド・テストは Windows を前提とします。

## プロジェクト構成

| プロジェクト | 役割 |
| --- | --- |
| `PropertyGraphKit.Core` | `PropertyData` と `Document` による編集、およびスキーマベースの継承オブジェクト |
| `PropertyGraphKit.Generators` | `[Inheritable]` を付けた型のスキーマ、コンストラクター、アクセサーを生成する Roslyn Source Generator |
| `PropertyGraphKit.Samples` | 型付きモデルと動的スキーマを使った継承・編集のコンソールサンプル |
| `PropertyGraphKit.Test` | コアの編集モデル、継承、Undo/Redo、生成された型の動作を検証するテスト |
| `PropertyGraphKit.Generators.Test` | 生成コードと Generator 診断のテスト |
| `PropertyGraphKit.Wpf` | WPF 連携用のプロジェクト枠 |

`Document` ベースの編集と `InheritanceContext` ベースの編集は、それぞれ独立した履歴を持ちます。継承オブジェクトの実効値は、ローカルの上書き、親の実効値、スキーマ既定値の順で解決します。リスト・辞書では、要素の値と構造を個別に上書きできます。

## ビルドと実行

リポジトリのルートで実行してください。

```powershell
dotnet build PropertyGraphKit.sln
dotnet test PropertyGraphKit.sln --no-build
dotnet run --project PropertyGraphKit.Samples
```

## ドキュメント

- [サンプル](PropertyGraphKit.Samples/README.md) のモデルと実行例から、値の上書き・解除や Undo/Redo を確認できます。
- [継承オブジェクトの利用方法](INHERITANCE.md) に、Source Generator の参照方法、動的スキーマ、コレクション、通知の詳細があります。
- [要件定義](SPEC.md) に、詳細パネル向けのデータモデルと編集要件をまとめています。
- [作業ルール](AGENTS.md) に、変更箇所の判断と検証手順をまとめています。
