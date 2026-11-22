using System.Text;
using System.Text.Json;
using PropertyGraphKit.Core.Inheritance;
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
Console.WriteLine("すべてのサンプル動作を確認しました。");

static void Expect(bool condition, string behavior)
{
    if (!condition) throw new InvalidOperationException($"サンプルの検証に失敗しました: {behavior}");
}
