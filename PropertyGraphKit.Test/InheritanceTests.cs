namespace PropertyGraphKit.Test;

using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class InheritanceTests
{
    private static PropertySchema P(string name, ValueSchema schema) => new(name, name, schema);
    private static readonly ObjectSchema ChildSchema = new("Child", new[]
    {
        P("Score", new ScalarSchema(typeof(int))), P("Name", new ScalarSchema(typeof(string), "default"))
    }, () => new Child());
    private static readonly ObjectSchema RootSchema = new("Root", new[]
    {
        P("A", new ScalarSchema(typeof(int))), P("B", new ScalarSchema(typeof(string), "default")),
        P("Child", ChildSchema), P("Children", new ListSchema(ChildSchema)),
        P("Numbers", new ListSchema(new ScalarSchema(typeof(int)))),
        P("Map", new DictionarySchema(new ScalarSchema(typeof(string)), ChildSchema)),
        P("Labels", new DictionarySchema(new ScalarSchema(typeof(int)), new ScalarSchema(typeof(string))))
    });

    private sealed class Child() : InheritableObject(ChildSchema)
    {
        public int Score { get => Get<int>(); set => Set(value); }
        public string? Name { get => Get<string?>(); set => Set(value); }
    }

    private sealed class Hoge(InheritableObject? parent = null, InheritanceContext? context = null)
        : InheritableObject(RootSchema, parent, context)
    {
        public int A { get => Get<int>(); set => Set(value); }
        public string? B { get => Get<string?>(); set => Set(value); }
        public Child Child => GetObject<Child>();
        public InheritableList<Child> Children => GetList<Child>();
        public InheritableList<int> Numbers => GetList<int>();
        public InheritableDictionary<string, Child> Map => GetDictionary<string, Child>();
        public InheritableDictionary<int, string?> Labels => GetDictionary<int, string?>();
    }

    [Fact]
    public void 型付きオブジェクトと動的オブジェクトでスキーマを共有し値を明示的に上書きできる()
    {
        using var parent = new Hoge { A = 10, B = "parent" };
        using var child = new DynamicInheritableObject(RootSchema, parent);
        Assert.Equal(10, child.Get<int>("A"));
        child.Set(0, "A"); child.Set<string?>(null, "B");
        Assert.True(child.HasOverride("A")); Assert.Null(child.Get("B"));
        parent.A = 20; parent.B = "updated";
        Assert.Equal(0, child.Get<int>("A")); Assert.Null(child.Get("B"));
        child.ClearOverride("A"); child.ClearOverride("B");
        Assert.Equal(20, child.Get<int>("A")); Assert.Equal("updated", child.Get("B"));
        // 親と同じ値でも、明示的な代入は上書きになる。
        child.Set(20, "A"); parent.A = 30;
        Assert.Equal(20, child.Get<int>("A"));
    }

    [Fact]
    public void ランタイムスキーマは専用クラスなしで利用でき不正な値や定義を拒否する()
    {
        var schema = new ObjectSchema("Script", new[] { new PropertySchema("stable-id", "Health", new ScalarSchema(typeof(int), 100)) });
        using var parent = new DynamicInheritableObject(schema);
        using var child = new DynamicInheritableObject(schema, parent);
        parent.Set(200, "Health");
        Assert.Equal(200, child.Get<int>("Health"));
        Assert.Throws<ArgumentException>(() => child.Set("wrong", "Health"));
        Assert.Throws<ArgumentException>(() => child.Set<int?>(null, "Health"));
        Assert.False(child.Context.CanUndo);
        Assert.Throws<ArgumentException>(() => new ObjectSchema("Bad", new[] { P("A", new ScalarSchema(typeof(int))), P("A", new ScalarSchema(typeof(int))) }));
        Assert.Throws<ArgumentException>(() => new DynamicInheritableObject(new ObjectSchema("Other", Array.Empty<PropertySchema>()), parent));
    }

    [Fact]
    public void 入れ子のオブジェクトは複数世代にわたりフィールド単位で値を継承する()
    {
        using var root = new Hoge(); root.Child.Score = 10; root.Child.Name = "root";
        using var parent = new Hoge(root); parent.Child.Score = 20;
        using var child = new Hoge(parent); child.Child.Name = "child";
        root.Child.Name = "updated"; parent.Child.Score = 30;
        Assert.Equal(30, child.Child.Score); Assert.Equal("child", child.Child.Name);
        child.Child.ClearOverride("Name"); Assert.Equal("updated", child.Child.Name);
        Assert.Same(child.Child, child.Child);
    }

    [Fact]
    public void 要素の読み取りやフィールド編集ではリスト構造を上書きしない()
    {
        using var parent = new Hoge(); parent.Children.Add(new Child { Score = 1 });
        using var child = new Hoge(parent);
        Assert.Single(child.Children); Assert.False(child.Context.CanUndo);
        Assert.False(child.Children.HasStructureOverride);
        child.Children[0].Score = 5;
        Assert.False(child.Children.HasStructureOverride);
        parent.Children.Add(new Child { Score = 2 });
        parent.Children[0].Name = "changed";
        Assert.Equal(2, child.Children.Count); Assert.Equal(5, child.Children[0].Score);
        Assert.Equal("changed", child.Children[0].Name);
        Assert.Equal(1, parent.Children[0].Score);
    }

    [Fact]
    public void 子で要素を並べ替えても安定した識別子で親の要素の値を継承する()
    {
        using var parent = new Hoge();
        parent.Children.Add(new Child { Score = 1 }); parent.Children.Add(new Child { Score = 2 });
        using var child = new Hoge(parent);
        var id = child.Children.GetElementId(0);
        child.Children.Move(0, 1);
        Assert.True(child.Children.HasStructureOverride); Assert.Equal(id, child.Children.GetElementId(1));
        parent.Children[0].Score = 99; parent.Children.Add(new Child { Score = 3 }); parent.Children.Move(0, 2);
        Assert.Equal(2, child.Children.Count); Assert.Equal(99, child.Children[1].Score);
        child.Children.ClearStructureOverride(); Assert.Equal(3, child.Children.Count);
        Assert.Equal(id, child.Children.GetElementId(2));
    }

    [Fact]
    public void 親で削除された要素の値を保持し削除を取り消すと継承を再開する()
    {
        using var parent = new Hoge(); parent.Children.Add(new Child { Score = 10, Name = "old" });
        using var child = new Hoge(parent); child.Children.Add(new Child { Score = 20 });
        var retained = child.Children[0];
        parent.Children.RemoveAt(0);
        Assert.Equal(2, child.Children.Count); Assert.Equal(10, retained.Score);
        // 削除後、元の参照を変更しても子に伝播しない。
        parent.A = 2; Assert.Equal("old", retained.Name);
        Assert.True(parent.Context.Undo()); Assert.True(parent.Context.Undo());
        parent.Children[0].Score = 42; Assert.Equal(42, retained.Score);
        Assert.True(parent.Context.Undo()); Assert.True(parent.Context.Redo()); Assert.Equal(42, retained.Score);
    }

    [Fact]
    public void 辞書のキーを変更するとキー構造を固定し要素の値の継承を維持する()
    {
        using var parent = new Hoge(); parent.Map.Add("old", new Child { Score = 1 });
        using var child = new Hoge(parent);
        var id = child.Map.GetElementId("old");
        child.Map.RenameKey("old", "local");
        Assert.Equal(id, child.Map.GetElementId("local")); Assert.True(child.Map.HasStructureOverride);
        parent.Map["old"].Score = 3; parent.Map.RenameKey("old", "renamed");
        parent.Map.Add("new", new Child());
        Assert.Single(child.Map); Assert.Equal(3, child.Map["local"].Score);
        parent.Map.Remove("renamed"); Assert.Equal(3, child.Map["local"].Score);
        child.Map.ClearStructureOverride(); Assert.True(child.Map.ContainsKey("new")); Assert.False(child.Map.ContainsKey("local"));
    }

    [Fact]
    public void 辞書のキー構造を上書きせずに値だけを上書きできる()
    {
        using var parent = new Hoge(); parent.Labels.Add(1, "one");
        using var child = new Hoge(parent); child.Labels[1] = null;
        Assert.False(child.Labels.HasStructureOverride); Assert.True(child.Labels.HasValueOverride(1));
        parent.Labels[1] = "updated"; parent.Labels.Add(2, "two");
        Assert.Null(child.Labels[1]); Assert.Equal(2, child.Labels.Count);
        child.Labels.ClearValueOverride(1); Assert.Equal("updated", child.Labels[1]);
        child.Labels.Remove(2); Assert.True(child.Labels.HasStructureOverride);
    }

    [Fact]
    public void スカラーリストの上書きは要素の識別子に追従しサイズ変更を一操作として取り消せる()
    {
        using var parent = new Hoge(); parent.Numbers.Add(10); parent.Numbers.Add(20);
        using var child = new Hoge(parent); child.Numbers[0] = 99;
        Assert.False(child.Numbers.HasStructureOverride);
        parent.Numbers.Move(0, 1); Assert.Equal(new[] { 20, 99 }, child.Numbers.ToArray());
        var count = child.Context.UndoCount;
        child.Numbers.Resize(4, () => 7);
        Assert.Equal(count + 1, child.Context.UndoCount); Assert.Equal(new[] { 20, 99, 7, 7 }, child.Numbers.ToArray());
        Assert.True(child.Context.Undo()); Assert.False(child.Numbers.HasStructureOverride);
        Assert.Equal(new[] { 20, 99 }, child.Numbers.ToArray());
        Assert.True(child.Context.Redo()); Assert.True(child.Numbers.HasStructureOverride);
        child.Numbers.Sort((a, b) => a.CompareTo(b)); Assert.Equal(new[] { 7, 7, 20, 99 }, child.Numbers.ToArray());
    }

    [Fact]
    public void 共有コンテキストで複数ルートの編集を取り消し継承先のビューへ通知する()
    {
        var context = new InheritanceContext();
        using var parent = new Hoge(context: context);
        using var child = new Hoge(parent, context);
        var propertyChanges = 0; var collectionChanges = 0;
        child.PropertyChanged += (_, _) => propertyChanges++;
        child.Numbers.CollectionChanged += (_, _) => collectionChanges++;
        parent.A = 1; child.B = "local"; parent.Numbers.Add(3);
        Assert.True(context.Undo()); Assert.Empty(child.Numbers);
        Assert.True(context.Undo()); Assert.Equal("default", child.B);
        Assert.True(context.Undo()); Assert.Equal(0, child.A);
        Assert.True(propertyChanges >= 6); Assert.True(collectionChanges >= 2);
        Assert.False(context.CanUndo);
    }

    [Fact]
    public void 不正なコレクション操作では構造も編集履歴も変更しない()
    {
        using var parent = new Hoge(); parent.Labels.Add(1, "one"); parent.Labels.Add(2, "two");
        using var child = new Hoge(parent);
        Assert.Throws<ArgumentException>(() => child.Labels.RenameKey(1, 2));
        Assert.Throws<ArgumentException>(() => child.Labels.Add(1, "duplicate"));
        Assert.Throws<ArgumentOutOfRangeException>(() => child.Numbers.Insert(1, 0));
        Assert.False(child.Context.CanUndo); Assert.False(child.Labels.HasStructureOverride);
        // ICollection.CopyTo 経由の列挙も動作する。
        Assert.Equal(2, child.Labels.ToArray().Length);
    }

    [Fact]
    public void オブジェクト要素を置き換えると構造を変えずにフィールドの値をコピーする()
    {
        using var parent = new Hoge(); parent.Children.Add(new Child { Score = 1, Name = "parent" });
        using var child = new Hoge(parent);
        using var replacement = new Child { Score = 7, Name = "copy" };
        child.Children[0] = replacement;
        replacement.Score = 100;
        Assert.False(child.Children.HasStructureOverride); Assert.True(child.Children.HasValueOverride(0));
        Assert.Equal(7, child.Children[0].Score); Assert.Equal(1, parent.Children[0].Score);
        child.Children.ClearValueOverride(0);
        Assert.Equal("parent", child.Children[0].Name); Assert.Equal(1, child.Children[0].Score);
        Assert.True(child.Context.Undo()); Assert.Equal(7, child.Children[0].Score);
    }

    [Fact]
    public void 親が別の履歴で要素を削除した後に子の編集を取り消しても退避値を保持する()
    {
        using var parent = new Hoge(); parent.Children.Add(new Child { Score = 11 });
        using var child = new Hoge(parent); child.Children.Add(new Child());
        child.A = 1;
        parent.Children.RemoveAt(0);
        Assert.True(child.Context.Undo());
        Assert.Equal(11, child.Children[0].Score);
    }

    [Fact]
    public void スキーマの既定値が非ヌルでも親のヌル値を継承する()
    {
        using var parent = new Hoge { B = null };
        using var child = new Hoge(parent);
        Assert.Null(child.B);
    }
}
