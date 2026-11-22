using PropertyGraphKit.Core.PropertyData;

namespace PropertyGraphKit.Core;

public sealed class SetScalarOverrideCommand : EditorCommand
{
    private readonly object? _value;

    private bool _oldHasOverride;
    private object? _oldValue;

    public SetScalarOverrideCommand(NodeId id, object? value) : base(id)
    {
        _value = value;
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(TargetId);
        _oldHasOverride = node.IsOverrideSelf;
        _oldValue = node.LocalValue;

        node.SetLocalValue(_value);
        node.SetOverrideSelf(true);
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(TargetId);
        node.SetOverrideSelf(_oldHasOverride);
        node.SetLocalValue(_oldValue);
    }
}

public sealed class ClearScalarOverrideCommand : EditorCommand
{
    private bool _oldHasOverride;
    private object? _oldValue;

    public ClearScalarOverrideCommand(NodeId id) : base(id)
    {
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(TargetId);
        _oldHasOverride = node.IsOverrideSelf;
        _oldValue = node.LocalValue;

        node.SetOverrideSelf(false);
        node.SetLocalValue(null);
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataScalar)document.GetNode(TargetId);
        node.SetOverrideSelf(_oldHasOverride);
        node.SetLocalValue(_oldValue);
    }
}

public sealed class SetArrayStructureOverrideCommand : EditorCommand
{
    private readonly bool _enabled;

    private bool _oldEnabled;
    private List<PropertyDataBase>? _oldLocal;

    public SetArrayStructureOverrideCommand(NodeId id, bool enabled) : base(id)
    {
        _enabled = enabled;
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _oldEnabled = node.IsOverrideSelf;
        _oldLocal = node.LocalElements.ToList();

        node.SetOverrideSelf(_enabled);
        if (!_enabled)
        {
            node.ClearLocalElements();
        }
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        node.SetOverrideSelf(_oldEnabled);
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

/// <summary>構造編集の前の状態と、初回の書き込みで作ったソース要素を保持する。</summary>
internal sealed class ArrayEditSnapshot
{
    private bool _wasOverridden;
    private PropertyDataBase[] _previous = [];
    private PropertyDataScalar[]? _inherited;

    internal void Prepare(
        Document document, PropertyDataArray node, int? index = null, bool allowAppend = false)
    {
        _wasOverridden = node.IsOverrideSelf;
        _previous = node.LocalElements.ToArray();
        if (_wasOverridden)
        {
            ValidateIndex(index, allowAppend, node.LocalCount);
        }
        else
        {
            // Redo でも初回と同じノードを使用し、後続の値編集が参照する ID を維持する。
            _inherited ??= ReadSource(document, node, index, allowAppend);
            Install(node, _inherited, true);
        }
    }

    private static void ValidateIndex(int? index, bool allowAppend, int count)
    {
        if (index is int position && (position < 0 || position > count || (position == count && !allowAppend)))
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    private static PropertyDataScalar[] ReadSource(Document document, PropertyDataArray node, int? index, bool allowAppend)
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

        ValidateIndex(index, allowAppend, sourceValues.Count);
        // すべての変換を先に済ませ、変換失敗時には配列と登録済みノードを変更しない。
        var elements = sourceValues.Select(CreateScalarNode).ToArray();
        foreach (var element in elements)
            document.Register(element);
        return elements;
    }

    internal void Restore(PropertyDataArray node) => Install(node, _previous, _wasOverridden);

    private static void Install(PropertyDataArray node, IEnumerable<PropertyDataBase> items, bool overridden)
    {
        node.ClearLocalElements();
        foreach (var item in items)
            node.AddLocalElement(item);
        node.SetOverrideSelf(overridden);
    }

    private static PropertyDataScalar CreateScalarNode(object? value)
    {
        PropertyDataScalar node = value switch
        {
            bool => new PropertyDataBoolean(NodeId.New()),
            string => new PropertyDataString(NodeId.New()),
            _ => new PropertyDataNumber(NodeId.New())
        };

        node.SetOverrideSelf(true);
        node.SetLocalValue(value);
        return node;
    }
}

public sealed class AddArrayElementCommand : EditorCommand
{
    private readonly PropertyDataBase _item;

    private readonly ArrayEditSnapshot _snapshot = new();

    public AddArrayElementCommand(NodeId id, PropertyDataBase item) : base(id)
    {
        _item = item;
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Prepare(document, node);
        node.AddLocalElement(_item);
        document.Register(_item);
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Restore(node);
    }
}

public sealed class InsertArrayElementCommand : EditorCommand
{
    private readonly int _index;
    private readonly PropertyDataBase _item;

    private readonly ArrayEditSnapshot _snapshot = new();

    public InsertArrayElementCommand(NodeId id, int index, PropertyDataBase item) : base(id)
    {
        _index = index;
        _item = item;
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Prepare(document, node, _index, allowAppend: true);
        node.InsertLocalElement(_index, _item);
        document.Register(_item);
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Restore(node);
    }
}

public sealed class ReplaceArrayAtCommand : EditorCommand
{
    private readonly int _index;
    private readonly PropertyDataBase _newValue;

    private readonly ArrayEditSnapshot _snapshot = new();

    public ReplaceArrayAtCommand(NodeId id, int index, PropertyDataBase newValue) : base(id)
    {
        _index = index;
        _newValue = newValue;
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Prepare(document, node, _index);
        node.RemoveLocalAt(_index);
        node.InsertLocalElement(_index, _newValue);
        document.Register(_newValue);
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Restore(node);
    }
}

public sealed class ClearArrayCommand : EditorCommand
{
    private readonly ArrayEditSnapshot _snapshot = new();

    public ClearArrayCommand(NodeId id) : base(id)
    {
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Prepare(document, node);
        node.ClearLocalElements();
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Restore(node);
    }
}

public sealed class RemoveArrayAtCommand : EditorCommand
{
    private readonly int _index;

    private readonly ArrayEditSnapshot _snapshot = new();

    public RemoveArrayAtCommand(NodeId id, int index) : base(id)
    {
        _index = index;
    }

    internal override void Do(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Prepare(document, node, _index);
        node.RemoveLocalAt(_index);
    }

    internal override void Undo(Document document)
    {
        var node = (PropertyDataArray)document.GetNode(TargetId);
        _snapshot.Restore(node);
    }
}
