using PropertyGraphKit.Core;
using PropertyGraphKit.Core.PropertyData;
using Xunit;

namespace PropertyGraphKit.Test;

public sealed class MaterializedElementTests
{
    private static (Document document, IArrayHandle items) AddToInheritedArray()
    {
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d, 2d });
        var node = new PropertyDataArray(NodeId.New());
        var root = new PropertyDataStruct(NodeId.New());
        root.AddField("Items", node);
        var document = new Document([source]);
        document.Register(root);
        var context = new EditContext { Root = root, Document = document };
        var factory = new EditHandleFactory();
        var items = (IArrayHandle)factory.Create(node, context);
        items.Add(factory.Create(new PropertyDataNumber(NodeId.New()), context));
        return (document, items);
    }

    [Fact]
    public void 配列への追加でローカル化した既存要素を編集できる()
    {
        // Arrange（準備）
        var (_, items) = AddToInheritedArray();
        var first = (IScalarHandle)items[0];

        // Act（実行）
        first.SetOverrideValue(9d);

        // Assert（検証）
        Assert.Equal(9d, ((IScalarHandle)items[0]).GetEffective());
        Assert.Equal(2d, ((IScalarHandle)items[1]).GetEffective());
    }

    [Fact]
    public void 配列の実体化と要素編集をやり直すと同じ要素に値が戻る()
    {
        // Arrange（準備）
        var (document, items) = AddToInheritedArray();
        var first = (IScalarHandle)items[0];
        first.SetOverrideValue(9d);
        document.Undo();
        document.Undo();

        // Act（実行）
        document.Redo();
        document.Redo();

        // Assert（検証）
        Assert.Equal(first.Id, items[0].Id);
        Assert.Equal(9d, ((IScalarHandle)items[0]).GetEffective());
    }
}
