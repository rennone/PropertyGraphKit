using System.Text;
using System.Text.Json;
using PropertyGraphKit.Core;
using PropertyGraphKit.Core.Inheritance;
using PropertyGraphKit.Core.PropertyData;
using PropertyGraphKit.Samples.Models;

// 生成されたコンストラクターで、親子の編集履歴を共有する。
var edits = new InheritanceContext();
using var parent = new Hoge(null, edits) { A = 10, B = "親の名前" };
using var first = new Child { Name = "先頭", Score = 1 };
using var second = new Child { Name = "末尾", Score = 2 };
parent.Children.Add(first);
parent.Children.Add(second);
parent.Lookup.Add("main", first);
using var child = new Hoge(parent, edits);

// 1. 値の継承と明示的な上書き、Undo/Redo。
Expect(child.A == 10, "初期状態は親の値を継承する");
child.A = 20;
Expect(parent.A == 10 && child.A == 20, "子の編集で親を変更しない");
edits.Undo();
Expect(child.A == 10 && !child.HasOverride(nameof(Hoge.A)), "Undo で上書き前に戻る");
edits.Redo();
Expect(child.A == 20, "Redo で上書きを再適用する");
child.ClearOverride(nameof(Hoge.A));
Console.WriteLine($"値の継承: 親 A={parent.A}, 子 A={child.A}");

// 2. null も明示的な上書き。入れ子はプロパティごとに解決する。
child.B = null;
parent.B = "親だけ更新";
child.Settings.Power = 50;
Expect(child.B is null && parent.B == "親だけ更新", "null の上書きを維持する");
Expect(child.Settings.Power == 50 && parent.Settings.Power == 10, "入れ子の値を独立して編集する");
Console.WriteLine($"入れ子の上書き: 親 Power={parent.Settings.Power}, 子 Power={child.Settings.Power}");

// 3. 要素内の値を変えても、コレクション構造は親へ追従する。
child.Children[0].Score = 90;
Expect(!child.Children.HasStructureOverride, "要素内の編集では構造を固定しない");
parent.Children[1].Name = "親から更新";
Expect(child.Children[1].Name == "親から更新", "上書きしていない値は親へ追従する");

// 4. 並べ替えると構造を固定する。親の追加は反映せず、要素の値は引き続き継承する。
var firstId = child.Children.GetElementId(0);
child.Children.Move(0, 1);
using var third = new Child { Name = "親だけに追加", Score = 3 };
parent.Children.Add(third);
parent.Children[0].Name = "先頭を更新";
Expect(child.Children.Count == 2 && parent.Children.Count == 3, "固定した構造は親の要素追加に追従しない");
Expect(child.Children.GetElementId(1) == firstId && child.Children[1].Name == "先頭を更新", "並べ替え後も同じ要素を継承する");
Console.WriteLine($"リスト構造: 親 {parent.Children.Count} 件, 子 {child.Children.Count} 件 / 値リンク: {child.Children[1].Name}");

// 5. 辞書のキーを変えるとキー構造を固定するが、親要素への値リンクは残る。
child.Lookup.RenameKey("main", "local");
parent.Lookup["main"].Score = 75;
Expect(child.Lookup.HasStructureOverride && child.Lookup["local"].Score == 75, "キー変更後も値を継承する");
Console.WriteLine($"辞書: 親キー main, 子キー local / 継承した Score={child.Lookup["local"].Score}");

// 6. 親で消した要素を子が保持している場合は、消える直前の有効値を保持する。
parent.Children.RemoveAt(0);
Expect(child.Children[1].Name == "先頭を更新" && child.Children[1].Score == 90, "削除された親要素の値を保持する");
edits.Undo();
parent.Children[0].Name = "親の復帰後に更新";
Expect(child.Children[1].Name == "親の復帰後に更新", "親の Undo で要素が復帰すると継承を再開する");
Console.WriteLine($"親要素の復帰: {child.Children[1].Name}");

// 7. 生成されたスキーマは、動的オブジェクトでもそのまま利用できる。
using var dynamicChild = new DynamicInheritableObject(Hoge.Definition, parent);
Expect(dynamicChild.Get<int>("A") == parent.A, "生成スキーマを動的 API で利用する");
Console.WriteLine($"動的オブジェクト: A={dynamicChild.Get<int>("A")}, スキーマ={dynamicChild.Schema.Id}");

