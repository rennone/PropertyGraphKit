namespace PropertyGraphKit.Test;

using System.Text.Json;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class InheritanceJsonTests
{
    [Fact]
    public void 生成モデルを出力すると継承値と明示的なヌルを実効値として読み取れる()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge { A = 20, B = "親の値" };
        using var item = new GeneratedChild { Score = 5 };
        parent.Children.Add(item);
        using var child = new GeneratedHoge(parent) { B = null };
        var undoCount = child.Context.UndoCount;

        // Act（実行）
        using var json = Export(child);

        // Assert（検証）
        var root = json.RootElement;
        Assert.Equal(20, root.GetProperty("A").GetInt32());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("B").ValueKind);
        Assert.Equal(5, root.GetProperty("Children")[0].GetProperty("Score").GetInt32());
        Assert.False(root.TryGetProperty("stable-a", out _));
        Assert.False(child.HasOverride(nameof(GeneratedHoge.A)));
        Assert.Equal(undoCount, child.Context.UndoCount);
    }

    [Fact]
    public void 動的モデルで入れ子の辞書を出力しても数値キーと要素順を保持する()
    {
        // Arrange（準備）
        var numbers = new ListSchema(new ScalarSchema(typeof(int?)));
        var schema = new ObjectSchema("test", [
            new("numbers", "Numbers", numbers),
            new("rows", "Rows", new DictionarySchema(new ScalarSchema(typeof(int)), numbers))
        ]);
        using var model = new DynamicInheritableObject(schema);
        var source = model.GetList<int?>("Numbers");
        source.Add(9);
        source.Add(null);
        model.GetDictionary<int, InheritableList<int?>>("Rows").Add(42, source);

        // Act（実行）
        using var json = Export(model);

        // Assert（検証）
        var row = Assert.Single(json.RootElement.GetProperty("Rows").EnumerateArray());
        Assert.Equal(42, row.GetProperty("key").GetInt32());
        var values = row.GetProperty("value");
        Assert.Equal(2, values.GetArrayLength());
        Assert.Equal(9, values[0].GetInt32());
        Assert.Equal(JsonValueKind.Null, values[1].ValueKind);
    }

    private static JsonDocument Export(InheritableObject value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            InheritanceJson.WriteEffective(writer, value);
        return JsonDocument.Parse(stream.ToArray());
    }
}
