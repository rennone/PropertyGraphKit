namespace PropertyGraphKit.Test;

using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class UnifiedEditingTests
{
    private static readonly ObjectSchema Schema = new("root",
    [
        new PropertySchema("number", "Number", new ScalarSchema(typeof(int), 1)),
        new PropertySchema("items", "Items", new ListSchema(new ScalarSchema(typeof(int))))
    ]);

    private static DynamicInheritableObject CreateParent()
    {
        var parent = new DynamicInheritableObject(Schema);
        var items = parent.GetList<int>("Items");
        items.Add(7);
        items.Add(7);
        items.Add(8);
        return parent;
    }

    [Fact]
    public void 検査行の上書きを解除すると優先度の高いアセットに戻り親は変わらない()
    {
        // Arrange（準備）
        using var parent = CreateParent();
        parent.Set(2, "Number");
        using var child = new DynamicInheritableObject(Schema, parent);
        var high = new InheritanceAsset(Schema);
        var low = new InheritanceAsset(Schema);
        high.Field("number").SetScalar(4);
        low.Field("number").SetScalar(3);
        child.SetAssetSources(high, low);
        using var inspection = new PropertyInspection(child);
        var row = inspection.Rows.Single(r => r.Name == "Number");

        // Act（実行）
        var initial = row.Value;
        row.SetValue(5);
        var local = child.Get<int>("Number");
        row.ClearOverride();
        var cleared = row.Value;
        child.Context.Undo();
        var undone = (row.Value, row.HasOverride);
        child.Context.Redo();

        // Assert（検証）
        Assert.Equal(4, initial);
        Assert.Equal(5, local);
        Assert.Equal(4, cleared);
        Assert.Equal(((object?)5, true), undone);
        Assert.False(row.HasOverride);
        Assert.Equal(4, row.Value);
        Assert.Equal(2, parent.Get<int>("Number"));
    }

    [Fact]
    public void 編集と取り消しとやり直しで対象行だけが更新後の値を通知する()
    {
        // Arrange（準備）
        using var model = CreateParent();
        using var inspection = new PropertyInspection(model);
        var changes = new List<(string, object?)>();
        foreach (var row in inspection.Rows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(row.Value)) changes.Add((row.Name, row.Value));
            };

        // Act（実行）
        model.Set(8, "Number");
        model.Context.Undo();
        model.Context.Redo();

        // Assert（検証）
        Assert.Equal(new (string, object?)[] { ("Number", 8), ("Number", 1), ("Number", 8) }, changes);
    }

    [Fact]
    public void 検査行で不正な型を拒否しても値と履歴は変わらない()
    {
        // Arrange（準備）
        using var model = new DynamicInheritableObject(Schema);
        using var inspection = new PropertyInspection(model);
        var row = inspection.Rows.Single();

        // Act（実行）
        var error = Record.Exception(() => row.SetValue("不正"));

        // Assert（検証）
        Assert.IsType<ArgumentException>(error);
        Assert.Equal(1, row.Value);
        Assert.False(row.HasOverride);
        Assert.False(model.Context.CanUndo);
        Assert.False(model.Context.CanRedo);
    }

    [Theory]
    [InlineData("削除", -1)]
    [InlineData("削除", 3)]
    [InlineData("挿入", -1)]
    [InlineData("挿入", 4)]
    [InlineData("置換", -1)]
    [InlineData("置換", 3)]
    public void 範囲外の編集は継承した値と構造と履歴を変更しない(string operation, int index)
    {
        // Arrange（準備）
        using var parent = CreateParent();
        using var child = new DynamicInheritableObject(Schema, parent);
        var items = child.GetList<int>("Items");

        // Act（実行）
        var error = Record.Exception(() =>
        {
            switch (operation)
            {
                case "削除": items.RemoveAt(index); break;
                case "挿入": items.Insert(index, 9); break;
                case "置換": items[index] = 9; break;
            }
        });

        // Assert（検証）
        Assert.True(error is ArgumentOutOfRangeException or IndexOutOfRangeException);
        Assert.Equal(new[] { 7, 7, 8 }, items);
        Assert.False(items.HasStructureOverride);
        Assert.False(child.Context.CanUndo);
        Assert.False(child.Context.CanRedo);
    }

    [Fact]
    public void 同値の二番目だけを識別子で削除し一回の取り消しで構造継承に戻る()
    {
        // Arrange（準備）
        using var parent = CreateParent();
        using var child = new DynamicInheritableObject(Schema, parent);
        using var inspection = new PropertyInspection(child);
        var list = inspection.Lists.Single();
        var ids = list.Items.Select(i => i.Id).ToArray();

        // Act（実行）
        list.Remove(ids[1]);
        var remaining = list.Items.Select(i => i.Id).ToArray();
        var overridden = list.HasStructureOverride;
        child.Context.Undo();

        // Assert（検証）
        Assert.Equal(3, ids.Distinct().Count());
        Assert.True(overridden);
        Assert.Equal(new[] { ids[0], ids[2] }, remaining);
        Assert.Equal(ids, list.Items.Select(i => i.Id));
        Assert.False(list.HasStructureOverride);
        Assert.False(child.Context.CanUndo);
    }

    [Fact]
    public void 別のリストの要素識別子を拒否しても構造と履歴は変わらない()
    {
        // Arrange（準備）
        using var parent = CreateParent();
        using var other = CreateParent();
        using var child = new DynamicInheritableObject(Schema, parent);
        using var inspection = new PropertyInspection(child);
        var list = inspection.Lists.Single();

        // Act（実行）
        var error = Record.Exception(() => list.Remove(other.GetList<int>("Items").GetElementId(0)));

        // Assert（検証）
        Assert.IsType<ArgumentException>(error);
        Assert.Equal(3, list.Items.Count);
        Assert.False(list.HasStructureOverride);
        Assert.False(child.Context.CanUndo);
    }

    [Fact]
    public void 追加後に既存要素を編集し構造と値を再実行しても同じ識別子を保つ()
    {
        // Arrange（準備）
        using var parent = CreateParent();
        using var child = new DynamicInheritableObject(Schema, parent);
        var items = child.GetList<int>("Items");
        var original = items.GetElementId(1);

        // Act（実行）
        items.Add(9);
        var added = items.GetElementId(3);
        items[1] = 10;
        var edited = items.ToArray();
        child.Context.Undo();
        var firstUndo = items.ToArray();
        child.Context.Undo();
        var inherited = !items.HasStructureOverride && items.Count == 3;
        child.Context.Redo();
        child.Context.Redo();

        // Assert（検証）
        Assert.Equal(new[] { 7, 10, 8, 9 }, edited);
        Assert.Equal(new[] { 7, 7, 8, 9 }, firstUndo);
        Assert.True(inherited);
        Assert.True(items.HasStructureOverride);
        Assert.Equal(edited, items);
        Assert.Equal(original, items.GetElementId(1));
        Assert.Equal(added, items.GetElementId(3));
        Assert.Equal(7, parent.GetList<int>("Items")[1]);
    }

    [Fact]
    public void 検査行から上書きして取り消すと継承が再開し再実行でローカル値に戻る()
    {
        // Arrange（準備）
        using var parent = CreateParent();
        using var child = new DynamicInheritableObject(Schema, parent);
        using var inspection = new PropertyInspection(child);
        var row = inspection.Rows.Single(r => r.Name == "Number");

        // Act（実行）
        row.SetValue(6);
        child.Context.Undo();
        parent.Set(3, "Number");
        var inherited = (row.Value, row.HasOverride);
        child.Context.Redo();

        // Assert（検証）
        Assert.Equal(((object?)3, false), inherited);
        Assert.Equal(6, row.Value);
        Assert.True(row.HasOverride);
    }

    [Fact]
    public void アセットの配列を表示しても上書きや履歴が増えない()
    {
        // Arrange（準備）
        using var model = new DynamicInheritableObject(Schema);
        var asset = new InheritanceAsset(Schema);
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        asset.Field("items").SetList(ids);
        asset.Field("items").Element(ids[1]).SetScalar(8);
        model.SetAssetSources(asset);

        // Act（実行）
        using var inspection = new PropertyInspection(model);
        var list = inspection.Lists.Single();
        var values = model.GetList<int>("Items").ToArray();

        // Assert（検証）
        Assert.Equal(ids, list.Items.Select(item => item.Id));
        Assert.Equal(new[] { 0, 8, 0 }, values);
        Assert.False(list.HasStructureOverride);
        Assert.All(inspection.Rows, row => Assert.False(row.HasOverride));
        Assert.False(model.Context.CanUndo);
    }

    [Fact]
    public void アセット配列への追加を取り消して再実行すると同じ要素が復帰する()
    {
        // Arrange（準備）
        using var model = new DynamicInheritableObject(Schema);
        var asset = new InheritanceAsset(Schema);
        var id = Guid.NewGuid();
        asset.Field("items").SetList(id);
        model.SetAssetSources(asset);
        using var inspection = new PropertyInspection(model);
        var list = inspection.Lists.Single();

        // Act（実行）
        list.Add();
        var added = list.Items[1].Id;
        model.Context.Undo();
        var inherited = !list.HasStructureOverride && list.Items.Count == 1;
        model.Context.Redo();

        // Assert（検証）
        Assert.True(inherited);
        Assert.True(list.HasStructureOverride);
        Assert.Equal(new[] { id, added }, list.Items.Select(i => i.Id));
    }

    [Fact]
    public void アセット配列の構造編集後も未編集の要素だけが上流の変更に追従する()
    {
        // Arrange（準備）
        using var model = new DynamicInheritableObject(Schema);
        var asset = new InheritanceAsset(Schema);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        asset.Field("items").SetList(first, second);
        model.SetAssetSources(asset);
        var items = model.GetList<int>("Items");

        // Act（実行）
        items.Add(5);
        items[0] = 6;
        asset.Field("items").Element(first).SetScalar(7);
        asset.Field("items").Element(second).SetScalar(8);
        model.SetAssetSources(asset);

        // Assert（検証）
        Assert.Equal(new[] { 6, 8, 5 }, items);
        Assert.True(items.HasValueOverride(0));
        Assert.False(items.HasValueOverride(1));
        Assert.Equal(2, model.Context.UndoCount);
    }
}
