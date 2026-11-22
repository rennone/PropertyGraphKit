using PropertyGraphKit.Core;
using PropertyGraphKit.Core.PropertyData;
using Xunit;

namespace PropertyGraphKit.Test;

public sealed class SourceArrayIdentityTests
{
    [Fact]
    public void ソース配列の二番目のハンドルを指定するとその要素を削除でき一回の取り消しで継承に戻る()
    {
        // Arrange（準備）
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d, 2d, 3d });
        var items = new PropertyDataArray(NodeId.New());
        var root = new PropertyDataStruct(NodeId.New());
        root.AddField("Items", items);
        var document = new Document(new[] { source });
        document.Register(root);
        var context = new EditContext { Document = document, Root = root };
        var handle = (IArrayHandle)new EditHandleFactory().Create(items, context);
        var second = handle[1];
        var canUndoAfterReading = document.CanUndo;

        // Act（実行）
        var removed = handle.Remove(second);
        var valuesAfterRemoval = ReadValues(handle);
        var hasStructureOverrideAfterRemoval = handle.HasStructureOverride;
        var undone = document.Undo();

        // Assert（検証）
        Assert.False(canUndoAfterReading);
        Assert.True(removed);
        Assert.Equal(new object?[] { 1d, 3d }, valuesAfterRemoval);
        Assert.True(hasStructureOverrideAfterRemoval);
        Assert.True(undone);
        Assert.False(handle.HasStructureOverride);
        Assert.Equal(new object?[] { 1d, 2d, 3d }, ReadValues(handle));
        Assert.False(document.CanUndo);
        Assert.True(document.CanRedo);
    }

    [Fact]
    public void ソース配列内で同じ値が続いていても各ハンドルの位置を区別できる()
    {
        // Arrange（準備）
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d, 1d });
        var items = new PropertyDataArray(NodeId.New());
        var root = new PropertyDataStruct(NodeId.New());
        root.AddField("Items", items);
        var document = new Document(new[] { source });
        document.Register(root);
        var context = new EditContext { Document = document, Root = root };
        var factory = new EditHandleFactory();
        var firstHandle = (IArrayHandle)factory.Create(items, context);
        var secondHandle = (IArrayHandle)factory.Create(items, context);
        var secondItem = firstHandle[1];

        // Act（実行）
        var index = secondHandle.IndexOf(secondItem);

        // Assert（検証）
        Assert.Equal(1, index);
        Assert.NotEqual(firstHandle[0].Id, secondItem.Id);
        Assert.Equal(secondItem.Id, secondHandle[1].Id);
        Assert.False(secondHandle.HasStructureOverride);
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void 別のソース配列に属する要素のハンドルを指定すると削除は行われない()
    {
        // Arrange（準備）
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d });
        source.SetArray("Others", new object?[] { 1d });
        var items = new PropertyDataArray(NodeId.New());
        var others = new PropertyDataArray(NodeId.New());
        var root = new PropertyDataStruct(NodeId.New());
        root.AddField("Items", items);
        root.AddField("Others", others);
        var document = new Document(new[] { source });
        document.Register(root);
        var context = new EditContext { Document = document, Root = root };
        var factory = new EditHandleFactory();
        var itemsHandle = (IArrayHandle)factory.Create(items, context);
        var othersHandle = (IArrayHandle)factory.Create(others, context);
        var otherItem = othersHandle[0];

        // Act（実行）
        var removed = itemsHandle.Remove(otherItem);

        // Assert（検証）
        Assert.False(removed);
        Assert.False(itemsHandle.Contains(otherItem));
        Assert.False(itemsHandle.HasStructureOverride);
        Assert.Single(itemsHandle);
        Assert.False(document.CanUndo);
    }

    private static object?[] ReadValues(IArrayHandle handle)
        => handle.Select(item => ((IScalarHandle)item).GetEffective()).ToArray();
}
