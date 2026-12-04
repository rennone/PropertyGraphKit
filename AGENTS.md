# PropertyGraphKit の作業ルール

## 構成と変更箇所

このファイルはリポジトリ全体に適用する。ドキュメントとコメントは日本語で記述する。

- `PropertyGraphKit.Core/` は UI 非依存のコアとする。`PropertyData`、編集ハンドル、`Document` の履歴を変更するときは [SPEC.md](SPEC.md) を参照する。
- `PropertyGraphKit.Core/Inheritance/` の継承・上書き・通知・履歴や、`PropertyGraphKit.Generators/` の生成コード・診断を変更またはレビューするときは、[継承モデルと Source Generator のスキル](skills/propertygraphkit-inheritance/SKILL.md) と [INHERITANCE.md](INHERITANCE.md) を参照する。
- `PropertyGraphKit.Wpf/` に UI 固有の処理を置く。型付きモデルの宣言や利用例は `PropertyGraphKit.Samples/` で確認する。
- コアと生成された型の振る舞いは `PropertyGraphKit.Test/`、Generator の出力と診断は `PropertyGraphKit.Generators.Test/` で検証する。

## 単体テストとバグ修正

単体テストの作成・変更・レビュー、またはバグ修正を行う前に、
[単体テスト作成スキル](skills/write-unit-tests/SKILL.md) を読み、その手順に従うこと。

- テストメソッドは日本語で命名する。
- Arrange・Act・Assert の AAA 形式で記述する。
- バグ修正は本体の修正前に再現テストを追加して失敗を確認し、修正後に同じテストが成功することを確認する。

## 検証

変更箇所に対応するテストを先に実行する。実装変更の全体確認はリポジトリのルートから行う。共通設定は `Directory.Build.props` にあり、コンパイラー警告はエラーとして扱われる。

```powershell
dotnet build PropertyGraphKit.sln
dotnet test PropertyGraphKit.sln --no-build
```

公開 API や生成された型の利用方法を変更した場合は、関連する説明とサンプルも確認する。

## コミットとプッシュ

このリポジトリで Codex が実装作業を行うときは、検証後に作業内容をコミットし、作業ブランチの追跡先にプッシュする。ユーザーから個別の指示がある場合は、その指示に従う。
