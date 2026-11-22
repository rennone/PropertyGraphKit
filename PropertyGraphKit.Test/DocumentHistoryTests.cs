namespace PropertyGraphKit.Test;

using PropertyGraphKit.Core;
using PropertyGraphKit.Core.PropertyData;
using Xunit;

public sealed class DocumentHistoryTests
{
    [Fact]
    public void 型付きモデルとハンドルの編集を同じ履歴から操作順に取り消してやり直せる()
    {
        // Arrange（準備）
        var document = new Document();
        using var model = new GeneratedHoge(null, document.InheritanceContext);
        var handle = CreateScalarHandle(document);
        model.A = 20;
        handle.SetOverrideValue(30d);

        // Act（実行）
        var undoCount = document.InheritanceContext.UndoCount;
        var undoneHandle = document.Undo();
        var valuesAfterFirstUndo = (model.A, handle.GetEffective());
        var undoneModel = document.InheritanceContext.Undo();
        var valuesAfterSecondUndo = (model.A, handle.GetEffective());
        var canUndo = document.CanUndo;
        var redoneModel = document.Redo();
        var valuesAfterFirstRedo = (model.A, handle.GetEffective());
        var redoneHandle = document.InheritanceContext.Redo();

        // Assert（検証）
        Assert.Equal(2, undoCount);
        Assert.True(undoneHandle);
        Assert.Equal((20, (object?)null), valuesAfterFirstUndo);
        Assert.True(undoneModel);
        Assert.Equal((3, (object?)null), valuesAfterSecondUndo);
        Assert.False(canUndo);
        Assert.True(redoneModel);
        Assert.Equal((20, (object?)null), valuesAfterFirstRedo);
        Assert.True(redoneHandle);
        Assert.Equal((20, (object?)30d), (model.A, handle.GetEffective()));
        Assert.False(document.CanRedo);
    }

    [Fact]
    public void 型付きモデルとハンドルのトランザクションを一度で取り消してやり直せる()
    {
        // Arrange（準備）
        var document = new Document();
        using var model = new GeneratedHoge(null, document.InheritanceContext);
        using var item = new GeneratedChild { Score = 5 };
        var handle = CreateScalarHandle(document);

        // Act（実行）
        document.InheritanceContext.RunTransaction(() =>
        {
            model.A = 20;
            model.Children.Add(item);
            handle.SetOverrideValue(30d);
        });
        var undoCount = document.InheritanceContext.UndoCount;
        var undone = document.Undo();
        var valuesAfterUndo = (model.A, model.Children.Count, handle.GetEffective());
        var canUndo = document.CanUndo;
        var redone = document.Redo();

        // Assert（検証）
        Assert.Equal(1, undoCount);
        Assert.True(undone);
        Assert.Equal((3, 0, (object?)null), valuesAfterUndo);
        Assert.False(canUndo);
        Assert.True(redone);
        Assert.Equal((20, (object?)30d), (model.A, handle.GetEffective()));
        Assert.Equal(5, Assert.Single(model.Children).Score);
    }

    [Fact]
    public void 共通のトランザクションが失敗すると両方の値と既存のやり直し履歴が元に戻る()
    {
        // Arrange（準備）
        var document = new Document();
        using var model = new GeneratedHoge(null, document.InheritanceContext) { A = 7 };
        var handle = CreateScalarHandle(document);
        handle.SetOverrideValue(9d);
        document.Undo();

        // Act（実行）
        var failure = Record.Exception(() => document.InheritanceContext.RunTransaction(() =>
        {
            model.A = 40;
            handle.SetOverrideValue(50d);
            model.Set("不正な型", nameof(GeneratedHoge.A));
        }));
        var valuesAfterFailure = (model.A, handle.GetEffective());
        var undoCount = document.InheritanceContext.UndoCount;
        var redone = document.Redo();

        // Assert（検証）
        Assert.IsType<ArgumentException>(failure);
        Assert.Equal((7, (object?)null), valuesAfterFailure);
        Assert.Equal(1, undoCount);
        Assert.True(redone);
        Assert.Equal((7, (object?)9d), (model.A, handle.GetEffective()));
    }

    [Fact]
    public void 共通のトランザクション中はドキュメントからの取り消しとやり直しを拒否する()
    {
        // Arrange（準備）
        var document = new Document();
        using var model = new GeneratedHoge(null, document.InheritanceContext) { A = 7, B = "上書き" };
        document.Undo();

        // Act（実行）
        (bool CanUndo, bool CanRedo, Exception? Undo, Exception? Redo) observed = default;
        document.InheritanceContext.RunTransaction(() => observed = (document.CanUndo, document.CanRedo,
            Record.Exception(() => { document.Undo(); }),
            Record.Exception(() => { document.Redo(); })));

        // Assert（検証）
        Assert.False(observed.CanUndo);
        Assert.False(observed.CanRedo);
        Assert.IsType<InvalidOperationException>(observed.Undo);
        Assert.IsType<InvalidOperationException>(observed.Redo);
        Assert.True(document.CanUndo);
        Assert.True(document.CanRedo);
    }

    [Fact]
    public void 共通履歴の通知からトランザクションと履歴再生の完了後の状態を取得できる()
    {
        // Arrange（準備）
        var document = new Document();
        var context = document.InheritanceContext;
        using var model = new GeneratedHoge(null, context);
        var handle = CreateScalarHandle(document);
        var observed = new List<(bool CanUndo, bool CanRedo, int Value, object? HandleValue)>();
        context.HistoryChanged += (_, _) => observed.Add((document.CanUndo, document.CanRedo, model.A, handle.GetEffective()));

        // Act（実行）
        context.RunTransaction(() =>
        {
            model.A = 20;
            handle.SetOverrideValue(30d);
        });
        document.Undo();
        var failure = Record.Exception(() => context.RunTransaction(() =>
        {
            handle.SetOverrideValue(40d);
            model.Set("不正な型", nameof(GeneratedHoge.A));
        }));
        document.Redo();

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

    private static IScalarHandle CreateScalarHandle(Document document)
    {
        var root = new PropertyDataStruct(NodeId.New());
        var scalar = new PropertyDataNumber(NodeId.New());
        root.AddField("Value", scalar);
        document.Register(root);
        var context = new EditContext { Document = document, Root = root };
        return (IScalarHandle)new EditHandleFactory().Create(scalar, context);
    }
}
