using PropertyGraphKit.Core.PropertyData;

namespace PropertyGraphKit.Core;

using System.Buffers.Binary;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

public readonly record struct NodeId(Guid Value)
{
    public static NodeId New() => new(Guid.NewGuid());
}

public enum PropertyKind
{
    Scalar,
    Array,
    Struct
}

public enum ScalarKind
{
    Number,
    String,
    Boolean
}

public abstract class EditorCommand
{
    internal NodeId TargetId { get; }

    protected EditorCommand() { }
    private protected EditorCommand(NodeId id) => TargetId = id;
    internal abstract void Do(Document document);
    internal abstract void Undo(Document document);
}

public interface IValueSource
{
    bool TryGetScalar(string path, [NotNullWhen(true)] out object? value);
    bool TryGetArray(string path, [NotNullWhen(true)] out IReadOnlyList<object?>? values);
}

public sealed class DictionaryValueSource : IValueSource
{
    private readonly Dictionary<string, object?> _scalars = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<object?>> _arrays = new(StringComparer.Ordinal);

    public void SetScalar(string path, object? value) => _scalars[path] = value;
    public void SetArray(string path, IReadOnlyList<object?> values) => _arrays[path] = values;

    public bool TryGetScalar(string path, [NotNullWhen(true)] out object? value) => _scalars.TryGetValue(path, out value);
    public bool TryGetArray(string path, [NotNullWhen(true)] out IReadOnlyList<object?>? values) => _arrays.TryGetValue(path, out values);
}

public sealed class EditContext
{
    public required Document Document { get; init; }
    public required PropertyDataBase Root { get; init; }
}

public interface IEditHandle
{
    NodeId Id { get; }
    PropertyKind Kind { get; }
}

internal interface INodeBackedHandle : IEditHandle
{
    PropertyDataBase Node { get; }
}

public interface IScalarHandle : IEditHandle
{
    ScalarKind ScalarKind { get; }
    bool HasOverride { get; }
    object? GetEffective();
    object? GetLocal();
    void SetOverrideValue(object? value);
    void ClearOverride();
}

public interface IStructHandle : IEditHandle
{
    IEnumerable<string> GetFieldNames();
    IEditHandle Field(string name);
}

public interface IArrayHandle : IEditHandle, IList<IEditHandle>
{
    bool HasStructureOverride { get; }
    void ClearStructureOverride();
}

public sealed class EditHandleFactory
{
    public IEditHandle Create(PropertyDataBase node, EditContext context)
        => node.Kind switch
        {
            PropertyKind.Scalar => new ScalarHandle((PropertyDataScalar)node, context),
            PropertyKind.Struct => new StructHandle((PropertyDataStruct)node, context, this),
            PropertyKind.Array => new ArrayHandle((PropertyDataArray)node, context, this),
            _ => throw new ArgumentOutOfRangeException(nameof(node))
        };
}

internal sealed class ScalarHandle : IScalarHandle, INodeBackedHandle
{
    private readonly PropertyDataScalar _node;
    private readonly EditContext _context;

    public ScalarHandle(PropertyDataScalar node, EditContext context)
    {
        _node = node;
        _context = context;
    }

    public NodeId Id => _node.Id;
    public PropertyKind Kind => PropertyKind.Scalar;
    public ScalarKind ScalarKind => _node.ScalarKind;
    public bool HasOverride => _node.IsOverrideSelf;
    public PropertyDataBase Node => _node;

    public object? GetEffective()
    {
        if (_node.IsOverrideSelf)
        {
            return _node.LocalValue;
        }

        var path = _node.GetPathFromRoot();
        foreach (var source in _context.Document.SourcesInPriorityOrder)
        {
            if (source.TryGetScalar(path, out var value))
            {
                return value;
            }
        }

        return null;
    }

    public object? GetLocal() => _node.LocalValue;

    public void SetOverrideValue(object? value) => _context.Document.Apply(new SetScalarOverrideCommand(_node.Id, value));
    public void ClearOverride() => _context.Document.Apply(new ClearScalarOverrideCommand(_node.Id));
}

internal sealed class SourceScalarHandle : IScalarHandle
{
    private readonly ScalarKind _kind;
    private readonly object? _value;

    public SourceScalarHandle(NodeId arrayId, int index, ScalarKind kind, object? value)
    {
        // ソースが要素 ID を持たないため、配列内の位置をハンドルの識別に使う。
        Span<byte> identity = stackalloc byte[16 + sizeof(int)];
        arrayId.Value.TryWriteBytes(identity);
        BinaryPrimitives.WriteInt32LittleEndian(identity[16..], index);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(identity, hash);
        Id = new NodeId(new Guid(hash[..16]));
        _kind = kind;
        _value = value;
    }

