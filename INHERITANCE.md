# スキーマベースの継承オブジェクト

`PropertyGraphKit.Core.Inheritance` は実行時スキーマを共通コアとし、型付き C# クラスと DSL 等から生成した動的オブジェクトで利用できます。
`Document.InheritanceContext` を使うと、既存の `PropertyData` のハンドルと編集履歴を共有できます。

## Source Generator を使う型付きクラス

C# 13 以降の partial プロパティを使用します。スキーマ、コンストラクター、
Get / Set の実装を自動生成するため、モデルには宣言のみを記述できます。

```csharp
using System.ComponentModel;
using PropertyGraphKit.Core.Inheritance;

[Inheritable("example.child")]
public sealed partial class Child : InheritableObject
{
    [DefaultValue(10)]
    public partial int Score { get; set; }
}

[Inheritable("example.hoge")]
public sealed partial class Hoge : InheritableObject
{
    [InheritableProperty("stable-a"), DefaultValue(100)]
    public partial int A { get; set; }
    public partial string? B { get; set; }
    public partial Child Child { get; }
    public partial InheritableList<Child> Children { get; }
    public partial InheritableDictionary<string, Child> Lookup { get; }
}

using var parent = new Hoge { A = 10 };
using var child = new Hoge(parent) { A = 20 };
child.ClearOverride(nameof(Hoge.A));
var schema = Hoge.Definition; // 動的 API でも共用できる
```

利用側のプロジェクトに Core と、Analyzer として Generator を参照してください。

```xml
<ItemGroup>
  <ProjectReference Include="..\PropertyGraphKit.Core\PropertyGraphKit.Core.csproj" />
  <ProjectReference Include="..\PropertyGraphKit.Generators\PropertyGraphKit.Generators.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
</ItemGroup>
```

### 生成される API

- `public static ObjectSchema Definition { get; }`
- 引数なしのコンストラクター
- `(Hoge? parent, InheritanceContext? context = null)` コンストラクター
- スカラーとオブジェクトの getter / setter（宣言したアクセサーのみ）
- リストと辞書の getter

親なしでコンテキストを共有する場合は `new Hoge(null, edits)` とします。
オブジェクト用のファクトリも生成されるため、入れ子のプロパティとコレクション要素から
型付きの子オブジェクトを取得できます。

### 属性と宣言の制約

- `[Inheritable]` のスキーマ ID は、省略すると完全修飾クラス名になります。
- `[Inheritable("example.hoge", Version = 2)]` のように、保存状態の互換性バージョンを指定できます。省略時は 1 です。
- `[InheritableProperty("id")]` で安定したプロパティ ID を指定します。省略時はプロパティ名です。
- `[DefaultValue(...)]` でスカラーの既定値を指定します。null、文字列、数値、列挙型等の定数に対応します。
  既定値はスキーマから供給され、読み取りだけでは上書きや履歴になりません。
- 直接 `InheritableObject` を継承する、トップレベルの非ジェネリック `partial class` が対象です。
- コンストラクターと `Definition` は手動定義しません。
- 各 partial プロパティは本体と初期化子を記述しません。アクセサーの可視性と `init` は維持します。
- リストと辞書は getter のみを宣言します。一般の配列や `ObservableCollection<T>` は変換しません。
- `InheritableList<InheritableList<int>>` や `InheritableDictionary<string, InheritableList<int>>` のように、リストや辞書を要素型にも指定できます。
- 複合プロパティの型も `[Inheritable]` 付きクラスにします。null 許容の複合型と循環参照は未対応です。
- 通常の自動プロパティは診断で拒否します。継承に含めない計算プロパティは本体を記述できます。

| 診断 | 内容 |
|---|---|
| PGK001 | 非対応のクラス宣言、手動コンストラクターや Definition との競合 |
| PGK002 | partial の不足、不正なアクセサー、コレクション全体の代入等 |
| PGK003 | 未対応の型 |
| PGK004 | ID の重複・空文字、正でないバージョン、不正な既定値 |
| PGK005 | 循環するスキーマ |

実行例は `PropertyGraphKit.Samples` にあります。

```powershell
dotnet run --project PropertyGraphKit.Samples
```

## スキーマを手書きする型付きクラス

