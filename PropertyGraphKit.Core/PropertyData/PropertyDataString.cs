namespace PropertyGraphKit.Core.PropertyData;

public sealed class PropertyDataString : PropertyDataScalar<string>
{
    public PropertyDataString(NodeId id)
        : base(id)
    {
    }

    public override ScalarKind ScalarKind => ScalarKind.String;
}
