using PropertyGraphKit.Core;
using PropertyGraphKit.Core.PropertyData;
using Xunit;

namespace PropertyGraphKit.Test;

public sealed class FailedEditTests
{
    [Fact]
    public void 変換できない値を設定してもスカラーの実効値と上書き状態と履歴は変わらない()
    {
        // Arrange（準備）
        var source = new DictionaryValueSource();
        source.SetScalar("Power", 7d);
        var root = new PropertyDataStruct(NodeId.New());
        var power = new PropertyDataNumber(NodeId.New());
        root.AddField("Power", power);
        var document = new Document(new[] { source });
        document.Register(root);
        var context = new EditContext { Document = document, Root = root };
        var handle = (IScalarHandle)new EditHandleFactory().Create(power, context);
        handle.SetOverrideValue(9d);
        Assert.True(document.Undo());
        var previousLocalValue = handle.GetLocal();

        // Act（実行）
        var exception = Record.Exception(() => handle.SetOverrideValue("数値に変換できない値"));

        // Assert（検証）
        Assert.IsType<FormatException>(exception);
        Assert.False(handle.HasOverride);
        Assert.Equal(7d, handle.GetEffective());
        Assert.Equal(previousLocalValue, handle.GetLocal());
        Assert.False(document.CanUndo);
        Assert.True(document.Redo());
        Assert.Equal(9d, handle.GetEffective());
        Assert.False(document.CanRedo);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void 範囲外の削除で配列の実効値と上書き状態と履歴は変わらない(int index)
    {
        // Arrange（準備）
        var (document, node, handle, _) = CreateInheritedArrayWithRedo();

        // Act（実行）
        var exception = Record.Exception(() => handle.RemoveAt(index));

        // Assert（検証）
        Assert.IsType<ArgumentOutOfRangeException>(exception);
        AssertInheritedArrayAndRedo(document, node, handle);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void 範囲外の挿入で配列の実効値と上書き状態と履歴は変わらない(int index)
    {
        // Arrange（準備）
        var (document, node, handle, context) = CreateInheritedArrayWithRedo();
        var item = new PropertyDataNumber(NodeId.New());
        var itemHandle = new EditHandleFactory().Create(item, context);

        // Act（実行）
        var exception = Record.Exception(() => handle.Insert(index, itemHandle));

        // Assert（検証）
        Assert.IsType<ArgumentOutOfRangeException>(exception);
        AssertInheritedArrayAndRedo(document, node, handle);
        Assert.Null(item.Parent);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void 範囲外の置換で配列の実効値と上書き状態と履歴は変わらない(int index)
    {
        // Arrange（準備）
        var (document, node, handle, context) = CreateInheritedArrayWithRedo();
        var item = new PropertyDataNumber(NodeId.New());
        var itemHandle = new EditHandleFactory().Create(item, context);

        // Act（実行）
        var exception = Record.Exception(() => { handle[index] = itemHandle; });

        // Assert（検証）
        Assert.IsType<ArgumentOutOfRangeException>(exception);
        AssertInheritedArrayAndRedo(document, node, handle);
        Assert.Null(item.Parent);
    }

    private static (Document Document, PropertyDataArray Node, IArrayHandle Handle, EditContext Context)
        CreateInheritedArrayWithRedo()
    {
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d, 2d, 3d });
        var root = new PropertyDataStruct(NodeId.New());
        var node = new PropertyDataArray(NodeId.New());
        root.AddField("Items", node);
        var document = new Document(new[] { source });
        document.Register(root);
        var context = new EditContext { Document = document, Root = root };
        var handle = (IArrayHandle)new EditHandleFactory().Create(node, context);
        handle.Clear();
        Assert.True(document.Undo());
        return (document, node, handle, context);
    }

    private static void AssertInheritedArrayAndRedo(Document document, PropertyDataArray node, IArrayHandle handle)
    {
        Assert.False(handle.HasStructureOverride);
        Assert.Empty(node.LocalItems);
        Assert.Equal(new object?[] { 1d, 2d, 3d }, handle.Cast<IScalarHandle>().Select(item => item.GetEffective()));
        Assert.False(document.CanUndo);
        Assert.True(document.Redo());
        Assert.Empty(handle);
        Assert.False(document.CanRedo);
    }
}
