# 自作構造体のメンバーを個別に継承する

`PropertyGraphKit.Core.Inheritance` の手書きスキーマで、編集する項目だけを登録します。

```csharp
using PropertyGraphKit.Core.Inheritance;

var x = new StructSchema<Point>.Member<int>("x", "X", p => p.X, (p, v) => p with { X = v });
var y = new StructSchema<Point>.Member<int>("y", "Y", p => p.Y, (p, v) => p with { Y = v });
var position = new StructSchema<Point>("point", new Point(1, 2), x, y);
var root = new ObjectSchema("root", [new PropertySchema("pos", "Position", position.Definition)]);
using var parent = new DynamicInheritableObject(root);
using var child = new DynamicInheritableObject(root, parent);

var edit = position.Edit(child, "Position");
edit.Set(x, 10);
position.Edit(parent, "Position").Set(y, 4);
Point value = edit.Value; // (10, 4)
edit.ClearOverride(x);    // edit.Value は (1, 4)
child.Context.Undo();     // (10, 4)
child.Context.Redo();     // (1, 4)

readonly record struct Point(int X, int Y);
```

- 保存用 ID（`pos`、`x`、`y`）は名前を変更しても維持します。親子で同じ定義と登録時のメンバーを共有します。
- 読み取り関数は初期値から既定値を取り出します。`Value` は初期値に各項目の実効値を登録順に書き戻したコピーです。書き戻し関数は対象項目だけを変更し、副作用を避けてください。未登録の項目は初期値のままです。
- 編集には `Set` または `PropertyInspection` の `Position.X` 行を使います。コピーの変更はモデルに反映されません。保存は通常の `InheritanceState.Capture` と `Restore` を使い、履歴は復元しません。
- 対象は `ScalarSchema` が扱えるメンバーです。構造体の入れ子やコレクションの自動展開、Generator や JSON スキーマからの自動登録には対応していません。
