namespace PropertyGraphKit.Core.Inheritance;

/// <summary>複数の継承オブジェクトで共有できる編集履歴。単一スレッドから利用する。</summary>
public sealed class InheritanceContext
{
    private sealed record Edit(Action Undo, Action Redo);
    private readonly Stack<Edit> _undo = new();
    private readonly Stack<Edit> _redo = new();
    private bool _applying;
    private List<Edit>? _transaction;
    public bool CanUndo => !_applying && _transaction is null && _undo.Count != 0;
    public bool CanRedo => !_applying && _transaction is null && _redo.Count != 0;
    public int UndoCount => _undo.Count;

    internal void Apply(Action undo, Action redo)
    {
        if (_applying) throw new InvalidOperationException("変更通知中に再入編集することはできません。");
        _applying = true;
        try
        {
            redo();
            var edit = new Edit(undo, redo);
            if (_transaction is { } transaction)
                transaction.Add(edit);
            else
                Record(edit);
        }
        finally { _applying = false; }
    }

    /// <summary>同じコンテキストの同期編集を履歴の一操作にまとめる。処理が失敗したら適用済みの編集を取り消す。</summary>
    /// <remarks>変更通知は編集ごとに発生する。通知ハンドラーは例外を投げず、再入編集を行わないこと。</remarks>
    public void RunTransaction(Action edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        EnsureHistoryAvailable();

        var edits = new List<Edit>();
        _transaction = edits;
        try
        {
            edit();
            if (edits.Count > 0)
                Record(new Edit(() => UndoAll(edits), () =>
                {
                    foreach (var applied in edits)
                        applied.Redo();
                }));
        }
        catch
        {
            _applying = true;
            try { UndoAll(edits); }
            finally { _applying = false; }
            throw;
        }
        finally { _transaction = null; }
    }

    private void Record(Edit edit)
    {
        _undo.Push(edit);
        _redo.Clear();
    }

    private static void UndoAll(List<Edit> edits)
    {
        for (var i = edits.Count - 1; i >= 0; i--)
            edits[i].Undo();
    }

    public bool Undo() => Replay(_undo, _redo, true);
    public bool Redo() => Replay(_redo, _undo, false);

    private bool Replay(Stack<Edit> from, Stack<Edit> to, bool undo)
    {
        EnsureHistoryAvailable();
        if (!from.TryPeek(out var edit)) return false;
        _applying = true;
        try
        {
            if (undo) edit.Undo(); else edit.Redo();
            from.Pop(); to.Push(edit);
            return true;
        }
        finally { _applying = false; }
    }

    private void EnsureHistoryAvailable()
    {
        if (_applying || _transaction is not null)
            throw new InvalidOperationException("編集トランザクションまたは変更通知の処理中に履歴を操作することはできません。");
    }
}
