namespace PropertyGraphKit.Test;

using System.Text.Json;
using PropertyGraphKit.Core;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class InheritanceStateTests
{
    [Fact]
    public void 保存した親子を開き直すと値リンクと明示的な上書きと要素IDが復元される()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge { A = 51 };
        using var item = new GeneratedChild { Name = "親の名前", Score = 10 };
        parent.Children.Add(item);
        var firstId = parent.Children.GetElementId(0);
        parent.Children.Add(item);
        parent.Lookup.Add("親のキー", item);
        var dictionaryId = parent.Lookup.GetElementId("親のキー");
        using var child = new GeneratedHoge(parent) { B = null };
        var high = new InheritanceAsset(GeneratedHoge.Definition);
        high.Field("Children").Element(firstId).Field("Score").SetScalar(29);
        var low = new InheritanceAsset(GeneratedHoge.Definition);
        low.Field("Children").Element(firstId).Field("Score").SetScalar(39);
        child.SetAssetSources(high, low);
        child.Children.Move(0, 1);
        child.Children[0].Score = 72;
        child.Lookup.RenameKey("親のキー", "ローカルのキー");
        var parentData = JsonSerializer.Serialize(InheritanceState.Capture(parent));
        var childData = JsonSerializer.Serialize(InheritanceState.Capture(child, "prefab", ["high", "low"]));
        var document = new Document();
        var requestedAssets = new List<string>();

        // Act（実行）
        using var restoredParent = Read(parentData).Restore(_ => new GeneratedHoge(null, document.InheritanceContext),
            decodeScalar: DecodeJson);
        using var restoredChild = Read(childData).Restore(
            prefab => new GeneratedHoge((GeneratedHoge?)prefab, document.InheritanceContext),
            requested => requested == "prefab" ? restoredParent : throw new KeyNotFoundException(),
            id => { requestedAssets.Add(id); return id == "high" ? high : low; }, DecodeJson);
        var hasHistoryAfterRestore = document.CanUndo;
        restoredParent.A = 90;
        restoredParent.Children[0].Name = "再読込後の名前";
        restoredParent.Lookup["親のキー"].Score = 80;

        // Assert（検証）
        Assert.Equal(new[] { "high", "low" }, requestedAssets);
        Assert.False(hasHistoryAfterRestore);
        Assert.Equal(90, restoredChild.A);
        Assert.Null(restoredChild.B);
        Assert.True(restoredChild.HasOverride(nameof(GeneratedHoge.B)));
        Assert.True(restoredChild.Children.HasStructureOverride);
        Assert.Equal(72, restoredChild.Children[0].Score);
        Assert.Equal(firstId, restoredChild.Children.GetElementId(1));
        Assert.Equal(29, restoredChild.Children[1].Score);
        Assert.Equal("再読込後の名前", restoredChild.Children[1].Name);
        Assert.Equal(dictionaryId, restoredChild.Lookup.GetElementId("ローカルのキー"));
        Assert.Equal(80, restoredChild.Lookup["ローカルのキー"].Score);
    }

    [Fact]
    public void 上流で削除済みの要素を開き直しても退避値を保持する()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge();
        using var item = new GeneratedChild { Score = 23 };
        parent.Children.Add(item);
        var id = parent.Children.GetElementId(0);
        using var child = new GeneratedHoge(parent);
        child.Children.Add(item);
        parent.Children.RemoveAt(0);
        var parentData = JsonSerializer.Serialize(InheritanceState.Capture(parent));
        var childData = JsonSerializer.Serialize(InheritanceState.Capture(child, "prefab"));
        using var restoredParent = Read(parentData).Restore(_ => new GeneratedHoge(), decodeScalar: DecodeJson);

        // Act（実行）
        using var restoredChild = Read(childData).Restore(prefab => new GeneratedHoge((GeneratedHoge?)prefab),
            _ => restoredParent, decodeScalar: DecodeJson);

        // Assert（検証）
        Assert.Empty(restoredParent.Children);
        Assert.Equal(id, restoredChild.Children.GetElementId(0));
        Assert.Equal(23, restoredChild.Children[0].Score);
        Assert.False(restoredChild.Children.HasValueOverride(0));
        Assert.False(restoredChild.Context.CanUndo);
    }

    [Fact]
    public void 表示名が変わっても同じプロパティIDで差分を復元できる()
    {
        // Arrange（準備）
        var oldSchema = new ObjectSchema("model", [new PropertySchema("field/value", "Before", new ScalarSchema(typeof(int)))]);
        var newSchema = new ObjectSchema("model", [new PropertySchema("field/value", "After", new ScalarSchema(typeof(int)))]);
        using var model = new DynamicInheritableObject(oldSchema);
        model.Set(42, "Before");
        var state = InheritanceState.Capture(model);

        // Act（実行）
        using var restored = state.Restore(_ => new DynamicInheritableObject(newSchema));

        // Assert（検証）
        Assert.Equal(42, restored.Get<int>("After"));
        Assert.True(restored.HasOverride("After"));
    }

    [Fact]
    public void 重複要素IDを持つ保存状態は共有履歴を変更せずに拒否する()
    {
        // Arrange（準備）
        using var model = new GeneratedHoge();
        var document = new Document();
        var id = Guid.NewGuid();
        var state = InheritanceState.Capture(model) with
        {
            Structures = [new SavedStructure("/p:Children", [new SavedElement(id, null), new SavedElement(id, null)])]
        };

        // Act（実行）
        var failure = Record.Exception(() => state.Restore(_ => new GeneratedHoge(null, document.InheritanceContext)));

        // Assert（検証）
        Assert.IsType<ArgumentException>(failure);
        Assert.False(document.CanUndo);
        Assert.False(document.CanRedo);
    }

    private static InheritanceState Read(string text) => JsonSerializer.Deserialize<InheritanceState>(text)!;

    private static object? DecodeJson(object value, Type type) => ((JsonElement)value).Deserialize(type);
}
