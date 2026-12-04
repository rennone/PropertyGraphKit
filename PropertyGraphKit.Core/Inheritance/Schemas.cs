namespace PropertyGraphKit.Core.Inheritance;

/// <summary>CLR 型から独立した、実行時に構築できる値の定義。</summary>
public abstract class ValueSchema;

/// <summary>値として共有しても変更されないスカラーの定義。</summary>
public sealed class ScalarSchema : ValueSchema
{
    public Type Type { get; }
    public object? DefaultValue { get; }

    public ScalarSchema(Type type, object? defaultValue = null)
    {
        var actual = Nullable.GetUnderlyingType(type) ?? type;
        if (!(actual.IsPrimitive || actual.IsEnum || actual == typeof(string) || actual == typeof(decimal)
            || actual == typeof(Guid) || actual == typeof(DateTime) || actual == typeof(DateTimeOffset)
            || actual == typeof(TimeSpan)))
            throw new ArgumentException("スカラーには不変の値型または文字列を指定してください。", nameof(type));
        Type = type;
        DefaultValue = defaultValue ?? (type.IsValueType ? Activator.CreateInstance(type) : null);
        Validate(DefaultValue);
    }

    internal void Validate(object? value)
    {
        if (value is null ? Type.IsValueType && Nullable.GetUnderlyingType(Type) is null : !Type.IsInstanceOfType(value))
            throw new ArgumentException($"値は {Type} 型である必要があります。");
    }
}

/// <summary>ID は保存用の安定識別子。表示名を変更しても ID を維持すれば上書きを維持できる。</summary>
public sealed record PropertySchema(string Id, string Name, ValueSchema Value);

/// <summary>DSL と型付きクラスで共用するオブジェクトの定義。</summary>
public sealed class ObjectSchema : ValueSchema
{
    private readonly int _version = 1;

    public string Id { get; }
    /// <summary>この定義で保存する編集状態の互換性バージョン。</summary>
    public int Version
    {
        get => _version;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _version = value;
        }
    }
    public IReadOnlyList<PropertySchema> Properties { get; }
    internal Func<InheritableObject>? Factory { get; }

    public ObjectSchema(string id, IEnumerable<PropertySchema> properties, Func<InheritableObject>? factory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
        var items = properties.ToArray();
        if (items.Any(p => string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Name) || p.Value is null)
            || items.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != items.Length
            || items.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != items.Length)
            throw new ArgumentException("プロパティの名前と ID は空にせず、それぞれ一意にしてください。", nameof(properties));
        Properties = Array.AsReadOnly(items);
        Factory = factory;
    }

    internal PropertySchema Find(string name) => Properties.FirstOrDefault(p => p.Name == name)
        ?? throw new KeyNotFoundException($"プロパティ '{name}' は定義されていません。");
}

public sealed class ListSchema(ValueSchema element) : ValueSchema
{
    public ValueSchema Element { get; } = element ?? throw new ArgumentNullException(nameof(element));
}

public sealed class DictionarySchema : ValueSchema
{
    public ScalarSchema Key { get; }
    public ValueSchema Value { get; }

    public DictionarySchema(ScalarSchema key, ValueSchema value)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Value = value ?? throw new ArgumentNullException(nameof(value));
    }
}
