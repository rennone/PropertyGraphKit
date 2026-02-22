namespace PropertyGraphKit.Core;

using System.Diagnostics.CodeAnalysis;

public abstract class PropertyDataBase
{
    protected PropertyDataBase(NodeId id)
    {
        Id = id;
    }

    public NodeId Id { get; }
    public abstract PropertyKind Kind { get; }
    public PropertyDataComposite? Parent { get; internal set; }
    public string? NameInParent { get; internal set; }
    public bool HasValueOverride { get; set; }

    public string GetPathFromRoot()
    {
        var segments = new Stack<string>();
        PropertyDataBase? current = this;
        while (current is not null)
        {
            if (current.Parent is PropertyDataArray)
            {
                var index = current.Parent.LocalElements.IndexOf(current);
                if (index >= 0)
                {
                    segments.Push($"[{index}]");
                }
            }
            else if (current.NameInParent is not null)
            {
                segments.Push(current.NameInParent);
            }

            current = current.Parent;
        }

        var path = string.Empty;
        foreach (var seg in segments)
        {
            if (seg.StartsWith('['))
            {
                path += seg;
            }
            else
            {
                path = string.IsNullOrEmpty(path) ? seg : $"{path}.{seg}";
            }
        }

        return path;
    }
}

public abstract class PropertyDataScalar : PropertyDataBase
{
    protected PropertyDataScalar(NodeId id)
        : base(id)
    {
    }

    public override PropertyKind Kind => PropertyKind.Scalar;
    public abstract ScalarKind ScalarKind { get; }
    public object? LocalValue { get; set; }
}

public sealed class PropertyDataNumber : PropertyDataScalar
{
    public PropertyDataNumber(NodeId id)
        : base(id)
    {
    }

    public override ScalarKind ScalarKind => ScalarKind.Number;
}

public sealed class PropertyDataString : PropertyDataScalar
{
    public PropertyDataString(NodeId id)
        : base(id)
    {
    }

    public override ScalarKind ScalarKind => ScalarKind.String;
}

public sealed class PropertyDataBoolean : PropertyDataScalar
{
    public PropertyDataBoolean(NodeId id)
        : base(id)
    {
    }

    public override ScalarKind ScalarKind => ScalarKind.Boolean;
}

public abstract class PropertyDataComposite : PropertyDataBase
{
    protected PropertyDataComposite(NodeId id)
        : base(id)
    {
    }

    internal abstract List<PropertyDataBase> LocalElements { get; }
}

public sealed class PropertyDataStruct : PropertyDataComposite
{
    private readonly Dictionary<string, PropertyDataBase> _fields = new(StringComparer.Ordinal);
    private readonly List<PropertyDataBase> _none = new();

    public PropertyDataStruct(NodeId id)
        : base(id)
    {
    }

    public override PropertyKind Kind => PropertyKind.Struct;
    public IReadOnlyDictionary<string, PropertyDataBase> Fields => _fields;
    internal override List<PropertyDataBase> LocalElements => _none;

    public void AddField(string name, PropertyDataBase node)
    {
        node.Parent = this;
        node.NameInParent = name;
        _fields[name] = node;
    }

    public bool TryGetField(string name, [NotNullWhen(true)] out PropertyDataBase? child) => _fields.TryGetValue(name, out child);
}

public sealed class PropertyDataArray : PropertyDataComposite
{
    private readonly List<PropertyDataBase> _localElements = new();

    public PropertyDataArray(NodeId id)
        : base(id)
    {
    }

    public override PropertyKind Kind => PropertyKind.Array;
    public bool HasStructureOverride { get; set; }
    internal override List<PropertyDataBase> LocalElements => _localElements;
    public IReadOnlyList<PropertyDataBase> LocalItems => _localElements;
    public int LocalCount => _localElements.Count;

    public PropertyDataBase LocalAt(int index) => _localElements[index];

    public void AddLocalElement(PropertyDataBase node)
    {
        node.Parent = this;
        node.NameInParent = null;
        _localElements.Add(node);
    }

    public void InsertLocalElement(int index, PropertyDataBase node)
    {
        node.Parent = this;
        node.NameInParent = null;
        _localElements.Insert(index, node);
    }

    public void RemoveLocalAt(int index) => _localElements.RemoveAt(index);

    public void ClearLocalElements() => _localElements.Clear();
}
