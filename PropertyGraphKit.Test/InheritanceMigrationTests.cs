namespace PropertyGraphKit.Test;

using System.Text.Json;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

[Inheritable("test.versioned-model", Version = 2)]
public sealed partial class VersionedModel : InheritableObject
{
    public partial int Score { get; set; }
}

public sealed class InheritanceMigrationTests
{
    private static readonly ObjectSchema EntrySchema = new("test.entry",
    [
        new PropertySchema("value", "Value", new ScalarSchema(typeof(int))),
        new PropertySchema("name", "Name", new ScalarSchema(typeof(string), "既定"))
    ]);

    [Fact]
    public void 版番号のない親子を移行すると要素IDと退避値と親への値リンクが維持される()
    {
        // Arrange（準備）
        var previous = CreateSchema("old", 1);
        var target = CreateSchema("current", 3);
        using var parent = new DynamicInheritableObject(previous);
        using var item = new DynamicInheritableObject(EntrySchema);
        item.Set(15, "Value");
        var parentItems = parent.GetList<InheritableObject>("Items");
        parentItems.Add(item);
        item.Set(25, "Value");
        parentItems.Add(item);
        var firstId = parentItems.GetElementId(0);
        var secondId = parentItems.GetElementId(1);
        using var child = new DynamicInheritableObject(previous, parent);
        var childItems = child.GetList<InheritableObject>("Items");
        childItems.Move(0, 1);
        parentItems.RemoveAt(1);
        var oldAsset = new InheritanceAsset(previous);
        child.SetAssetSources(oldAsset);
        var parentState = ReadLegacyState(parent);
        var childState = ReadLegacyState(child, "prefab", ["asset"]);
        var migrations = new InheritanceMigration[]
        {
            new(2, 3, state => RenameRootField(state, "/p:intermediate", "/p:current")),
            new(1, 2, state => RenameRootField(state, "/p:old", "/p:intermediate"))
        };
        var currentAsset = new InheritanceAsset(target);
        currentAsset.Field("current").Element(firstId).Field("value").SetScalar(45);

        // Act（実行）
        using var restoredParent = parentState.MigrateTo(target, migrations)
            .Restore(_ => new DynamicInheritableObject(target), decodeScalar: DecodeJson);
        using var restoredChild = childState.MigrateTo(target, migrations).Restore(
            source => new DynamicInheritableObject(target, source),
            id => id == "prefab" ? restoredParent : throw new KeyNotFoundException(id),
            id => id == "asset" ? currentAsset : throw new KeyNotFoundException(id),
            DecodeJson);
        restoredParent.GetList<InheritableObject>("Items")[0].Set("親で更新", "Name");
        var restoredItems = restoredChild.GetList<InheritableObject>("Items");

        // Assert（検証）
        Assert.Equal(1, childState.SchemaVersion);
        Assert.Equal("/p:old", Assert.Single(childState.Structures).Path);
        Assert.Equal(3, InheritanceState.Capture(restoredChild, "prefab", ["asset"]).SchemaVersion);
        Assert.True(restoredItems.HasStructureOverride);
        Assert.Equal(secondId, restoredItems.GetElementId(0));
        Assert.Equal(25, restoredItems[0].Get<int>("Value"));
        Assert.False(restoredItems.HasValueOverride(0));
        Assert.Equal(firstId, restoredItems.GetElementId(1));
        Assert.Equal("親で更新", restoredItems[1].Get<string>("Name"));
        Assert.Equal(45, restoredItems[1].Get<int>("Value"));
        Assert.False(restoredChild.Context.CanUndo);
    }

    [Fact]
    public void 移行で型が変わったスカラーを変換して復元できる()
    {
        // Arrange（準備）
        var previous = new ObjectSchema("score", [new PropertySchema("score", "Score", new ScalarSchema(typeof(int)))]);
        var target = new ObjectSchema("score", [new PropertySchema("score", "Score", new ScalarSchema(typeof(long)))])
        {
            Version = 2
        };
        using var model = new DynamicInheritableObject(previous);
        model.Set(12, "Score");
        var state = InheritanceState.Capture(model);
        var migration = new InheritanceMigration(1, 2, saved => saved with
        {
            Values = saved.Values.Select(entry => entry with { Value = (long)(int)entry.Value! }).ToArray()
        });

        // Act（実行）
        using var restored = state.MigrateTo(target, migration).Restore(_ => new DynamicInheritableObject(target));

        // Assert（検証）
        Assert.Equal(12L, restored.Get<long>("Score"));
        Assert.True(restored.HasOverride("Score"));
    }

    [Fact]
    public void 経路が途切れている場合は最初の移行も実行しない()
    {
        // Arrange（準備）
        using var model = new DynamicInheritableObject(CreateSchema("items", 1));
        var state = InheritanceState.Capture(model);
        var target = CreateSchema("items", 3);
        var called = false;
        var migration = new InheritanceMigration(1, 2, saved => { called = true; return saved; });

        // Act（実行）
        var error = Record.Exception(() => state.MigrateTo(target, migration));

        // Assert（検証）
        Assert.IsType<ArgumentException>(error);
        Assert.False(called);
        Assert.Equal(1, state.SchemaVersion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void 版が一致しない保存状態は直接復元できない(int version)
    {
        // Arrange（準備）
        var schema = CreateSchema("items", 1);
        using var model = new DynamicInheritableObject(schema);
        var state = InheritanceState.Capture(model) with { SchemaVersion = version };

        // Act（実行）
        var error = Record.Exception(() => state.Restore(_ => new DynamicInheritableObject(schema)));

        // Assert（検証）
        Assert.IsType<ArgumentException>(error);
    }

    [Fact]
    public void 生成型に指定した版で保存できる()
    {
        // Arrange（準備）
        using var model = new VersionedModel { Score = 14 };

        // Act（実行）
        var state = InheritanceState.Capture(model);

        // Assert（検証）
        Assert.Equal(2, VersionedModel.Definition.Version);
        Assert.Equal(2, state.SchemaVersion);
        Assert.Equal(14, Assert.Single(state.Values).Value);
    }

    private static ObjectSchema CreateSchema(string propertyId, int version)
        => new("test.list-migration", [new PropertySchema(propertyId, "Items", new ListSchema(EntrySchema))])
        {
            Version = version
        };

    private static InheritanceState RenameRootField(InheritanceState state, string oldPath, string newPath)
        => state.RemapPaths(path => path == oldPath || path.StartsWith(oldPath + "/", StringComparison.Ordinal)
            ? newPath + path[oldPath.Length..]
            : path);

    private static InheritanceState ReadLegacyState(InheritableObject model, string? parent = null, string[]? assets = null)
    {
        var state = InheritanceState.Capture(model, parent, assets);
        var json = JsonSerializer.Serialize(new
        {
            state.SchemaId, state.ParentReference, state.AssetReferences, state.Values, state.Structures, state.DetachedElements
        });
        return JsonSerializer.Deserialize<InheritanceState>(json)!;
    }

    private static object? DecodeJson(object value, Type type) => ((JsonElement)value).Deserialize(type);
}
