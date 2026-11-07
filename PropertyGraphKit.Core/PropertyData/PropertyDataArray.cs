namespace PropertyGraphKit.Core.PropertyData;

public sealed class PropertyDataArray : PropertyDataComposite
{
    private readonly List<PropertyDataBase> _localElements = new();

    public PropertyDataArray(NodeId id)
        : base(id)
    {
    }

    public override PropertyKind Kind => PropertyKind.Array;
    internal override List<PropertyDataBase> LocalElements => _localElements;
    public IReadOnlyList<PropertyDataBase> LocalItems => _localElements;
    public int LocalCount => _localElements.Count;

    public PropertyDataBase LocalAt(int index) => _localElements[index];

    internal void AddLocalElement(PropertyDataBase node)
    {
        node.Parent = this;
        node.NameInParent = null;
        _localElements.Add(node);
    }

    internal void InsertLocalElement(int index, PropertyDataBase node)
    {
        node.Parent = this;
        node.NameInParent = null;
        _localElements.Insert(index, node);
    }

    internal void RemoveLocalAt(int index) => _localElements.RemoveAt(index);

    internal void ClearLocalElements() => _localElements.Clear();
}
