using PropertyGraphKit.Core.PropertyData;

namespace PropertyGraphKit.Core;

public sealed class Document
{
    private readonly Dictionary<NodeId, PropertyDataBase> _nodes = new();
    private readonly Stack<EditorCommand> _undo = new();
    private readonly Stack<EditorCommand> _redo = new();

    public Document(IReadOnlyList<IValueSource>? sources = null)
    {
        SourcesInPriorityOrder = sources ?? Array.Empty<IValueSource>();
    }

    public IReadOnlyList<IValueSource> SourcesInPriorityOrder { get; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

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
        command.Do(this);
        _undo.Push(command);
        _redo.Clear();
    }

    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        var command = _undo.Pop();
        command.Undo(this);
        _redo.Push(command);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        var command = _redo.Pop();
        command.Do(this);
        _undo.Push(command);
        return true;
    }
}
