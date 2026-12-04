namespace PropertyGraphKit.Test;

using System.Text.Json;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class InheritanceSchemaJsonTests
{
    private const string Definition = """
        {
          "root": "enemy",
          "objects": [
            {
              "id": "enemy",
              "version": 2,
              "properties": [
                { "id": "hp", "name": "Health", "schema": { "kind": "scalar", "type": "int", "default": 100 } },
                { "id": "rank", "name": "Rank", "schema": { "kind": "scalar", "type": "int", "nullable": true, "default": null } },
                { "id": "primary", "name": "Primary", "schema": { "kind": "object", "id": "item" } },
                { "id": "items", "name": "Items", "schema": {
                  "kind": "list", "element": { "kind": "object", "id": "item" }
                } },
                { "id": "groups", "name": "Groups", "schema": {
                  "kind": "dictionary", "key": "int",
                  "value": { "kind": "list", "element": { "kind": "object", "id": "item" } }
                } }
              ]
            },
            {
              "id": "item",
              "properties": [
                { "id": "weight", "name": "Weight", "schema": { "kind": "scalar", "type": "decimal", "default": 2.5 } }
              ]
            }
          ]
        }
        """;

    [Fact]
    public void 同じオブジェクトIDへの参照は辞書やリストの入れ子でも同じ定義を使う()
    {
        // Arrange（準備）
        using var json = JsonDocument.Parse(Definition);

        // Act（実行）
        var root = InheritanceSchemaJson.Read(json.RootElement);
        using var model = new DynamicInheritableObject(root);
        var primary = model.GetObject<InheritableObject>("Primary");
        var itemsSchema = Assert.IsType<ListSchema>(root.Properties.Single(property => property.Id == "items").Value);
        var groupsSchema = Assert.IsType<DictionarySchema>(root.Properties.Single(property => property.Id == "groups").Value);

        // Assert（検証）
        Assert.Equal(2, root.Version);
        Assert.Equal(100, model.Get<int>("Health"));
        Assert.Null(model.Get<int?>("Rank"));
        Assert.Equal(2.5m, primary.Get<decimal>("Weight"));
        Assert.Same(primary.Schema, itemsSchema.Element);
        Assert.Same(primary.Schema, Assert.IsType<ListSchema>(groupsSchema.Value).Element);
        Assert.Empty(model.GetDictionary<int, InheritableList<InheritableObject>>("Groups"));
        Assert.False(model.Context.CanUndo);
    }

    [Fact]
    public void JSONで定義したモデルでもAssetと親を継承して要素の編集を取り消せる()
    {
        // Arrange（準備）
        var root = InheritanceSchemaJson.Parse(Definition);
        using var parent = new DynamicInheritableObject(root);
        var parentItems = parent.GetList<InheritableObject>("Items");
        parentItems.Add(parent.GetObject<InheritableObject>("Primary"));
        var id = parentItems.GetElementId(0);
        using var child = new DynamicInheritableObject(root, parent);
        var asset = new InheritanceAsset(root);
        asset.Field("hp").SetScalar(80);
        child.SetAssetSources(asset);
        var childItems = child.GetList<InheritableObject>("Items");

        // Act（実行）
        childItems[0].Set(4m, "Weight");
        var edited = childItems[0].Get<decimal>("Weight");
        var undone = child.Context.Undo();

        // Assert（検証）
        Assert.Equal(80, child.Get<int>("Health"));
        Assert.Equal(4m, edited);
        Assert.True(undone);
        Assert.False(childItems.HasStructureOverride);
        Assert.Equal(id, childItems.GetElementId(0));
        Assert.Equal(2.5m, childItems[0].Get<decimal>("Weight"));
    }

    [Theory]
    [InlineData("""{"root":"missing","objects":[]}""", "$.root")]
    [InlineData("""{"root":"x","objects":[{"id":"x","properties":[]},{"id":"x","properties":[]}]}""", "$.objects[1].id")]
    [InlineData("""{"root":"x","objects":[{"id":"x","version":0,"properties":[]}]}""", "$.objects[0].version")]
    [InlineData("""{"root":"x","objects":[{"id":"x","properties":[]}],"root":"y"}""", "$.root")]
    public void 不正なルートやオブジェクト定義は該当項目のパスを報告する(string definition, string path)
    {
        // Arrange（準備）
        using var json = JsonDocument.Parse(definition);

        // Act（実行）
        var error = Record.Exception(() => InheritanceSchemaJson.Read(json.RootElement));

        // Assert（検証）
        Assert.Equal(path, Assert.IsType<JsonException>(error).Path);
    }

    [Theory]
    [InlineData("""{"kind":"object","id":"missing"}""", "id")]
    [InlineData("""{"kind":"list","element":{"kind":"object","id":"test"}}""", "element.id")]
    [InlineData("""{"kind":"scalar","type":"int","default":null}""", "default")]
    [InlineData("""{"kind":"scalar","type":"byte","default":256}""", "default")]
    [InlineData("""{"kind":"scalar","type":"int","defualt":3}""", "defualt")]
    [InlineData("""{"kind":"dictionary","key":"object","value":{"kind":"scalar","type":"int"}}""", "key")]
    public void 不正な値スキーマはエラーのパスを報告する(string value, string field)
    {
        // Arrange（準備）
        var definition = $$"""
            {
              "root": "test",
              "objects": [{
                "id": "test",
                "properties": [{ "id": "field", "name": "Field", "schema": {{value}} }]
              }]
            }
            """;

        // Act（実行）
        var error = Record.Exception(() => InheritanceSchemaJson.Parse(definition));

        // Assert（検証）
        Assert.Equal("$.objects[0].properties[0].schema." + field, Assert.IsType<JsonException>(error).Path);
    }

    [Fact]
    public void 参照を展開したスキーマの深さをキャッシュ済みの参照にも適用する()
    {
        // Arrange（準備）
        var objects = Enumerable.Range(0, 65).Select(index => new
        {
            id = $"type-{index}",
            properties = index == 0 ? [] : new[]
            {
                new { id = "previous", name = "Previous", schema = new { kind = "object", id = $"type-{index - 1}" } }
            }
        });
        var definition = JsonSerializer.Serialize(new { root = "type-0", objects });

        // Act（実行）
        var error = Record.Exception(() => InheritanceSchemaJson.Parse(definition));

        // Assert（検証）
        Assert.Equal("$.objects[64].properties[0].schema.id", Assert.IsType<JsonException>(error).Path);
    }
}