```csharp
using PropertyGraphKit.Core.Inheritance;

public sealed class Child : InheritableObject
{
    public static readonly ObjectSchema Definition = new("Child", new[]
    {
        new PropertySchema("score", "Score", new ScalarSchema(typeof(int)))
    }, () => new Child());

    public Child() : base(Definition) { }
    public int Score { get => Get<int>(); set => Set(value); }
}

public sealed class Hoge : InheritableObject
{
    public static readonly ObjectSchema Definition = new("Hoge", new[]
    {
        new PropertySchema("a", "A", new ScalarSchema(typeof(int))),
        new PropertySchema("b", "B", new ScalarSchema(typeof(string))),
        new PropertySchema("children", "Children", new ListSchema(Child.Definition)),
        new PropertySchema("lookup", "Lookup", new DictionarySchema(
            new ScalarSchema(typeof(string)), Child.Definition))
    });

    public Hoge(Hoge? parent = null, InheritanceContext? context = null)
        : base(Definition, parent, context) { }

    public int A { get => Get<int>(); set => Set(value); }
    public string? B { get => Get<string?>(); set => Set(value); }
    public InheritableList<Child> Children => GetList<Child>();
    public InheritableDictionary<string, Child> Lookup => GetDictionary<string, Child>();
}

var edits = new InheritanceContext();
using var parent = new Hoge(context: edits);
using var child = new Hoge(parent, edits);

parent.A = 10;
child.A = 20;                 // 親を変更せず、値の上書きを作る
child.ClearOverride("A");    // 親の値 10 に戻る
edits.Undo();                 // 上書き値 20 に戻る

parent.Children.Add(new Child { Score = 1 });
child.Children[0].Score = 5;  // 要素内の値だけ上書き。構造は親に追従する
child.Children.Add(new Child { Score = 2 }); // ここで構造を固定する
child.Children.ClearStructureOverride();    // 構造の継承を再開する
```

通常の自動プロパティを基底クラスだけで捕捉することはできません。
生成を使わない場合は明示的な `Get` / `Set` を使います。
`ObservableCollection<T>` の代わりに、構造操作を捕捉できる専用リストを使用します。

## ランタイムスキーマ

```csharp
// この定義は DSL コンパイラー等から生成してもよい。
var schema = new ObjectSchema("Enemy", new[]
{
    new PropertySchema("health", "Health", new ScalarSchema(typeof(int), 100))
});
using var prefab = new DynamicInheritableObject(schema);
using var instance = new DynamicInheritableObject(schema, prefab);
prefab.Set(200, "Health");
var health = instance.Get<int>("Health"); // 200
instance.Set(300, "Health");
```

