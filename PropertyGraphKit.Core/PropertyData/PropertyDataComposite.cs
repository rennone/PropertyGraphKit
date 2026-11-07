namespace PropertyGraphKit.Core.PropertyData;

public abstract class PropertyDataComposite : PropertyDataBase
{
    protected PropertyDataComposite(NodeId id)
        : base(id)
    {
    }

    internal abstract List<PropertyDataBase> LocalElements { get; }
}
