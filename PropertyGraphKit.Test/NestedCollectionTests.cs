namespace PropertyGraphKit.Test;

using PropertyGraphKit.Core.Inheritance;
using Xunit;

[Inheritable]
internal sealed partial class NestedCollectionModel : InheritableObject
{
    public partial InheritableList<int> Numbers { get; }
    public partial InheritableList<InheritableList<int>> Rows { get; }
    public partial InheritableDictionary<string, InheritableList<int>> NamedRows { get; }
}

public sealed class NestedCollectionTests
{
    [Fact]
    public void 入れ子のリストを追加すると値をコピーして独立した要素になる()
    {
        // Arrange（準備）
        using var model = new NestedCollectionModel();
        model.Numbers.Add(7);

        // Act（実行）
        model.Rows.Add(model.Numbers);
        model.Numbers[0] = 9;

        // Assert（検証）
        Assert.Equal(7, model.Rows[0][0]);
        Assert.NotEqual(model.Numbers.GetElementId(0), model.Rows[0].GetElementId(0));
    }

    [Fact]
    public void 辞書内のリストの置換を取り消すと親のリストの継承が復元する()
    {
        // Arrange（準備）
        using var parent = new NestedCollectionModel();
        parent.Numbers.Add(7);
        parent.NamedRows.Add("行", parent.Numbers);
        using var child = new NestedCollectionModel(parent);

        // Act（実行）
        child.NamedRows["行"] = child.Numbers;
        parent.NamedRows["行"][0] = 8;
        var replaced = child.NamedRows["行"][0];
        var overriddenStructure = child.NamedRows.HasStructureOverride;
        var undone = child.Context.Undo();

        // Assert（検証）
        Assert.Equal(7, replaced);
        Assert.False(overriddenStructure);
        Assert.True(undone);
        Assert.Equal(8, child.NamedRows["行"][0]);
    }

    [Fact]
    public void 空のリストで上書きした要素も上書きを解除できる()
    {
        // Arrange（準備）
        using var parent = new NestedCollectionModel();
        parent.Numbers.Add(7);
        parent.Rows.Add(parent.Numbers);
        using var child = new NestedCollectionModel(parent);
        using var empty = new NestedCollectionModel();
        child.Rows[0] = empty.Numbers;
        var wasOverridden = child.Rows.HasValueOverride(0);

        // Act（実行）
        child.Rows.ClearValueOverride(0);

        // Assert（検証）
        Assert.True(wasOverridden);
        Assert.False(child.Rows.HasValueOverride(0));
        Assert.Equal(7, Assert.Single(child.Rows[0]));
    }

    [Fact]
    public void 動的APIで入れ子の辞書をキー型を保って取得できる()
    {
        // Arrange（準備）
        var map = new DictionarySchema(new ScalarSchema(typeof(int)), new ScalarSchema(typeof(string)));
        var schema = new ObjectSchema("test", [
            new("map", "Map", map),
            new("rows", "Rows", new ListSchema(map))
        ]);
        using var value = new DynamicInheritableObject(schema);
        var source = value.GetDictionary<int, string>("Map");
        source.Add(5, "値");
        var rows = value.GetList<object>("Rows");
        rows.Add(source);

        // Act（実行）
        var nested = rows[0];

        // Assert（検証）
        var dictionary = Assert.IsAssignableFrom<InheritableDictionary<int, object>>(nested);
        Assert.Equal("値", dictionary[5]);
        Assert.True(dictionary.ContainsKey(5));
    }
}
