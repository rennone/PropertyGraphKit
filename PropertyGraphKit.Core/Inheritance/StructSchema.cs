namespace PropertyGraphKit.Core.Inheritance;

/// <summary>明示的に登録したスカラーを子オブジェクトとして継承し、構造体へ投影する。</summary>
public sealed class StructSchema<T> where T : struct
{
    private readonly T _seed;
    private readonly Member[] _members;

    public ObjectSchema Definition { get; }

    public StructSchema(string id, T seed, params Member[] members)
    {
        _seed = seed;
        _members = members.ToArray();
        Definition = new ObjectSchema(id, _members.Select(m => m.Define(seed)));
    }

    public Editor Edit(InheritableObject owner, string name)
    {
        if (!ReferenceEquals(owner.Schema.Find(name).Value, Definition))
            throw new ArgumentException("構造体の定義が一致しません。", nameof(name));
        return new Editor(this, owner.GetObject<InheritableObject>(name));
    }

    public abstract class Member
    {
        private protected Member() { }
        internal abstract PropertySchema Define(T seed);
        internal abstract T Apply(T value, InheritableObject node);
    }

    public sealed class Member<TValue> : Member
    {
        private readonly string _id;
        private readonly Func<T, TValue> _read;
        private readonly Func<T, TValue, T> _write;
        internal string Name { get; }

        /// <summary>write は指定した項目だけを更新したコピーを返す。</summary>
        public Member(string id, string name, Func<T, TValue> read, Func<T, TValue, T> write)
        {
            _id = id;
            Name = name;
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
        }

        internal override PropertySchema Define(T seed) =>
            new(_id, Name, new ScalarSchema(typeof(TValue), _read(seed)));

        internal override T Apply(T value, InheritableObject node) =>
            _write(value, node.Get<TValue>(Name));
    }

    public sealed class Editor
    {
        private readonly StructSchema<T> _schema;
        private readonly InheritableObject _node;

        internal Editor(StructSchema<T> schema, InheritableObject node)
        {
            _schema = schema;
            _node = node;
        }

        /// <summary>現在の実効値のコピー。読み取りは履歴を作らない。</summary>
        public T Value => _schema._members.Aggregate(_schema._seed, (value, m) => m.Apply(value, _node));

        public void Set<TValue>(Member<TValue> member, TValue value) => _node.Set(value, Check(member));
        public bool HasOverride<TValue>(Member<TValue> member) => _node.HasOverride(Check(member));
        public void ClearOverride<TValue>(Member<TValue> member) => _node.ClearOverride(Check(member));

        private string Check<TValue>(Member<TValue> member) =>
            _schema._members.Contains(member) ? member.Name
                : throw new ArgumentException("未登録のメンバーです。", nameof(member));
    }
}
