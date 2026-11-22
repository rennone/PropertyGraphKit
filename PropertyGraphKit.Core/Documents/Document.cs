using PropertyGraphKit.Core.Inheritance;
using PropertyGraphKit.Core.PropertyData;

namespace PropertyGraphKit.Core;

public sealed class Document
{
    private readonly Dictionary<NodeId, PropertyDataBase> _nodes = new();
    private readonly EditHistory _history = new();

    public Document(IReadOnlyList<IValueSource>? sources = null)
    {
        SourcesInPriorityOrder = sources ?? Array.Empty<IValueSource>();
        InheritanceContext = new InheritanceContext(_history);
    }

    public IReadOnlyList<IValueSource> SourcesInPriorityOrder { get; }

    /// <summary>このドキュメントのハンドルと編集履歴を共有する継承コンテキスト。</summary>
    public InheritanceContext InheritanceContext { get; }

    /// <summary>ハンドルの操作、取り消し、やり直しで値または構造を変更したノードを通知する。</summary>
    public event Action<NodeId>? NodeChanged;

    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;

    public void Register(PropertyDataBase node)
    {
        _nodes[node.Id] = node;
        switch (node)
        {
            case PropertyDataStruct structNode:
                foreach (var child in structNode.Fields.Values)
                {
                    Register(child);
                }

                break;
            case PropertyDataArray arrayNode:
                foreach (var child in arrayNode.LocalElements)
                {
                    Register(child);
                }

                break;
        }
    }

    public PropertyDataBase GetNode(NodeId id) => _nodes[id];

    public void Apply(EditorCommand command)
    {
        _history.Apply(
            () => { command.Undo(this); NodeChanged?.Invoke(command.TargetId); },
            () => { command.Do(this); NodeChanged?.Invoke(command.TargetId); });
    }

    public bool Undo() => _history.Undo();
    public bool Redo() => _history.Redo();
}
