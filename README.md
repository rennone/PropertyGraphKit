# PropertyGraphKit

WPF のレベルエディターやプロパティパネル向けに、階層データの編集、Prefab に相当する親子間の継承、変更履歴を扱う C# ライブラリです。Core は UI に依存しません。

## 必要な環境

- .NET SDK 9.0 以降。型付きモデルの `partial` プロパティには C# 13 以降を使用します。
- WPF プロジェクトを含むソリューション全体のビルド・テストは Windows を前提とします。

## プロジェクト構成

| プロジェクト | 役割 |
| --- | --- |
| `PropertyGraphKit.Core` | スキーマベースの継承・編集・履歴・保存 |
| `PropertyGraphKit.Generators` | `[Inheritable]` を付けた型のスキーマ、コンストラクター、アクセサーを生成する Roslyn Source Generator |
| `PropertyGraphKit.Samples` | 型付きモデルと動的スキーマを使った継承・編集のコンソールサンプル |
| `PropertyGraphKit.Test` | コアの編集モデル、継承、Undo/Redo、生成された型の動作を検証するテスト |
| `PropertyGraphKit.Generators.Test` | 生成コードと Generator 診断のテスト |
| `PropertyGraphKit.Wpf` | スキーマベースの継承モデルを表示・編集する WPF 詳細パネル |
| `PropertyGraphKit.Wpf.Samples` | 親 Prefab と子インスタンスを並べて編集する WPF サンプル |

`InheritanceContext` を継承オブジェクトに渡すと、検査行とモデルの編集を一つの履歴で取り消せます。単独で作った `InheritanceContext` は独立した履歴を持ちます。継承オブジェクトの実効値は、ローカルの上書き、優先順のアセット、親の実効値、スキーマ既定値の順で解決します。リスト・辞書では、要素の値と構造を個別に上書きできます。

## 旧 API からの移行（破壊的変更）

`PropertyDataBase` 以下のノード、`Document`、専用コマンドとハンドルを削除しました。ソース・バイナリ互換性はありません。参照先を更新し、呼び出し側を修正して再ビルドしてください。

| 旧 API | 移行先 |
| --- | --- |
| `PropertyDataNumber/String/Boolean` | `ScalarSchema` に double、string、bool と既定値を指定 |
| `PropertyDataStruct`、`Register`、`GetNode` | 安定 ID の `PropertySchema` を並べた `ObjectSchema` と子モデル。値型には [StructSchema](STRUCT_MEMBERS.md) |
| `IValueSource`、`DictionaryValueSource` | 親モデルと `InheritanceAsset` を使い、`SetAssetSources` に優先順で渡す |
| `EditHandleFactory`、`EditorCommand`、`Document.Apply` | モデルの Get / Set / ClearOverride または検査行の Value / SetValue / ClearOverride |
| `PropertyDataArray`、`IArrayHandle` | `GetList<T>` と `InheritableList<T>`。同値の要素を区別するには検査リストの Remove に要素 ID を渡す |
| `Document.NodeChanged`、`NodeId` | `PropertyInspection.Rows` の各行の PropertyChanged を購読。リストでは要素 ID で追跡 |
| `Document.InheritanceContext`、Undo / Redo | 共有する `InheritanceContext` を直接作成し、各モデルに渡す |

```csharp
using PropertyGraphKit.Core.Inheritance;

var history = new InheritanceContext();
var schema = new ObjectSchema("item", [new PropertySchema("size", "Size", new ScalarSchema(typeof(double), 1d))]);
using var model = new DynamicInheritableObject(schema, context: history);
using var inspection = new PropertyInspection(model);
var row = inspection.Rows.Single();
row.SetValue(2d);
row.ClearOverride();
history.Undo(); // Size は 2
history.Redo(); // Size は 1
```

旧ノード独自の保存データは自動変換されません。旧版で既定値、親・ソース、ローカル上書きの有無と値を取り出し、項目 ID と要素 ID を割り当てて再構築してください。実効値を全項目に書き込むと親への追従が失われます。継承元を設定してから上書きだけを適用し、`InheritanceState.Capture` で保存します。既存の `InheritanceState` と WPF の `.pgk.json` の形式は変更していません。

