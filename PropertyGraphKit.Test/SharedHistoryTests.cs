namespace PropertyGraphKit.Test;

using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class SharedHistoryTests
{
    [Fact]
    public void 型付きモデルと検査行の編集を同じ履歴から操作順に取り消してやり直せる()
    {
        // Arrange（準備）
        var history = new InheritanceContext();
        using var model = new GeneratedHoge(null, history);
        using var other = CreateModel(history);
        using var inspection = new PropertyInspection(other);
        var row = inspection.Rows.Single();
        model.A = 20;
        row.SetValue(30d);

        // Act（実行）
        var undoCount = history.UndoCount;
        var undoneRow = history.Undo();
        var valuesAfterFirstUndo = (model.A, row.Value);
        var undoneModel = history.Undo();
        var valuesAfterSecondUndo = (model.A, row.Value);
        var canUndo = history.CanUndo;
        var redoneModel = history.Redo();
        var valuesAfterFirstRedo = (model.A, row.Value);
        var redoneRow = history.Redo();

        // Assert（検証）
        Assert.Equal(2, undoCount);
        Assert.True(undoneRow);
        Assert.Equal((20, (object?)null), valuesAfterFirstUndo);
        Assert.True(undoneModel);
        Assert.Equal((3, (object?)null), valuesAfterSecondUndo);
        Assert.False(canUndo);
        Assert.True(redoneModel);
        Assert.Equal((20, (object?)null), valuesAfterFirstRedo);
        Assert.True(redoneRow);
        Assert.Equal((20, (object?)30d), (model.A, row.Value));
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void 型付きモデルと検査行のトランザクションを一度で取り消してやり直せる()
    {
        // Arrange（準備）
        var history = new InheritanceContext();
        using var model = new GeneratedHoge(null, history);
        using var item = new GeneratedChild { Score = 5 };
        using var other = CreateModel(history);
        using var inspection = new PropertyInspection(other);
        var row = inspection.Rows.Single();

        // Act（実行）
        history.RunTransaction(() =>
        {
            model.A = 20;
            model.Children.Add(item);
            row.SetValue(30d);
        });
        var undoCount = history.UndoCount;
        var undone = history.Undo();
        var valuesAfterUndo = (model.A, model.Children.Count, row.Value);
        var canUndo = history.CanUndo;
        var redone = history.Redo();

        // Assert（検証）
        Assert.Equal(1, undoCount);
        Assert.True(undone);
        Assert.Equal((3, 0, (object?)null), valuesAfterUndo);
        Assert.False(canUndo);
        Assert.True(redone);
        Assert.Equal((20, (object?)30d), (model.A, row.Value));
        Assert.Equal(5, Assert.Single(model.Children).Score);
    }

    [Fact]
    public void 共通のトランザクションが失敗すると両方の値と既存のやり直し履歴が元に戻る()
    {
        // Arrange（準備）
        var history = new InheritanceContext();
        using var model = new GeneratedHoge(null, history) { A = 7 };
        using var other = CreateModel(history);
        using var inspection = new PropertyInspection(other);
        var row = inspection.Rows.Single();
        row.SetValue(9d);
        history.Undo();

        // Act（実行）
        var failure = Record.Exception(() => history.RunTransaction(() =>
        {
            model.A = 40;
            row.SetValue(50d);
            model.Set("不正な型", nameof(GeneratedHoge.A));
        }));
        var valuesAfterFailure = (model.A, row.Value);
        var undoCount = history.UndoCount;
        var redone = history.Redo();

        // Assert（検証）
        Assert.IsType<ArgumentException>(failure);
        Assert.Equal((7, (object?)null), valuesAfterFailure);
        Assert.Equal(1, undoCount);
        Assert.True(redone);
        Assert.Equal((7, (object?)9d), (model.A, row.Value));
    }

    [Fact]
    public void 共通のトランザクション中は共有履歴からの取り消しとやり直しを拒否する()
    {
        // Arrange（準備）
        var history = new InheritanceContext();
        using var model = new GeneratedHoge(null, history) { A = 7, B = "上書き" };
        history.Undo();

        // Act（実行）
        (bool CanUndo, bool CanRedo, Exception? Undo, Exception? Redo) observed = default;
        history.RunTransaction(() => observed = (history.CanUndo, history.CanRedo,
            Record.Exception(() => { history.Undo(); }),
            Record.Exception(() => { history.Redo(); })));

        // Assert（検証）
        Assert.False(observed.CanUndo);
        Assert.False(observed.CanRedo);
        Assert.IsType<InvalidOperationException>(observed.Undo);
        Assert.IsType<InvalidOperationException>(observed.Redo);
        Assert.True(history.CanUndo);
        Assert.True(history.CanRedo);
    }

    [Fact]
    public void 共通履歴の通知からトランザクションと履歴再生の完了後の状態を取得できる()
    {
        // Arrange（準備）
        var history = new InheritanceContext();
        using var model = new GeneratedHoge(null, history);
        using var other = CreateModel(history);
        using var inspection = new PropertyInspection(other);
        var row = inspection.Rows.Single();
        var observed = new List<(bool CanUndo, bool CanRedo, int Value, object? RowValue)>();
        history.HistoryChanged += (_, _) => observed.Add((history.CanUndo, history.CanRedo, model.A, row.Value));

        // Act（実行）
        history.RunTransaction(() =>
        {
            model.A = 20;
            row.SetValue(30d);
        });
        history.Undo();
        var failure = Record.Exception(() => history.RunTransaction(() =>
        {
            row.SetValue(40d);
            model.Set("不正な型", nameof(GeneratedHoge.A));
        }));
        history.Redo();

        // Assert（検証）
        Assert.IsType<ArgumentException>(failure);
        Assert.Equal(new (bool, bool, int, object?)[]
        {
            (true, false, 20, 30d),
            (false, true, 3, null),
            (false, true, 3, null),
            (true, false, 20, 30d)
        }, observed);
    }

    private static DynamicInheritableObject CreateModel(InheritanceContext context) =>
        new(new ObjectSchema("sample",
            [new PropertySchema("value", "Value", new ScalarSchema(typeof(double?)))]), context: context);
}
