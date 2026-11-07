namespace PropertyGraphKit.Core.PropertyData;

public sealed class PropertyDataNumber : PropertyDataScalar<double>
{
    public PropertyDataNumber(NodeId id)
        : base(id)
    {
    }

    public override ScalarKind ScalarKind => ScalarKind.Number;
}