## ビルドと実行

リポジトリのルートで実行してください。

```powershell
dotnet build PropertyGraphKit.sln
dotnet test PropertyGraphKit.sln --no-build
dotnet run --project PropertyGraphKit.Samples
```

## WPF の詳細パネル

Windows で次のコマンドを実行すると、履歴を共有する親 Prefab と子インスタンスを並べて表示します。

```powershell
dotnet run --project PropertyGraphKit.Wpf.Samples
```

親の `A` を編集して「適用」を押すと、上書きのない子の `A` が追従します。子の `A` を編集するとその行だけ上書きされ、「上書き解除」で親の値に戻ります。画面上部の「元に戻す」「やり直す」は親子の操作を適用順に扱います。「親のリストに要素を追加」を押すと、両方のパネルに要素のフィールドが表示されます。

子の「Asset から A に 42 を供給」を有効にすると、子の上書きがないときは親より先に Asset の値が使われます。チェックを外すと親の値に戻ります。

リスト名を展開すると、既定値での追加、選択した要素の削除・移動、構造の上書き解除ができます。
構造編集は「元に戻す」「やり直す」の対象です。要素を移動しても、未上書きのフィールドは同じ ID の親要素に追従します。

自分の WPF プロジェクトでは `PropertyGraphKit.Wpf` を参照し、`DetailPanel.Model` に `InheritableObject` を設定します。入れ子やリスト・辞書の実効値は、スカラーのパスごとに表示します。

```xml
<wpf:DetailPanel xmlns:wpf="clr-namespace:PropertyGraphKit.Wpf;assembly=PropertyGraphKit.Wpf"
                 Model="{Binding SelectedModel}" />
```

モデルは呼び出し側が所有し、利用を終えたら破棄してください。複数のパネルで編集履歴を共有する場合は、各モデルに同じ `InheritanceContext` を渡します。

### 外部スキーマを使った編集と保存

上部の「JSON スキーマ編集」を選ぶと、同梱の `Enemy.json` から作った親子モデルを開きます。
「定義を開く…」で別のスキーマに切り替え、親と子の実効値やリスト構造を編集できます。
「保存…」は定義と親子の編集差分を一つの `.pgk.json` にまとめます。「編集状態を開く…」でそのファイルを選ぶと、
開き直した親子の継承、上書き、リスト順序、要素 ID を復元し、その時点から新しい Undo/Redo 履歴を開始します。
表示される `*` は最後の保存または読み込み以降に編集操作があったことを示します。

「子の Asset（上ほど優先）」を展開すると、Asset の追加・削除・優先順の変更ができます。
同梱のサンプルはどちらも子の `Health` に値を供給します。並び替えると上にある Asset の値が表示されます。
保存ファイルには追加した Asset の内容と順序も入るため、読み込み直すときに元の Asset ファイルを選ぶ必要はありません。
Asset 一覧の変更も保存対象です。モデルの値や構造の編集は、共通の「元に戻す」「やり直す」で操作できます。
[Training.asset.json](PropertyGraphKit.Samples/Assets/Training.asset.json)・[Elite.asset.json](PropertyGraphKit.Samples/Assets/Elite.asset.json)

自分の定義を用意する場合は、[JSON の定義方法](INHERITANCE.md#json-からスキーマを読み込む) と
[サンプル定義](PropertyGraphKit.Samples/Schemas/Enemy.json) を参照してください。

## ドキュメント

- [サンプル](PropertyGraphKit.Samples/README.md) のモデルと実行例から、値の上書き・解除や Undo/Redo を確認できます。
- [継承オブジェクトの利用方法](INHERITANCE.md) に、Source Generator の参照方法、動的スキーマ、コレクション、通知の詳細があります。
- [編集状態の保存と復元](INHERITANCE.md#編集状態の保存と復元) に、Prefab と Asset を再接続して編集を再開する方法があります。
- [要件定義](SPEC.md) に、詳細パネル向けのデータモデルと編集要件をまとめています。
- [開発計画と結果](ROADMAP.md) に、実装した範囲と表示行の通知計測をまとめています。
- [作業ルール](AGENTS.md) に、変更箇所の判断と検証手順をまとめています。
