using PropertyGraphKit.Core.PropertyData;

namespace PropertyGraphKit.Test;

using PropertyGraphKit.Core;
using Xunit;

public sealed class CoreModelTests
{
    [Fact]
    public void スカラーは上書きするとローカル値を使い解除するとソース値に戻る()
    {
        var source = new DictionaryValueSource();
        source.SetScalar("Health", 10d);

        var root = new PropertyDataStruct(NodeId.New());
        var health = new PropertyDataNumber(NodeId.New());
        root.AddField("Health", health);

        var doc = new Document(new[] { source });
        doc.Register(root);
        var handle = CreateScalarHandle(doc, root, health);

        Assert.Equal(10d, handle.GetEffective());

        handle.SetOverrideValue(15d);
        Assert.Equal(15d, handle.GetEffective());

        handle.ClearOverride();
        Assert.Equal(10d, handle.GetEffective());
    }

    [Fact]
    public void スカラーは優先順位が最も高いソースの値を使う()
    {
        var asset = new DictionaryValueSource();
        var prefab = new DictionaryValueSource();
        var fallback = new DictionaryValueSource();

        asset.SetScalar("Damage", 100d);
        prefab.SetScalar("Damage", 50d);
        fallback.SetScalar("Damage", 10d);

        var root = new PropertyDataStruct(NodeId.New());
        var damage = new PropertyDataNumber(NodeId.New());
        root.AddField("Damage", damage);

        var doc = new Document(new IValueSource[] { asset, prefab, fallback });
        doc.Register(root);

        var handle = CreateScalarHandle(doc, root, damage);
        Assert.Equal(100d, handle.GetEffective());
    }

    [Fact]
    public void 配列の構造を上書きしていない場合はソースの要素数を使う()
    {
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d, 2d, 3d });

        var root = new PropertyDataStruct(NodeId.New());
        var items = new PropertyDataArray(NodeId.New());
        root.AddField("Items", items);

        var doc = new Document(new[] { source });
        doc.Register(root);

        var handle = CreateArrayHandle(doc, root, items);

        Assert.False(handle.HasStructureOverride);
        Assert.Equal(3, handle.Count);
    }

    [Fact]
    public void 配列から要素を削除すると構造が上書きされる()
    {
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d, 2d, 3d });

        var root = new PropertyDataStruct(NodeId.New());
        var items = new PropertyDataArray(NodeId.New());
        root.AddField("Items", items);

        var doc = new Document(new[] { source });
        doc.Register(root);

        var handle = CreateArrayHandle(doc, root, items);
        handle.RemoveAt(1);

        Assert.True(handle.HasStructureOverride);
        Assert.Equal(2, handle.Count);
    }

    [Fact]
    public void 配列への要素追加で構造が上書きされ取り消しとやり直しができる()
    {
        var source = new DictionaryValueSource();
        source.SetArray("Items", new object?[] { 1d, 2d, 3d });

        var root = new PropertyDataStruct(NodeId.New());
        var items = new PropertyDataArray(NodeId.New());
        root.AddField("Items", items);

        var doc = new Document(new[] { source });
        doc.Register(root);

        var context = new EditContext { Document = doc, Root = root };
        var factory = new EditHandleFactory();
        var handle = (IArrayHandle)factory.Create(items, context);
        var newNode = new PropertyDataNumber(NodeId.New());
        var newHandle = (IEditHandle)factory.Create(newNode, context);

        handle.Add(newHandle);
        Assert.True(handle.HasStructureOverride);
        Assert.Equal(4, handle.Count);

        Assert.True(doc.Undo());
        Assert.False(handle.HasStructureOverride);
        Assert.Equal(3, handle.Count);

        Assert.True(doc.Redo());
        Assert.True(handle.HasStructureOverride);
        Assert.Equal(4, handle.Count);
    }

    [Fact]
    public void スカラーの上書きと解除を取り消してやり直せる()
    {
        var source = new DictionaryValueSource();
        source.SetScalar("Power", 7d);

        var root = new PropertyDataStruct(NodeId.New());
        var power = new PropertyDataNumber(NodeId.New());
        root.AddField("Power", power);

        var doc = new Document(new[] { source });
        doc.Register(root);

        var handle = CreateScalarHandle(doc, root, power);
        handle.SetOverrideValue(9d);
        Assert.Equal(9d, handle.GetEffective());

        handle.ClearOverride();
        Assert.Equal(7d, handle.GetEffective());

        Assert.True(doc.Undo());
        Assert.Equal(9d, handle.GetEffective());

        Assert.True(doc.Undo());
        Assert.Equal(7d, handle.GetEffective());

        Assert.True(doc.Redo());
        Assert.Equal(9d, handle.GetEffective());
    }

    private static IScalarHandle CreateScalarHandle(Document document, PropertyDataStruct root, PropertyDataScalar scalar)
    {
        var context = new EditContext { Document = document, Root = root };
        var factory = new EditHandleFactory();
        return (IScalarHandle)factory.Create(scalar, context);
    }

    private static IArrayHandle CreateArrayHandle(Document document, PropertyDataStruct root, PropertyDataArray array)
    {
        var context = new EditContext { Document = document, Root = root };
        var factory = new EditHandleFactory();
        return (IArrayHandle)factory.Create(array, context);
    }
}
