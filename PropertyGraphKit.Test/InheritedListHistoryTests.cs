using PropertyGraphKit.Core;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

namespace PropertyGraphKit.Test;

public sealed class InheritedListHistoryTests
{
    [Fact]
    public void 子で移動した要素は親の削除を取り消してやり直しても表示行と値を保持する()
    {
        // Arrange（準備）
        var document = new Document();
        using var parent = new GeneratedHoge(null, document.InheritanceContext);
        using var child = new GeneratedHoge(parent, document.InheritanceContext);
        using var first = new GeneratedChild { Score = 11, Name = "親の名前" };
        using var second = new GeneratedChild { Score = 22, Name = "別の要素" };
        parent.Children.Add(first);
        parent.Children.Add(second);
        var firstId = parent.Children.GetElementId(0);
        var secondId = parent.Children.GetElementId(1);
        using var inspection = new PropertyInspection(child);
        var list = Assert.Single(inspection.Lists);
        var score = inspection.Rows.Single(row => row.Name == "Children[0].Score");
        var name = inspection.Rows.Single(row => row.Name == "Children[0].Name");
        score.SetValue(99);
        list.Move(firstId, 1);

        // Act（実行）
        var undoCount = document.InheritanceContext.UndoCount;
        parent.Children.RemoveAt(0);
        var afterDelete = Observe();
        var undone = document.Undo();
        var afterUndo = Observe();
        var redone = document.Redo();
        var afterRedo = Observe();

        // Assert（検証）
        Assert.True(undone);
        Assert.True(redone);
        AssertState(afterDelete, [secondId], undoCount + 1);
        AssertState(afterUndo, [firstId, secondId], undoCount);
        AssertState(afterRedo, [secondId], undoCount + 1);

        ListState Observe() => new(
            Enumerable.Range(0, parent.Children.Count).Select(parent.Children.GetElementId).ToArray(),
            list.Items.Select(item => item.Id).ToArray(),
            list.HasStructureOverride, score.Value, name.Value, score.HasOverride, name.HasOverride,
            ReferenceEquals(score, inspection.Rows.Single(row => row.Name == "Children[1].Score")) &&
            ReferenceEquals(name, inspection.Rows.Single(row => row.Name == "Children[1].Name")),
            document.InheritanceContext.UndoCount);

        void AssertState(ListState state, Guid[] expectedParentIds, int expectedHistoryCount)
        {
            Assert.Equal(expectedParentIds, state.ParentIds);
            Assert.Equal(new[] { secondId, firstId }, state.ChildIds);
            Assert.True(state.StructureOverride);
            Assert.Equal(99, state.Score);
            Assert.Equal("親の名前", state.Name);
            Assert.True(state.ScoreOverride);
            Assert.False(state.NameOverride);
            Assert.True(state.SameRows);
            Assert.Equal(expectedHistoryCount, state.HistoryCount);
        }
    }

    [Fact]
    public void 構造の上書き解除を取り消してやり直しても値の上書きは同じ要素に残る()
    {
        // Arrange（準備）
        var document = new Document();
        using var parent = new GeneratedHoge(null, document.InheritanceContext);
        using var child = new GeneratedHoge(parent, document.InheritanceContext);
        using var template = new GeneratedChild();
        parent.Children.Add(template);
        parent.Children.Add(template);
        var firstId = parent.Children.GetElementId(0);
        var secondId = parent.Children.GetElementId(1);
        using var inspection = new PropertyInspection(child);
        var list = Assert.Single(inspection.Lists);
        var row = inspection.Rows.Single(item => item.Name == "Children[0].Score");
        row.SetValue(99);
        list.Move(firstId, 1);
        parent.Children.Add(template);
        var addedId = parent.Children.GetElementId(2);

        // Act（実行）
        list.ClearStructureOverride();
        var afterClear = Observe();
        var undone = document.Undo();
        var afterUndo = Observe();
        var redone = document.Redo();
        var afterRedo = Observe();

        // Assert（検証）
        Assert.True(undone);
        Assert.True(redone);
        Assert.Equal(new[] { firstId, secondId, addedId }, afterClear.Ids);
        Assert.Equal((false, "Children[0].Score", 99, true), afterClear.Row);
        Assert.Equal(new[] { secondId, firstId }, afterUndo.Ids);
        Assert.Equal((true, "Children[1].Score", 99, true), afterUndo.Row);
        Assert.Equal(afterClear.Ids, afterRedo.Ids);
        Assert.Equal(afterClear.Row, afterRedo.Row);
        Assert.Same(row, inspection.Rows.Single(item => item.Name == "Children[0].Score"));
        Assert.Equal(10, parent.Children[0].Score);

        (Guid[] Ids, (bool StructureOverride, string Name, int Score, bool ValueOverride) Row) Observe() =>
            (list.Items.Select(item => item.Id).ToArray(),
                (list.HasStructureOverride, row.Name, (int)row.Value!, row.HasOverride));
    }

    private sealed record ListState(
        Guid[] ParentIds, Guid[] ChildIds, bool StructureOverride,
        object? Score, object? Name, bool ScoreOverride, bool NameOverride,
        bool SameRows, int HistoryCount);
}
