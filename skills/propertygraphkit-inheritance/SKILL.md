---
name: propertygraphkit-inheritance
description: PropertyGraphKit の継承モデル、スキーマ、コレクションの上書き、通知、Undo/Redo、または InheritableObject の Source Generator と診断を変更・レビューするときに使用する。
---

# 継承モデルと Source Generator

1. リポジトリルートの `INHERITANCE.md` で対象 API の契約を確認する。動的モデルと型付きモデルが共有する振る舞いは `PropertyGraphKit.Core/Inheritance/`、属性・partial 宣言の解釈とコード生成は `PropertyGraphKit.Generators/InheritableObjectGenerator.cs` を調べる。
2. 値の解決を変える場合は、ローカル上書き、親の実効値、スキーマ既定値の優先順位を確認する。明示的な `null` と上書きの解除を区別し、読み取りで履歴や上書きが増えないことを確認する。
3. コレクションを変える場合は、要素の値の編集とリスト順序・辞書キーなどの構造編集を区別する。親との値リンクは要素 ID を基準に確認し、変更に応じて並べ替え・キー変更・親要素削除からの Undo を検証する。
4. 履歴や通知を変える場合は、共有 `InheritanceContext` の Undo/Redo、トランザクション失敗時の復元、既存ビューへの通知やルートの Dispose への影響を確認する。
5. Generator を変える場合は、生成される `Definition`、コンストラクター、アクセサーのうち該当する API を確認する。生成後のコンパイルと実行時の振る舞いを確認し、診断を変更する場合は `AnalyzerReleases.*.md` も確認する。

テストを扱う前やバグを修正する前に [単体テスト作成スキル](../write-unit-tests/SKILL.md) を読む。変更範囲に応じてコマンドを実行する。

```powershell
dotnet test PropertyGraphKit.Test/PropertyGraphKit.Test.csproj
dotnet test PropertyGraphKit.Generators.Test/PropertyGraphKit.Generators.Test.csproj
dotnet run --project PropertyGraphKit.Samples
```