// 8. 一つの操作で複数の値を編集し、まとめて取り消す。
var undoCount = edits.UndoCount;
edits.RunTransaction(() =>
{
    parent.A = 70;
    child.Settings.Power = 80;
});
Expect(edits.UndoCount == undoCount + 1, "複数の編集を一つの履歴にまとめる");
Expect(edits.Undo() && parent.A == 10 && child.Settings.Power == 50, "一度の Undo で両方の値を元に戻す");
Console.WriteLine($"まとめて取り消し: 親 A={parent.A}, 子 Power={child.Settings.Power}");

// 9. 継承と上書きを反映した値を JSON として出力する。
using var jsonStream = new MemoryStream();
using (var writer = new Utf8JsonWriter(jsonStream))
    InheritanceJson.WriteEffective(writer, child);
Console.WriteLine($"実効値 JSON: {Encoding.UTF8.GetString(jsonStream.ToArray())}");

// 10. ドキュメントのハンドルと生成モデルの編集を同じ履歴で管理する。
var document = new Document();
using var documentModel = new Hoge(null, document.InheritanceContext);
var root = new PropertyDataStruct(NodeId.New());
var number = new PropertyDataNumber(NodeId.New());
root.AddField("Number", number);
document.Register(root);
var handle = (IScalarHandle)new EditHandleFactory().Create(number, new EditContext { Document = document, Root = root });
documentModel.A = 20;
handle.SetOverrideValue(30d);
Expect(document.Undo() && !handle.HasOverride && documentModel.A == 20, "後から行ったハンドルの編集を先に取り消す");
Expect(document.Undo() && !documentModel.HasOverride(nameof(Hoge.A)), "生成モデルの編集を次に取り消す");
Expect(document.Redo() && document.Redo() && documentModel.A == 20 && Equals(handle.GetEffective(), 30d), "同じ履歴から両方の編集をやり直す");
Console.WriteLine($"共通の編集履歴: モデル A={documentModel.A}, ハンドル Number={handle.GetEffective()}");

// 11. Asset から一部の値を供給し、同じ要素 ID の残りのフィールドを Prefab から継承する。
using var instance = new Hoge(parent, document.InheritanceContext);
var asset = new InheritanceAsset(Hoge.Definition);
asset.Field("value-a").SetScalar(42);
asset.Field(nameof(Hoge.Children)).Element(parent.Children.GetElementId(0)).Field(nameof(Child.Score)).SetScalar(88);
instance.SetAssetSources(asset);
Expect(instance.A == 42 && instance.Children[0].Score == 88, "Asset が指定したフィールドを使う");
Expect(instance.Children[0].Name == parent.Children[0].Name, "指定のないフィールドは Prefab から継承する");
instance.A = 7;
Expect(document.Undo() && instance.A == 42, "上書きの Undo で Asset の値に戻る");
Console.WriteLine($"Asset と Prefab: A={instance.A}, Score={instance.Children[0].Score}, Name={instance.Children[0].Name}");

// 12. 親と子の編集差分を保存し、新しい履歴で開き直す。
var instanceItemId = instance.Children.GetElementId(0);
instance.Children.Move(0, 1);
var prefabJson = JsonSerializer.Serialize(InheritanceState.Capture(parent));
var instanceJson = JsonSerializer.Serialize(InheritanceState.Capture(instance, "prefab/hoge", ["asset/hoge"]));
var reopened = new Document();
using var reopenedPrefab = ReadState(prefabJson).Restore(_ => new Hoge(null, reopened.InheritanceContext),
    decodeScalar: DecodeScalar);
using var reopenedInstance = ReadState(instanceJson).Restore(
    prefab => new Hoge((Hoge?)prefab, reopened.InheritanceContext),
    id => id == "prefab/hoge" ? reopenedPrefab : throw new KeyNotFoundException(id),
    id => id == "asset/hoge" ? asset : throw new KeyNotFoundException(id),
    DecodeScalar);
