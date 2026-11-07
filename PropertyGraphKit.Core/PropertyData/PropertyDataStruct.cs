using System.Diagnostics.CodeAnalysis;

namespace PropertyGraphKit.Core.PropertyData;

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
