namespace PropertyGraphKit.Test;

using System.Text.Json;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class StructSchemaTests
{
    private readonly record struct Point(int X, int Y, int Tag = 7);
    private static readonly StructSchema<Point>.Member<int> X =
        new("x", "X", p => p.X, (p, v) => p with { X = v });
    private static readonly StructSchema<Point>.Member<int> Y =
        new("y", "Y", p => p.Y, (p, v) => p with { Y = v });
    private static readonly StructSchema<Point> Position = new("point", new Point(1, 2), X, Y);
    private static readonly ObjectSchema Root = new("root", [new PropertySchema("pos", "Position", Position.Definition)]);

    [Fact]
    public void 子でXだけ上書きするとYは親に追従し読み取りで履歴が増えない()
    {
        // Arrange（準備）
        using var parent = new DynamicInheritableObject(Root);
        using var child = new DynamicInheritableObject(Root, parent);
        var source = Position.Edit(parent, "Position");
        var edit = Position.Edit(child, "Position");

        // Act（実行）
        edit.Set(X, 10);
        source.Set(X, 3);
        source.Set(Y, 4);
        var count = child.Context.UndoCount;
        var value = edit.Value;

        // Assert（検証）
        Assert.Equal(new Point(10, 4), value);
        Assert.Equal(new Point(3, 4), source.Value);
        Assert.True(edit.HasOverride(X));
        Assert.False(edit.HasOverride(Y));
        Assert.Equal(count, child.Context.UndoCount);
    }

    [Fact]
    public void 検査行から編集したXを解除すると最新の親の値に戻る()
    {
        // Arrange（準備）
        using var parent = new DynamicInheritableObject(Root);
        using var child = new DynamicInheritableObject(Root, parent);
        using var inspection = new PropertyInspection(child);
        var row = inspection.Rows.Single(r => r.Name == "Position.X");
        var edit = Position.Edit(child, "Position");
        row.SetValue(12);
        Position.Edit(parent, "Position").Set(X, 5);

        // Act（実行）
        var before = edit.Value;
        edit.ClearOverride(X);

        // Assert（検証）
        Assert.Equal(new Point(12, 2), before);
        Assert.Equal(new Point(5, 2), edit.Value);
        Assert.False(row.HasOverride);
        Assert.Equal(5, row.Value);
    }

    [Fact]
    public void 保存復元後もXの解除を取り消して再実行できYは継承する()
    {
        // Arrange（準備）
        using var parent = new DynamicInheritableObject(Root);
        using var child = new DynamicInheritableObject(Root, parent);
        Position.Edit(child, "Position").Set(X, 9);
        var json = JsonSerializer.Serialize(InheritanceState.Capture(child, "parent"));
        var state = JsonSerializer.Deserialize<InheritanceState>(json)!;

        // Act（実行）
        using var restored = state.Restore(p => new DynamicInheritableObject(Root, p),
            _ => parent, decodeScalar: (value, type) => ((JsonElement)value).Deserialize(type));
        var edit = Position.Edit(restored, "Position");
        var history = restored.Context.CanUndo;
        Position.Edit(parent, "Position").Set(Y, 6);
        var initial = edit.Value;
        edit.ClearOverride(X);
        var cleared = edit.Value;
        restored.Context.Undo();
        var undone = edit.Value;
        restored.Context.Redo();

        // Assert（検証）
        Assert.False(history);
        Assert.Equal(new Point(9, 6), initial);
        Assert.Equal(new Point(1, 6), cleared);
        Assert.Equal(initial, undone);
        Assert.Equal(cleared, edit.Value);
        Assert.False(edit.HasOverride(Y));
    }
}
