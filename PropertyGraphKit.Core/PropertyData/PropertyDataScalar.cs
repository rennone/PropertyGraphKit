namespace PropertyGraphKit.Core.PropertyData;

public abstract class PropertyDataScalar : PropertyDataBase
{
    protected PropertyDataScalar(NodeId id)
        : base(id)
    {
    }

    public override PropertyKind Kind => PropertyKind.Scalar;
    public abstract ScalarKind ScalarKind { get; }
    public abstract object? LocalValue { get; }
    internal abstract void SetLocalValue(object? value);
}

public abstract class PropertyDataScalar<T> : PropertyDataScalar
{
    private T? _value;

    protected PropertyDataScalar(NodeId id)
        : base(id)
    {
    }

    public T? Value
    {
        get => _value;
        private set => _value = value;
    }

    public override object? LocalValue
    {
        get => _value;
    }

    internal override void SetLocalValue(object? value) => Value = ConvertValue(value);

    private static T? ConvertValue(object? value)
    {
        if (value is null)
        {
            return default;
        }

        if (value is T typed)
        {
            return typed;
        }

        if (typeof(T) == typeof(double) && value is IConvertible convertible)
        {
            var converted = Convert.ToDouble(convertible, System.Globalization.CultureInfo.InvariantCulture);
            return (T?)(object?)converted;
        }

        throw new InvalidCastException($"Cannot assign value of type '{value.GetType().FullName}' to scalar type '{typeof(T).FullName}'.");
    }
}
