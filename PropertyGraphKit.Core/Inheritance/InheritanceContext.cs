namespace PropertyGraphKit.Core.Inheritance;

/// <summary>複数の継承オブジェクトで共有できる編集履歴。単一スレッドから利用する。</summary>
public sealed class InheritanceContext
{
    private sealed record Edit(Action Undo, Action Redo);
    private readonly Stack<Edit> _undo = new();
    private readonly Stack<Edit> _redo = new();
    private bool _applying;
    public bool CanUndo => _undo.Count != 0;
    public bool CanRedo => _redo.Count != 0;
    public int UndoCount => _undo.Count;

    internal void Apply(Action undo, Action redo)
    {
        if (_applying) throw new InvalidOperationException("変更通知中に再入編集することはできません。");
        _applying = true;
        try { redo(); _undo.Push(new(undo, redo)); _redo.Clear(); }
        finally { _applying = false; }
    }

    public bool Undo() => Replay(_undo, _redo, true);
    public bool Redo() => Replay(_redo, _undo, false);

    private bool Replay(Stack<Edit> from, Stack<Edit> to, bool undo)
    {
        if (_applying) throw new InvalidOperationException("変更通知中に履歴を操作することはできません。");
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
}
