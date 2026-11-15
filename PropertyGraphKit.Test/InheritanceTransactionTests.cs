namespace PropertyGraphKit.Test;

using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class InheritanceTransactionTests
{
    [Fact]
    public void 親子にまたがる編集を一度で取り消して元の順序でやり直せる()
    {
        // Arrange（準備）
        var context = new InheritanceContext();
        using var parent = new GeneratedHoge(null, context);
        using var child = new GeneratedHoge(parent, context);
        using var item = new GeneratedChild { Score = 1 };

        // Act（実行）
        context.RunTransaction(() =>
        {
            parent.A = 20;
            child.A = 30;
            parent.Children.Add(item);
            child.Children[0].Score = 50;
        });
        var undoCount = context.UndoCount;
        var undone = context.Undo();
        var valuesAfterUndo = (parent.A, child.A, child.Children.Count);
        var redone = context.Redo();

        // Assert（検証）
        Assert.Equal(1, undoCount);
        Assert.True(undone);
        Assert.Equal((3, 3, 0), valuesAfterUndo);
        Assert.True(redone);
        Assert.Equal(20, parent.A);
        Assert.Equal(30, child.A);
        Assert.Equal(50, child.Children[0].Score);
    }

    [Fact]
    public void 途中で失敗した編集は元に戻り既存のやり直し履歴も残る()
    {
        // Arrange（準備）
        var context = new InheritanceContext();
        using var parent = new GeneratedHoge(null, context) { A = 7 };
        using var child = new GeneratedHoge(parent, context) { A = 12 };
        using var item = new GeneratedChild();
        context.Undo();

        // Act（実行）
        var failure = Record.Exception(() => context.RunTransaction(() =>
        {
            parent.A = 40;
            child.Children.Add(item);
            child.Set("不正な型", nameof(GeneratedHoge.A));
        }));

        // Assert（検証）
        Assert.IsType<ArgumentException>(failure);
        Assert.Equal(7, parent.A);
        Assert.Equal(7, child.A);
        Assert.Empty(child.Children);
        Assert.False(child.Children.HasStructureOverride);
        Assert.Equal(1, context.UndoCount);
        Assert.True(context.CanRedo);
    }

    [Fact]
    public void 編集のないトランザクションでは履歴が変化しない()
    {
        // Arrange（準備）
        var context = new InheritanceContext();
        using var model = new GeneratedHoge(null, context) { A = 7 };
        context.Undo();

        // Act（実行）
        context.RunTransaction(() => _ = model.A);

        // Assert（検証）
        Assert.Equal(0, context.UndoCount);
        Assert.True(context.CanRedo);
    }

    [Fact]
    public void トランザクション中は取り消しとやり直しと入れ子のトランザクションを拒否する()
    {
        // Arrange（準備）
        var context = new InheritanceContext();
        using var model = new GeneratedHoge(null, context) { A = 7, B = "上書き" };
        context.Undo();

        // Act（実行）
        (bool CanUndo, bool CanRedo, Exception? Undo, Exception? Redo, Exception? Nested) observed = default;
        context.RunTransaction(() => observed = (context.CanUndo, context.CanRedo,
            Record.Exception(() => { context.Undo(); }),
            Record.Exception(() => { context.Redo(); }),
            Record.Exception(() => context.RunTransaction(() => { }))));

        // Assert（検証）
        Assert.False(observed.CanUndo);
        Assert.False(observed.CanRedo);
        Assert.IsType<InvalidOperationException>(observed.Undo);
        Assert.IsType<InvalidOperationException>(observed.Redo);
        Assert.IsType<InvalidOperationException>(observed.Nested);
        Assert.True(context.CanUndo);
        Assert.True(context.CanRedo);
    }
}
