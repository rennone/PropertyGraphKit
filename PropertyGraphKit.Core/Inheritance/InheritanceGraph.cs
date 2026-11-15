namespace PropertyGraphKit.Core.Inheritance;

internal sealed record Entry(Guid Id, object? Key);
internal sealed record Effective(ValueSchema Schema, object? Scalar,
    IReadOnlyDictionary<string, Effective> Fields, IReadOnlyList<EffectiveEntry> Entries);
internal sealed record EffectiveEntry(Entry Identity, Effective Value);

/// <summary>実効値と分離して保持するローカル差分。配列は変更後に書き換えない。</summary>
internal sealed class OverrideStore
{
    internal Dictionary<string, object?> Values { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, Entry[]> Structures { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, Effective> Detached { get; } = new(StringComparer.Ordinal);

    internal OverrideStore Clone()
    {
        var copy = new OverrideStore();
        foreach (var pair in Values) copy.Values.Add(pair.Key, pair.Value);
        foreach (var pair in Structures) copy.Structures.Add(pair.Key, pair.Value);
        foreach (var pair in Detached) copy.Detached.Add(pair.Key, pair.Value);
        return copy;
    }
}

/// <summary>スキーマと差分だけで動作する解決エンジン。既存の PropertyData に依存しない。</summary>
internal sealed class InheritanceGraph : IDisposable
{
    private readonly InheritanceGraph? _parent;
    private Dictionary<string, Effective> _sourceNodes;
    private OverrideStore _store = new();
    internal ObjectSchema Schema { get; }
    internal InheritanceContext Context { get; }
    internal Effective Current { get; private set; }
    internal Dictionary<string, Effective> Nodes { get; private set; }
    internal Dictionary<(string Path, Type Type), object> Views { get; } = new();
    internal event Action? Changed;

    internal InheritanceGraph(ObjectSchema schema, InheritanceGraph? parent, InheritanceContext? context)
    {
        if (parent is not null && !ReferenceEquals(schema, parent.Schema))
            throw new ArgumentException("継承元と同じスキーマインスタンスを指定してください。", nameof(parent));
        Schema = schema;
        _parent = parent;
        Context = context ?? new InheritanceContext();
        Current = Resolve(schema, "", parent?.Current);
        Nodes = Flatten(Current);
        _sourceNodes = parent?.Nodes ?? new();
        if (parent is not null) parent.Changed += ParentChanged;
    }

    internal static string FieldPath(string path, string id) => path + "/p:" + Uri.EscapeDataString(id);
    internal static string ItemPath(string path, Guid id) => path + "/e:" + id.ToString("N");
    internal bool HasValue(string path) => _store.Values.ContainsKey(path) || _store.Structures.ContainsKey(path)
        || _store.Values.Keys.Any(key => key.StartsWith(path + "/", StringComparison.Ordinal))
        || _store.Structures.Keys.Any(key => key.StartsWith(path + "/", StringComparison.Ordinal));
    internal bool HasStructure(string path) => _store.Structures.ContainsKey(path);

    internal void SetValue<T>(string path, T value)
    {
        var captured = ValueAccess.Capture(Nodes[path].Schema, value);
        Edit(next => { RemoveOverrides(next, path); Seed(next, path, captured); });
    }

    private static void RemoveOverrides(OverrideStore store, string path)
    {
        foreach (var key in store.Values.Keys.Where(key => key == path || key.StartsWith(path + "/", StringComparison.Ordinal)).ToArray()) store.Values.Remove(key);
        foreach (var key in store.Structures.Keys.Where(key => key == path || key.StartsWith(path + "/", StringComparison.Ordinal)).ToArray()) store.Structures.Remove(key);
    }

    internal void ClearValue(string path) { if (HasValue(path)) Edit(next => RemoveOverrides(next, path)); }
    internal void ClearStructure(string path) { if (HasStructure(path)) Edit(next => next.Structures.Remove(path)); }

    internal void Structure(string path, Func<Entry[], Entry[]> change, Action<OverrideStore>? seed = null)
    {
        var entries = Nodes[path].Entries.Select(e => e.Identity).ToArray();
        // 検証と変更案の作成を先に済ませ、失敗した操作は履歴に入れない。
        var updated = change(entries);
        Edit(next => { next.Structures[path] = updated; seed?.Invoke(next); });
    }

    internal static void Seed(OverrideStore store, string path, Effective value)
    {
        switch (value.Schema)
        {
            case ScalarSchema: store.Values[path] = value.Scalar; break;
            case ObjectSchema:
                foreach (var pair in value.Fields) Seed(store, FieldPath(path, pair.Key), pair.Value);
                break;
            default:
                // コピー先の要素は独立した識別子を持ち、元データとの可変参照を共有しない。
                var entries = value.Entries.Select(e => new Entry(Guid.NewGuid(), e.Identity.Key)).ToArray();
                store.Structures[path] = entries;
                for (var i = 0; i < entries.Length; i++) Seed(store, ItemPath(path, entries[i].Id), value.Entries[i].Value);
                break;
        }
    }

    private void Edit(Action<OverrideStore> edit)
    {
        var before = _store;
        var after = before.Clone();
        edit(after);
        Context.Apply(() => Install(before), () => Install(after));
    }

    private void Install(OverrideStore store)
    {
        var next = store.Clone();
        // 親の編集で生じた退避値は、別コンテキストの子の Undo によって失ってはいけない。
        foreach (var pair in _store.Detached) next.Detached[pair.Key] = pair.Value;
        _store = next;
        Rebuild();
    }

    private void ParentChanged()
    {
        // 構造を固定した子だけが、親から消えた要素を保持する。
        // 上書きとは別の退避値なので、親の Undo で要素が復帰すれば再び値リンクが働く。
        var next = _store.Clone();
        foreach (var pair in _store.Structures)
        foreach (var entry in pair.Value)
        {
            var path = ItemPath(pair.Key, entry.Id);
            if (_sourceNodes.ContainsKey(path) && !_parent!.Nodes.ContainsKey(path) && Nodes.TryGetValue(path, out var old))
                next.Detached[path] = old;
        }
        _store = next;
        _sourceNodes = _parent!.Nodes;
        Rebuild();
    }

    private void Rebuild()
    {
        Current = Resolve(Schema, "", _parent?.Current);
        Nodes = Flatten(Current);
        Changed?.Invoke();
    }

    private Effective Resolve(ValueSchema schema, string path, Effective? source)
    {
        if (source is null) _store.Detached.TryGetValue(path, out source);
        if (schema is ScalarSchema scalar)
            return new(schema, _store.Values.TryGetValue(path, out var value) ? value : source is not null ? source.Scalar : scalar.DefaultValue,
                new Dictionary<string, Effective>(), Array.Empty<EffectiveEntry>());
        if (schema is ObjectSchema obj)
        {
            var fields = new Dictionary<string, Effective>(StringComparer.Ordinal);
            foreach (var property in obj.Properties)
            {
                Effective? child = null;
                source?.Fields.TryGetValue(property.Id, out child);
                fields.Add(property.Id, Resolve(property.Value, FieldPath(path, property.Id), child));
            }
            return new(schema, null, fields, Array.Empty<EffectiveEntry>());
        }
        var element = schema switch { ListSchema list => list.Element, DictionarySchema map => map.Value, _ => throw new InvalidOperationException() };
        var entries = _store.Structures.TryGetValue(path, out var local) ? local
            : source?.Entries.Select(e => e.Identity).ToArray() ?? Array.Empty<Entry>();
        var inherited = source?.Entries.ToDictionary(e => e.Identity.Id);
        return new(schema, null, new Dictionary<string, Effective>(), entries.Select(entry =>
            new EffectiveEntry(entry, Resolve(element, ItemPath(path, entry.Id),
                inherited is not null && inherited.TryGetValue(entry.Id, out var match) ? match.Value : null))).ToArray());
    }

    private static Dictionary<string, Effective> Flatten(Effective root)
    {
        var nodes = new Dictionary<string, Effective>(StringComparer.Ordinal);
        void Visit(string path, Effective node)
        {
            nodes.Add(path, node);
            foreach (var pair in node.Fields) Visit(FieldPath(path, pair.Key), pair.Value);
            foreach (var entry in node.Entries) Visit(ItemPath(path, entry.Identity.Id), entry.Value);
        }
        Visit("", root);
        return nodes;
    }

    public void Dispose() { if (_parent is not null) _parent.Changed -= ParentChanged; }
}
