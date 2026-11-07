namespace PropertyGraphKit.Core.PropertyData;

public sealed class PropertyDataBoolean : PropertyDataScalar<bool>
{
    public PropertyDataBoolean(NodeId id)
        : base(id)
    {
    }

    public override ScalarKind ScalarKind => ScalarKind.Boolean;
}