Expect(!reopened.CanUndo, "読み込みは編集履歴を作らない");
Expect(reopenedInstance.Children.GetElementId(1) == instanceItemId, "並べ替えと要素 ID を復元する");
reopenedPrefab.Children[0].Name = "再読込後の親";
Expect(reopenedInstance.A == 42 && reopenedInstance.Children[1].Name == "再読込後の親", "アセットと親へのリンクを復元する");
Console.WriteLine($"編集状態の再読込: A={reopenedInstance.A}, Name={reopenedInstance.Children[1].Name}");

// 13. 保存済みのプロパティ ID を変換して、新しいスキーマで開く。
var oldDefinition = new ObjectSchema("samples.migration",
    [new PropertySchema("health", "Health", new ScalarSchema(typeof(int)))]);
var currentDefinition = new ObjectSchema("samples.migration",
    [new PropertySchema("hit-points", "HitPoints", new ScalarSchema(typeof(int)))]) { Version = 2 };
using var oldModel = new DynamicInheritableObject(oldDefinition);
oldModel.Set(80, "Health");
var savedJson = JsonSerializer.Serialize(InheritanceState.Capture(oldModel));
var migration = new InheritanceMigration(1, 2, state =>
    state.RemapPaths(path => path == "/p:health" ? "/p:hit-points" : path));
using var migrated = ReadState(savedJson).MigrateTo(currentDefinition, migration)
    .Restore(_ => new DynamicInheritableObject(currentDefinition), decodeScalar: DecodeScalar);
Expect(migrated.Get<int>("HitPoints") == 80 && migrated.HasOverride("HitPoints"), "変更したプロパティ ID で上書きを復元する");
Console.WriteLine($"スキーマの移行: バージョン {migrated.Schema.Version}, HitPoints={migrated.Get<int>("HitPoints")}");

// 14. 外部の JSON 定義から動的な Prefab と子インスタンスを作る。
var enemyPath = Path.Combine(AppContext.BaseDirectory, "Schemas", "Enemy.json");
var enemySchema = InheritanceSchemaJson.Parse(File.ReadAllText(enemyPath));
using var enemyPrefab = new DynamicInheritableObject(enemySchema);
var drop = enemyPrefab.GetObject<InheritableObject>("Drop");
enemyPrefab.GetList<InheritableObject>("Drops").Add(drop);
enemyPrefab.GetDictionary<string, InheritableObject>("NamedDrops").Add("common", drop);
using var enemyInstance = new DynamicInheritableObject(enemySchema, enemyPrefab);
var assetPath = Path.Combine(AppContext.BaseDirectory, "Assets");
var elite = InheritanceAssetJson.Parse(File.ReadAllText(Path.Combine(assetPath, "Elite.asset.json")), enemySchema);
var training = InheritanceAssetJson.Parse(File.ReadAllText(Path.Combine(assetPath, "Training.asset.json")), enemySchema);
enemyInstance.SetAssetSources(elite, training);
var inheritedDrops = enemyInstance.GetList<InheritableObject>("Drops");
inheritedDrops[0].Set(2, "Count");
Expect(enemyInstance.Context.Undo() && inheritedDrops[0].Get<int>("Count") == 1,
    "外部定義で作ったモデルの編集を取り消す");
Expect(enemyInstance.Get<int>("Health") == 180 && enemyInstance.GetObject<InheritableObject>("Drop").Get<int>("Count") == 2
    && enemyInstance.GetDictionary<string, InheritableObject>("NamedDrops").Count == 1,
    "外部定義で優先順に Asset を参照し、未指定の構造を Prefab から継承する");
Console.WriteLine($"外部スキーマ: {enemySchema.Id}, Health={enemyInstance.Get<int>("Health")}, Drops={inheritedDrops.Count}");
Console.WriteLine("すべてのサンプル動作を確認しました。");

static InheritanceState ReadState(string text)
    => JsonSerializer.Deserialize<InheritanceState>(text) ?? throw new JsonException("編集状態がありません。");

static object? DecodeScalar(object value, Type type) => ((JsonElement)value).Deserialize(type);

static void Expect(bool condition, string behavior)
{
    if (!condition) throw new InvalidOperationException($"サンプルの検証に失敗しました: {behavior}");
}
