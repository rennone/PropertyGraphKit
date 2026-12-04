namespace PropertyGraphKit.Test;

using System.Text.Json;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class InheritanceAssetJsonTests
{
    private static readonly Guid ItemId = Guid.Parse("26cb0231-fa93-473e-80de-52f5a679993f");
    private static readonly ObjectSchema Schema = new("asset-test",
    [
        new PropertySchema("status", "Status", new ScalarSchema(typeof(string), "既定")),
        new PropertySchema("score", "Score", new ScalarSchema(typeof(int), 10)),
        new PropertySchema("items", "Items", new ListSchema(new ScalarSchema(typeof(int)))),
        new PropertySchema("lookup", "Lookup", new DictionarySchema(new ScalarSchema(typeof(int)), new ScalarSchema(typeof(string))))
    ]) { Version = 2 };

    [Fact]
    public void 読み込んだAssetのヌルは優先され省いた値はPrefabから継承する()
    {
        // Arrange（準備）
        var definition = """
            { "schemaId": "asset-test", "schemaVersion": 2,
              "values": [{ "path": "/p:status", "value": null }] }
            """;
        var asset = InheritanceAssetJson.Parse(definition, Schema);
        using var prefab = new DynamicInheritableObject(Schema);
        prefab.Set(40, "Score");
        using var instance = new DynamicInheritableObject(Schema, prefab);

        // Act（実行）
        instance.SetAssetSources(asset);

        // Assert（検証）
        Assert.Null(instance.Get("Status"));
        Assert.Equal(40, instance.Get<int>("Score"));
        Assert.False(instance.Context.CanUndo);
    }

    [Fact]
    public void 読み込んだリストと辞書は指定の要素IDとキーを保つ()
    {
        // Arrange（準備）
        var definition = $$"""
            {
              "schemaId": "asset-test", "schemaVersion": 2,
              "values": [
                { "path": "/p:items/e:{{ItemId:N}}", "value": 20 },
                { "path": "/p:lookup/e:{{ItemId:N}}", "value": "辞書値" }
              ],
              "structures": [
                { "path": "/p:items", "elements": [{ "id": "{{ItemId}}", "key": null }] },
                { "path": "/p:lookup", "elements": [{ "id": "{{ItemId}}", "key": 4 }] }
              ]
            }
            """;
        using var model = new DynamicInheritableObject(Schema);

        // Act（実行）
        model.SetAssetSources(InheritanceAssetJson.Parse(definition, Schema));

        // Assert（検証）
        var list = model.GetList<int>("Items");
        var dictionary = model.GetDictionary<int, string>("Lookup");
        Assert.Equal(20, Assert.Single(list));
        Assert.Equal(ItemId, list.GetElementId(0));
        Assert.Equal("辞書値", dictionary[4]);
        Assert.Equal(ItemId, dictionary.GetElementId(4));
    }

    [Theory]
    [InlineData("""{ "schemaId": "other", "schemaVersion": 2 }""")]
    [InlineData("""{ "schemaId": "asset-test", "schemaVersion": 1 }""")]
    [InlineData("""{ "schemaId": "asset-test", "schemaVersion": 2, "values": [{ "path": "/p:score" }] }""")]
    [InlineData("""{ "schemaId": "asset-test", "schemaVersion": 2, "values": [{ "path": "/p:score", "value": null }] }""")]
    [InlineData("""{ "schemaId": "asset-test", "schemaVersion": 2, "values": [{ "path": "/p:unknown", "value": 3 }] }""")]
    public void スキーマ不一致や不正な値を含むAssetを読み込めない(string definition)
    {
        // Arrange（準備）
        var schema = Schema;

        // Act（実行）
        var error = Record.Exception(() => InheritanceAssetJson.Parse(definition, schema));

        // Assert（検証）
        Assert.IsType<JsonException>(error);
    }
}