プロパティ名はアクセス用、プロパティ ID は差分の識別用です。
継承元と派生先は同じ `ObjectSchema` インスタンスを共有します。
定義は構築後に変更せず、互換性のない変更は新しいバージョンのスキーマを定義します。[保存状態の移行](#保存状態の移行)

### JSON からスキーマを読み込む

`InheritanceSchemaJson.Parse` は外部の JSON 定義を `ObjectSchema` に変換します。
`JsonDocument` で読み込み済みの場合は、`InheritanceSchemaJson.Read` にルート要素を渡せます。
同じ定義から親子を作るときは、読み込んだスキーマインスタンスを共有します。

```csharp
var schema = InheritanceSchemaJson.Parse(File.ReadAllText("Enemy.json"));
using var prefab = new DynamicInheritableObject(schema);
using var instance = new DynamicInheritableObject(schema, prefab);
```

JSON の `root` に最初に作るオブジェクトの ID、`objects` にオブジェクト定義の一覧を記述します。
各オブジェクトは `id`、省略時に 1 となる `version`、`properties` を持ちます。
プロパティには安定した `id`、アクセス用の `name`、値の `schema` を指定します。
一つの定義で同じオブジェクト ID を複数箇所から参照でき、参照先は後から宣言できます。

| `schema.kind` | 指定する項目 |
| --- | --- |
| `scalar` | `type` を指定する。値型を null 許容にするには `nullable: true` を指定する。必要に応じて `default` を指定する |
| `object` | `objects` に定義した `id` を指定する |
| `list` | `element` に要素のスキーマを指定する |
| `dictionary` | `key` にスカラー型名、`value` に値のスキーマを指定する |

スカラー型名には `bool`、`byte`、`sbyte`、`short`、`ushort`、`int`、`uint`、`long`、
`ulong`、`float`、`double`、`decimal`、`char`、`string`、`guid`、`dateTime`、
`dateTimeOffset`、`timeSpan` を指定できます。辞書のキーは null を許容しません。
不正な定義は、該当項目のパスを持つ `JsonException` になります。重複 ID、未定義の参照、循環参照、
型が一致しない既定値を検証します。参照を展開したスキーマの深さは 64 以下です。

定義ファイルは型と既定値を記述します。モデルごとの上書きや要素 ID は [編集状態](#編集状態の保存と復元) で扱います。
ファイル全体の例と読み込んだモデルの操作は、[Enemy.json](PropertyGraphKit.Samples/Schemas/Enemy.json) と
[コンソールサンプル](PropertyGraphKit.Samples/Program.cs) で確認できます。

## 解決規則

- 値は「ローカルの上書き → 優先順のアセット → 親の実効値 → スキーマ既定値」の順で解決します。
- `null`、`0`、空文字、親と等しい値も明示的な上書きです。
- スカラーは不変の値として扱える基本型、列挙型、文字列、decimal、Guid、日時等を使用します。
- 構造体相当の複合データは `ObjectSchema` で定義し、フィールド単位で解決します。
- リストの Add / Insert / Remove / Clear / Move / Sort / Resize は要素一覧と順序を固定します。
- 辞書のキー追加・削除・RenameKey はキー構造を固定します。キー型はスカラーの型で定義します。
- 各要素に Guid を付与し、配列インデックスや辞書キーが変化しても同じ親要素に値リンクします。
- 既存要素の値変更は構造を固定しません。オブジェクトの代入は実効値をコピーし、配下を上書きします。
- 構造を固定した子が保持する要素の ID がすべての継承元から消えると、消える直前の子の実効値を退避します。
  継承元に同じ ID が復帰すると、その ID への値リンクを再開します。
- 構造の上書きを解除しても、要素 ID に対応する値の上書きは保持します。
- 新しい要素へオブジェクトを追加した場合は実効値をコピーします。引数のオブジェクトと可変参照を共有しません。
- リストや辞書を要素として追加・置換する場合も実効値をコピーし、コピーしたコレクションには新しい要素 ID を割り当てます。
  既存要素を置換しても外側のコレクションの構造は固定されません。空のコレクションによる置換も、要素の値の上書きとして解除できます。

### アセットと Prefab の併用

型付き・動的モデルのルートに `SetAssetSources` でアセットを優先度の高い順に設定できます。
`InheritanceAsset` はルートと同じ `ObjectSchema` インスタンスから作り、供給する項目だけを指定します。
次の例では「スキーマを手書きする型付きクラス」で定義した小文字のプロパティ ID を使用します。
次の例では、前述の手書きの `Hoge` と `Child` を使用します。

```csharp
using var prefab = new Hoge { B = "Prefab" };
using var entry = new Child { Score = 5 };
prefab.Children.Add(entry);
var id = prefab.Children.GetElementId(0);

using var instance = new Hoge(prefab);
var asset = new InheritanceAsset(Hoge.Definition);
asset.Field("b").SetScalar(null); // 明示的な null を供給する
asset.Field("children").Element(id).Field("score").SetScalar(10);
instance.SetAssetSources(asset);

// B は null。Children の構造は Prefab を継承し、同じ ID の Score は 10。
```

- `Field` に渡す文字列は `PropertySchema.Id` です。アセットで設定を省いた値は次のソースに進みます。
  `SetScalar(null)` はスキーマが null を許容する値を明示的に供給します。
- リスト順序や辞書キーは、コレクションごとに「ローカル構造 → 優先順のアセット → 親の実効構造 → 空」で解決します。
  `SetList` には要素 ID を順に渡し、`SetDictionary` には要素 ID とキーの組を順に渡します。
  空の一覧を指定すると、空の構造が供給されます。
- 下位ソースから値を引き継ぐ要素には同じ `Guid` を指定します。Prefab のリストと辞書では `GetElementId` で取得できます。
  アセットが追加する要素には、読み込み直しや並べ替えでも維持される ID を割り当ててください。
  `Element` で供給する値は、アセットのいずれかの構造または Prefab の実効構造に同じ ID がある要素に適用されます。
  `Element` の値設定だけでは、コレクションに要素を追加しません。
- 構造を固定した子では、アセットや Prefab の構造に同じ ID がある間、未上書きの値はその ID を参照します。
  ID がすべてのソースの構造から消えた場合は、消える直前の子の実効値を保持します。
  Prefab の Undo やアセットの再設定により同じ ID が復帰すると、値リンクを再開します。
- `SetAssetSources` は呼び出した時点の内容を取り込み、実効値の変更を派生先にも通知します。
  アセットを変更したらルートへ再設定します。引数なしで呼ぶとアセットをすべて解除します。
  アセットの再設定は外部ソースの更新であり、モデルの上書きや編集履歴を作りません。

#### JSON ファイルから Asset を読み込む

`InheritanceAssetJson.Parse` に JSON テキストと対象の `ObjectSchema` を渡します。
`JsonElement` を読み込み済みの場合は `InheritanceAssetJson.Read` を使用できます。

```json
{
  "schemaId": "samples.enemy",
  "schemaVersion": 1,
  "values": [
    { "path": "/p:health", "value": 180 }
  ]
}
```

`values` では保存パスとスカラー値を指定します。辞書キーとリスト順序を供給する場合は
`structures` に `path` と `elements` を指定し、要素を `id` と `key` の組で並べます。
リストの要素は `key: null`、辞書の要素はスキーマの型に合うキーを使います。
`elements: []` は空の構造を供給します。要素の値は `/e:` を含むパスで個別に供給できるため、
構造を省いて Prefab の同じ要素 ID に値だけを適用できます。
スキーマ ID とバージョンが一致する場合に読み込めます。不正なパス、重複、型の不一致は `JsonException` になります。
[保存パスの規則](#編集状態の保存と復元)・[Asset の例](PropertyGraphKit.Samples/Assets/Training.asset.json)

## 編集・通知・ライフサイクル

- `InheritanceContext` を共有すると、複数ルートを同じ Undo/Redo スタックで編集できます。
- 指定しなければ各ルートは独立したコンテキストを持ちます。配下のビューはルートのコンテキストを使います。
- 読み取りはビューをキャッシュしますが、差分の作成や Undo の追加は行いません。
- 1 操作を 1 履歴として扱い、ローカル実体化を別履歴にはしません。
- `InheritanceContext.RunTransaction(Action)` では、同じコンテキストで行った複数の同期編集を一つの履歴にまとめます。
  処理から例外が出た場合は適用済みの編集を逆順に取り消し、既存のやり直し履歴を保持します。
  トランザクションの入れ子と実行中の Undo/Redo は拒否します。
  変更通知は編集・復元のたびに発生します。通知ハンドラーでは例外を投げないでください。
- オブジェクトは `INotifyPropertyChanged`、リストと辞書は加えて `INotifyCollectionChanged` を実装します。
- `InheritanceContext.HistoryChanged` は履歴の記録、Undo/Redo、編集を伴うトランザクションの完了後に発生します。
  ハンドラーから完了後の `CanUndo` と `CanRedo` を参照できます。
- ルートの変更ごとに実効グラフを再計算し、既存のモデルビューに全プロパティ変更やコレクション Reset を通知します。
- 詳細パネルでは `PropertyInspection.Rows` を購読できます。各行は名前、実効値、上書き状態のうち変化した項目を通知します。
  コレクション要素の行は要素 ID で再利用します。表示を終了するときは `PropertyInspection.Dispose()` でモデルの購読を解除してください。
- `PropertyInspection.Lists` は空のリストも列挙します。要素 ID で削除や移動を指定でき、追加した要素の値はスキーマの既定値から解決します。
- 単一スレッドから利用し、変更通知中の再入編集は行わないでください。
- 利用終了時にルートを Dispose して、親の変更通知の購読を解除してください。
  Dispose 後はそのルートと配下のビューを利用しないでください。

### Document の編集履歴を共有する

型付きモデルの生成コンストラクター、手書きの型付きモデル、動的モデルに
`Document.InheritanceContext` を渡すと、`Document` がモデルとハンドルの編集を適用順に管理します。
`Document` と共有コンテキストのどちらからも、同じ操作を Undo/Redo できます。

```csharp
using PropertyGraphKit.Core;

var document = new Document();
using var parent = new Hoge(null, document.InheritanceContext);
using var child = new Hoge(parent, document.InheritanceContext);
child.A = 20;
document.Undo(); // A の上書きを取り消す
```

共有コンテキストで `RunTransaction` を実行すると、同じ `Document` のハンドルによる編集
（`Document.Apply`）もトランザクションに含まれます。失敗時は適用済みの操作を逆順に取り消し、
既存の Redo 履歴を保持します。トランザクション中は両方の入口で Undo/Redo を拒否します。
`new InheritanceContext()` で作ったコンテキストは独立した履歴を持ちます。

## 実効値を JSON に出力する

`InheritanceJson.WriteEffective(writer, model)` に `Utf8JsonWriter` と対象モデルを渡します。
出力には解決済みの値を含めます。プロパティ名はスキーマの名前を使用し、
辞書はキーの値と順序を保つため `[{"key": 42, "value": ...}]` の形式で出力します。
浮動小数点の非有限値は `"NaN"`、`"Infinity"`、`"-Infinity"` の文字列になります。
生成モデル、動的モデル、入れ子のオブジェクトで同じ API を使用できます。

この形式は参照用のスナップショットです。再編集用の保存には、親の参照、上書き情報、
要素 ID を保持する編集状態を使います。

## 編集状態の保存と復元

`InheritanceState.Capture` はルートのスキーマ ID、ローカルの値と構造、要素 ID、
上流から削除された要素の退避値を取得します。親と Asset を設定している場合は、
利用側が解決できる参照を優先順で渡します。親の編集状態は親ごとに取得し、
Asset の内容と参照は利用側で管理します。

次の例は、既に開いている `instance` の状態を取得し、先に復元した `restoredPrefab` と
外部から読み込んだ `restoredAsset` を使って、生成型のインスタンスを開き直します。

```csharp
var state = InheritanceState.Capture(instance, "prefab/hoge", ["asset/hoge"]);
var document = new Document();
using var restored = state.Restore(
    parent => new Hoge((Hoge?)parent, document.InheritanceContext),
    id => id == "prefab/hoge" ? restoredPrefab : throw new KeyNotFoundException(id),
    id => id == "asset/hoge" ? restoredAsset : throw new KeyNotFoundException(id));
```

復元は新しいモデルで行い、Undo/Redo 履歴を作成しません。親と子の双方に同じ
`Document.InheritanceContext` を渡すと、読み込み後に行った編集を共通の履歴で扱えます。
値の上書きに含まれる明示的な `null` と空のコレクション構造も復元されます。

スカラーと辞書キーはスキーマの CLR 型の値として取得できます。利用側の形式で値を別の型に
変換して読み込む場合は、`Restore` の `decodeScalar` に元の CLR 型へ戻す関数を渡します。
保存パスの `/p:` セグメントは URI エスケープしたプロパティ ID、`/e:` セグメントは
ハイフンを含まない小文字の GUID です。フィールドの表示名を変えても ID が一致すれば復元できます。
未知の ID、重複した要素 ID、スキーマと一致しない値はエラーになります。
JSON を使った往復の実行例は [コンソールサンプル](PropertyGraphKit.Samples/Program.cs) にあります。

### 保存状態の移行

保存状態の `SchemaVersion` はルートの `ObjectSchema.Version` から取得します。省略された旧データは
バージョン 1 として読み込みます。名前だけ変えてプロパティ ID と型が維持される場合は同じバージョンで開けます。
ID や型などに互換性のない変更を行うときは、ルートのスキーマ ID を維持したまま、バージョンを上げます。
入れ子のスキーマの変更で保存状態の互換性が変わる場合も、影響するルートのバージョンを上げます。
動的スキーマでは `new ObjectSchema(...) { Version = 2 }`、生成型では `[Inheritable("id", Version = 2)]` で指定します。

利用側が用意した `InheritanceMigration` を `MigrateTo` に渡します。複数バージョンにまたがる場合は
移行元バージョンに従って適用されます。保存状態のバージョンは各変換の後にライブラリが更新します。
古いバージョンの復元、逆方向への移行、途中の移行手順の欠落はエラーになります。

```csharp
var migration = new InheritanceMigration(1, 2, state =>
    state.RemapPaths(path => path == "/p:health" ? "/p:hit-points" : path));

var current = saved.MigrateTo(currentDefinition, migration);
using var restored = current.Restore(parent => new DynamicInheritableObject(currentDefinition, parent));
```

`RemapPaths` は値・構造・退避要素のパスすべてに適用されます。コレクションの ID を変更する場合は
子孫のパスも変換し、要素 GUID のセグメントは維持してください。値の型や辞書のキー型を変更する場合は、
変換関数で保存値も変換します。パスや値の検証は復元時に行います。
互換性のない変更で退避したオブジェクトにフィールドを追加する場合は、そのフィールドの値も移行処理で補います。

親がある場合は移行済みの親を先に復元し、Asset は新しいスキーマで解決します。
同じ ID の付いた要素は、読み込み直した後も同じ上流要素を参照します。

## 現段階の範囲

単一の親を持つ継承チェーンと優先順のアセット、動的スキーマ、型付きアクセサー、スカラー / オブジェクト要素の
リスト・辞書、構造と値の上書き、Undo/Redo、基本的な通知、
partial プロパティからの Source Generator を実装しています。

JSON で定義したランタイムスキーマから動的モデルを作成できます。
