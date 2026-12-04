using PropertyGraphKit.Core;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

namespace PropertyGraphKit.Test;

public sealed class PropertyInspectionTests
{
    [Fact]
    public void 空のリストに既定値の要素を追加すると共通履歴から一度で取り消せる()
    {
        // Arrange（準備）
        var document = new Document();
        using var model = new GeneratedHoge(null, document.InheritanceContext);
        using var inspection = new PropertyInspection(model);
        var list = Assert.Single(inspection.Lists);

        // Act（実行）
        list.Add();
        var id = Assert.Single(list.Items).Id;
        var hasOverride = list.HasStructureOverride;
        var score = model.Children[0].Score;
        var undone = document.Undo();

        // Assert（検証）
        Assert.NotEqual(Guid.Empty, id);
        Assert.True(hasOverride);
        Assert.Equal(10, score);
        Assert.True(undone);
        Assert.Empty(list.Items);
        Assert.False(list.HasStructureOverride);
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void 詳細リストで移動した要素は親の変更に追従し構造の上書きを解除できる()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge();
        using var template = new GeneratedChild();
        parent.Children.Add(template);
        parent.Children.Add(template);
        using var child = new GeneratedHoge(parent);
        using var inspection = new PropertyInspection(child);
        var list = Assert.Single(inspection.Lists);
        var firstId = list.Items[0].Id;
        var secondId = list.Items[1].Id;

        // Act（実行）
        list.Move(firstId, 1);
        parent.Children[0].Score = 31;
        var moved = (list.Items[1].Id, child.Children[1].Score);
        list.Remove(secondId);
        var remaining = Assert.Single(list.Items).Id;
        list.ClearStructureOverride();

        // Assert（検証）
        Assert.Equal((firstId, 31), moved);
        Assert.Equal(firstId, remaining);
        Assert.False(list.HasStructureOverride);
        Assert.Equal(new[] { firstId, secondId }, list.Items.Select(item => item.Id));
        Assert.True(child.Context.Undo());
        Assert.True(list.HasStructureOverride);
        Assert.Equal(firstId, Assert.Single(list.Items).Id);
    }

    private static ObjectSchema CreateSchema()
    {
        var child = new ObjectSchema("entry",
            [new PropertySchema("score", "Score", new ScalarSchema(typeof(int)))]);
        return new ObjectSchema("model",
        [
            new PropertySchema("a", "A", new ScalarSchema(typeof(string), "親")),
            new PropertySchema("b", "B", new ScalarSchema(typeof(string))),
            new PropertySchema("items", "Items", new ListSchema(child))
        ]);
    }

    [Fact]
    public void 親の変更は該当する表示行だけに通知され読み取りは履歴を作らない()
    {
        // Arrange（準備）
        var schema = CreateSchema();
        using var parent = new DynamicInheritableObject(schema);
        using var child = new DynamicInheritableObject(schema, parent);
        using var inspection = new PropertyInspection(child);
        var changes = new List<string>();
        foreach (var row in inspection.Rows)
            row.PropertyChanged += (_, args) => changes.Add(row.Name + "." + args.PropertyName);

        // Act（実行）
        parent.Set("新しい値", "A");

        // Assert（検証）
        Assert.Equal(["A.Value"], changes);
        Assert.Equal("新しい値", inspection.Rows[0].Value);
        Assert.False(inspection.Rows[0].HasOverride);
        Assert.Equal(0, child.Context.UndoCount);
    }

    [Fact]
    public void 詳細行の上書き解除を取り消すと表示値と上書き状態が戻る()
    {
        // Arrange（準備）
        var schema = CreateSchema();
        using var parent = new DynamicInheritableObject(schema);
        using var child = new DynamicInheritableObject(schema, parent);
        using var inspection = new PropertyInspection(child);
        var row = inspection.Rows[0];
        row.SetValue(null);
        row.ClearOverride();

        // Act（実行）
        child.Context.Undo();

        // Assert（検証）
        Assert.Null(row.Value);
        Assert.True(row.HasOverride);
        Assert.Null(child.Get("A"));
        Assert.Equal("親", parent.Get("A"));
    }

    [Fact]
    public void 親が並べ替えた後も同じ行から同じ要素を編集できる()
    {
        // Arrange（準備）
        var schema = CreateSchema();
        var elementSchema = (ObjectSchema)((ListSchema)schema.Properties[2].Value).Element;
        using var element = new DynamicInheritableObject(elementSchema);
        using var parent = new DynamicInheritableObject(schema);
        var parentItems = parent.GetList<InheritableObject>("Items");
        parentItems.Add(element);
        parentItems.Add(element);
        using var child = new DynamicInheritableObject(schema, parent);
        using var inspection = new PropertyInspection(child);
        var first = inspection.Rows.Single(row => row.Name == "Items[0].Score");

        // Act（実行）
        parentItems.Move(0, 1);
        first.SetValue(15);

        // Assert（検証）
        Assert.Same(first, inspection.Rows.Single(row => row.Name == "Items[1].Score"));
        var childItems = child.GetList<InheritableObject>("Items");
        Assert.Equal(15, childItems[1].Get<int>("Score"));
        Assert.False(childItems.HasStructureOverride);
        Assert.Equal(0, parentItems[1].Get<int>("Score"));
    }

    [Fact]
    public void 詳細表示を閉じると以前の行には変更が届かない()
    {
        // Arrange（準備）
        using var model = new DynamicInheritableObject(CreateSchema());
        var inspection = new PropertyInspection(model);
        var row = inspection.Rows[0];
        inspection.Dispose();

        // Act（実行）
        model.Set("切り替え後", "A");

        // Assert（検証）
        Assert.Equal("親", row.Value);
    }

    [Theory]
    [InlineData("Add")]
    [InlineData("Remove")]
    [InlineData("Move")]
    [InlineData("Sort")]
    public void 構造編集後の詳細行は同じ要素のアセット値と親の値を表示する(string operation)
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge();
        using var template = new GeneratedChild();
        foreach (var score in new[] { 30, 20, 10 })
        {
            template.Score = score;
            parent.Children.Add(template);
        }
        using var child = new GeneratedHoge(parent);
        var targetId = parent.Children.GetElementId(0);
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        asset.Field(nameof(child.Children)).Element(targetId).Field(nameof(template.Name)).SetScalar("アセット名");
        child.SetAssetSources(asset);
        using var inspection = new PropertyInspection(child);
        var name = inspection.Rows.Single(row => row.Name == "Children[0].Name");
        var scoreRow = inspection.Rows.Single(row => row.Name == "Children[0].Score");

        // Act（実行）
        switch (operation)
        {
            case "Add": child.Children.Add(template); break;
            case "Remove": child.Children.RemoveAt(1); break;
            case "Move": child.Children.Move(0, 2); break;
            case "Sort": child.Children.Sort((a, b) => a.Score.CompareTo(b.Score)); break;
            default: throw new ArgumentOutOfRangeException(nameof(operation));
        }
        parent.Children[0].Score = 50;

        // Assert（検証）
        Assert.True(child.Children.HasStructureOverride);
        Assert.Equal(1, child.Context.UndoCount);
        Assert.Contains(name, inspection.Rows);
        Assert.Contains(scoreRow, inspection.Rows);
        Assert.Equal("アセット名", name.Value);
        Assert.Equal(50, scoreRow.Value);
        Assert.False(name.HasOverride);
        Assert.False(scoreRow.HasOverride);
    }
}
