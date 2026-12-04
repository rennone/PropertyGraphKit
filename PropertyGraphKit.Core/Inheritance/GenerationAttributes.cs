namespace PropertyGraphKit.Core.Inheritance;

/// <summary>partial プロパティのアクセサー、スキーマ、コンストラクターを自動生成する。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class InheritableAttribute(string? id = null) : Attribute
{
    /// <summary>スキーマの安定 ID。省略時は名前空間を含むクラス名を使用する。</summary>
    public string? Id { get; } = id;

    /// <summary>保存されるスキーマのバージョン。省略時は 1。</summary>
    public int Version { get; set; } = 1;
}

/// <summary>名前の変更後も維持するプロパティ ID を指定する。省略時はプロパティ名を使用する。</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class InheritablePropertyAttribute(string id) : Attribute
{
    public string Id { get; } = id;
}
