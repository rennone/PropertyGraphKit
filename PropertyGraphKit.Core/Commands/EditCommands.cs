namespace PropertyGraphKit.Core;

public sealed class SetScalarOverrideCommand : IEditCommand
{
    private readonly NodeId _id;
    private readonly object? _value;

    private bool _oldHasOverride;
    private object? _oldValue;

    public SetScalarOverrideCommand(NodeId id, object? value)
    {
        _id = id;
        _value = value;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(_id);
        _oldHasOverride = node.HasValueOverride;
        _oldValue = node.LocalValue;

        node.HasValueOverride = true;
        node.LocalValue = _value;
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(_id);
        node.HasValueOverride = _oldHasOverride;
        node.LocalValue = _oldValue;
    }
}

public sealed class ClearScalarOverrideCommand : IEditCommand
{
    private readonly NodeId _id;

    private bool _oldHasOverride;
    private object? _oldValue;

    public ClearScalarOverrideCommand(NodeId id)
    {
        _id = id;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(_id);
        _oldHasOverride = node.HasValueOverride;
        _oldValue = node.LocalValue;

        node.HasValueOverride = false;
        node.LocalValue = null;
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(_id);
        node.HasValueOverride = _oldHasOverride;
        node.LocalValue = _oldValue;
    }
}

public sealed class SetArrayStructureOverrideCommand : IEditCommand
{
    private readonly NodeId _id;
    private readonly bool _enabled;

    private bool _oldEnabled;
    private List<PropertyDataBase>? _oldLocal;

    public SetArrayStructureOverrideCommand(NodeId id, bool enabled)
    {
        _id = id;
        _enabled = enabled;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        _oldEnabled = node.HasStructureOverride;
        _oldLocal = node.LocalElements.ToList();

        node.HasStructureOverride = _enabled;
        if (!_enabled)
        {
            node.ClearLocalElements();
        }
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        node.HasStructureOverride = _oldEnabled;
        node.ClearLocalElements();
        if (_oldLocal is not null)
        {
            foreach (var item in _oldLocal)
            {
                node.AddLocalElement(item);
            }
        }
    }
}

public sealed class AddArrayElementCommand : IEditCommand
{
    private readonly NodeId _id;
    private readonly PropertyDataBase _item;

    private bool _oldEnabled;
    private List<PropertyDataBase>? _oldLocal;

    public AddArrayElementCommand(NodeId id, PropertyDataBase item)
    {
        _id = id;
        _item = item;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        (_oldEnabled, _oldLocal) = MaterializeIfNeeded(document, node);
        node.AddLocalElement(_item);
        document.Register(_item);
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        RestoreSnapshot(node, _oldEnabled, _oldLocal);
    }

    internal static (bool oldEnabled, List<PropertyDataBase>? oldLocal) MaterializeIfNeeded(Document document, PropertyDataArray node)
    {
        var oldEnabled = node.HasStructureOverride;
        var oldLocal = node.LocalElements.ToList();
        if (!node.HasStructureOverride)
        {
            MaterializeFromSource(document, node);
        }

        return (oldEnabled, oldLocal);
    }

    internal static void MaterializeFromSource(Document document, PropertyDataArray node)
    {
        var path = node.GetPathFromRoot();
        IReadOnlyList<object?> sourceValues = Array.Empty<object?>();
        foreach (var source in document.SourcesInPriorityOrder)
        {
            if (source.TryGetArray(path, out var values))
            {
                sourceValues = values;
                break;
            }
        }

        node.ClearLocalElements();
        foreach (var value in sourceValues)
        {
            node.AddLocalElement(CreateScalarNode(value));
        }

        node.HasStructureOverride = true;
    }

    internal static void RestoreSnapshot(PropertyDataArray node, bool oldEnabled, List<PropertyDataBase>? oldLocal)
    {
        node.HasStructureOverride = oldEnabled;
        node.ClearLocalElements();
        if (oldLocal is not null)
        {
            foreach (var item in oldLocal)
            {
                node.AddLocalElement(item);
            }
        }
    }

    internal static PropertyDataScalar CreateScalarNode(object? value)
    {
        PropertyDataScalar node = value switch
        {
            bool => new PropertyDataBoolean(NodeId.New()),
            string => new PropertyDataString(NodeId.New()),
            _ => new PropertyDataNumber(NodeId.New())
        };

        node.HasValueOverride = true;
        node.LocalValue = value;
        return node;
    }
}

public sealed class InsertArrayElementCommand : IEditCommand
{
    private readonly NodeId _id;
    private readonly int _index;
    private readonly PropertyDataBase _item;

    private bool _oldEnabled;
    private List<PropertyDataBase>? _oldLocal;

    public InsertArrayElementCommand(NodeId id, int index, PropertyDataBase item)
    {
        _id = id;
        _index = index;
        _item = item;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        (_oldEnabled, _oldLocal) = AddArrayElementCommand.MaterializeIfNeeded(document, node);
        node.InsertLocalElement(_index, _item);
        document.Register(_item);
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        AddArrayElementCommand.RestoreSnapshot(node, _oldEnabled, _oldLocal);
    }
}

public sealed class ReplaceArrayAtCommand : IEditCommand
{
    private readonly NodeId _id;
    private readonly int _index;
    private readonly PropertyDataBase _newValue;

    private bool _oldEnabled;
    private List<PropertyDataBase>? _oldLocal;

    public ReplaceArrayAtCommand(NodeId id, int index, PropertyDataBase newValue)
    {
        _id = id;
        _index = index;
        _newValue = newValue;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        (_oldEnabled, _oldLocal) = AddArrayElementCommand.MaterializeIfNeeded(document, node);
        node.RemoveLocalAt(_index);
        node.InsertLocalElement(_index, _newValue);
        document.Register(_newValue);
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        AddArrayElementCommand.RestoreSnapshot(node, _oldEnabled, _oldLocal);
    }
}

public sealed class ClearArrayCommand : IEditCommand
{
    private readonly NodeId _id;

    private bool _oldEnabled;
    private List<PropertyDataBase>? _oldLocal;

    public ClearArrayCommand(NodeId id)
    {
        _id = id;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        (_oldEnabled, _oldLocal) = AddArrayElementCommand.MaterializeIfNeeded(document, node);
        node.ClearLocalElements();
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        AddArrayElementCommand.RestoreSnapshot(node, _oldEnabled, _oldLocal);
    }
}

public sealed class RemoveArrayAtCommand : IEditCommand
{
    private readonly NodeId _id;
    private readonly int _index;

    private bool _oldEnabled;
    private List<PropertyDataBase>? _oldLocal;

    public RemoveArrayAtCommand(NodeId id, int index)
    {
        _id = id;
        _index = index;
    }

    public void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        (_oldEnabled, _oldLocal) = AddArrayElementCommand.MaterializeIfNeeded(document, node);
        node.RemoveLocalAt(_index);
    }

    public void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(_id);
        AddArrayElementCommand.RestoreSnapshot(node, _oldEnabled, _oldLocal);
    }
}