    public NodeId Id { get; }
    public PropertyKind Kind => PropertyKind.Scalar;
    public ScalarKind ScalarKind => _kind;
    public bool HasOverride => false;
    public object? GetEffective() => _value;
    public object? GetLocal() => null;

    public void SetOverrideValue(object? value) => throw new NotSupportedException("Source-backed item is read-only.");
    public void ClearOverride() => throw new NotSupportedException("Source-backed item is read-only.");
}

internal sealed class StructHandle : IStructHandle, INodeBackedHandle
{
    private readonly PropertyDataStruct _node;
    private readonly EditContext _context;
    private readonly EditHandleFactory _factory;

    public StructHandle(PropertyDataStruct node, EditContext context, EditHandleFactory factory)
    {
        _node = node;
        _context = context;
        _factory = factory;
    }

    public NodeId Id => _node.Id;
    public PropertyKind Kind => PropertyKind.Struct;
    public PropertyDataBase Node => _node;

    public IEnumerable<string> GetFieldNames() => _node.Fields.Keys;

    public IEditHandle Field(string name)
    {
        if (!_node.TryGetField(name, out var child))
        {
            throw new KeyNotFoundException($"Field '{name}' not found.");
        }

        return _factory.Create(child, _context);
    }
}

internal sealed class ArrayHandle : IArrayHandle, INodeBackedHandle
{
    private readonly PropertyDataArray _node;
    private readonly EditContext _context;
    private readonly EditHandleFactory _factory;

    public ArrayHandle(PropertyDataArray node, EditContext context, EditHandleFactory factory)
    {
        _node = node;
        _context = context;
        _factory = factory;
    }

    public NodeId Id => _node.Id;
    public PropertyKind Kind => PropertyKind.Array;
    public bool HasStructureOverride => _node.IsOverrideSelf;
    public PropertyDataBase Node => _node;

    public int Count => _node.IsOverrideSelf ? _node.LocalCount : GetEffectiveSourceValues().Count;

    public bool IsReadOnly => false;

    public IEditHandle this[int index]
    {
        get
        {
            if (_node.IsOverrideSelf)
            {
                return _factory.Create(_node.LocalAt(index), _context);
            }

            var values = GetEffectiveSourceValues();
            var value = values[index];
            return new SourceScalarHandle(_node.Id, index, GetScalarKind(value), value);
        }
        set
        {
            EnsureNodeBacked(value, out var data);
            _context.Document.Apply(new ReplaceArrayAtCommand(_node.Id, index, data));
        }
    }

    public void Add(IEditHandle item)
    {
        EnsureNodeBacked(item, out var data);
        _context.Document.Apply(new AddArrayElementCommand(_node.Id, data));
    }

    public void Clear() => _context.Document.Apply(new ClearArrayCommand(_node.Id));

    public bool Contains(IEditHandle item) => IndexOf(item) >= 0;

    public void CopyTo(IEditHandle[] array, int arrayIndex)
    {
        for (var i = 0; i < Count; i++)
        {
            array[arrayIndex + i] = this[i];
        }
    }

    public IEnumerator<IEditHandle> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    public int IndexOf(IEditHandle item)
    {
        for (var i = 0; i < Count; i++)
        {
            if (this[i].Id == item.Id)
            {
                return i;
            }
        }

        return -1;
    }

    public void Insert(int index, IEditHandle item)
    {
        EnsureNodeBacked(item, out var data);
        _context.Document.Apply(new InsertArrayElementCommand(_node.Id, index, data));
    }

    public bool Remove(IEditHandle item)
    {
        var index = IndexOf(item);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    public void RemoveAt(int index) => _context.Document.Apply(new RemoveArrayAtCommand(_node.Id, index));

    public void ClearStructureOverride() => _context.Document.Apply(new SetArrayStructureOverrideCommand(_node.Id, false));

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static void EnsureNodeBacked(IEditHandle handle, [NotNull] out PropertyDataBase? node)
    {
        if (handle is not INodeBackedHandle typed)
        {
            throw new NotSupportedException("Array operations require node-backed handles.");
        }

        node = typed.Node;
    }

    private static ScalarKind GetScalarKind(object? value)
        => value switch
        {
            bool => ScalarKind.Boolean,
            string => ScalarKind.String,
            _ => ScalarKind.Number
        };

    private IReadOnlyList<object?> GetEffectiveSourceValues()
    {
        var path = _node.GetPathFromRoot();
        foreach (var source in _context.Document.SourcesInPriorityOrder)
        {
            if (source.TryGetArray(path, out var values))
            {
                return values;
            }
        }

        return Array.Empty<object?>();
    }
}
