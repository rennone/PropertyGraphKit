namespace PropertyGraphKit.Core.Inheritance;

/// <summary>複数の継承オブジェクトで共有できる編集履歴。単一スレッドから利用する。</summary>
public sealed class InheritanceContext
{
    private readonly EditHistory _history;

    /// <summary>独立した編集履歴を持つコンテキストを作成する。</summary>
    public InheritanceContext() : this(new EditHistory()) { }

    internal InheritanceContext(EditHistory history)
    {
        _history = history;
        _history.Changed += () => HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>編集の記録、Undo/Redo、編集を伴うトランザクションの完了後に発生する。</summary>
    /// <remarks>イベントハンドラーは例外を投げず、再入編集を行わないこと。</remarks>
    public event EventHandler? HistoryChanged;

    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;
    public int UndoCount => _history.UndoCount;

    internal void Apply(Action undo, Action redo) => _history.Apply(undo, redo);

    /// <summary>同じ履歴を共有する同期編集を一操作にまとめる。処理が失敗したら適用済みの編集を取り消す。</summary>
    /// <remarks>変更通知は編集ごとに発生する。通知ハンドラーは例外を投げず、再入編集を行わないこと。</remarks>
    public void RunTransaction(Action edit) => _history.RunTransaction(edit);

    public bool Undo() => _history.Undo();
    public bool Redo() => _history.Redo();
}
