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
    private AssetLayers _assets = new();
    private HashSet<string> _linkedItems = new(StringComparer.Ordinal);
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
        Current = Resolve(schema, "", parent?.Current, linked: true);
        Nodes = Flatten(Current);
        if (parent is not null) parent.Changed += SourceChanged;
    }

    internal static string FieldPath(string path, string id) => path + "/p:" + Uri.EscapeDataString(id);
    internal static string ItemPath(string path, Guid id) => path + "/e:" + id.ToString("N");
    internal InheritanceGraph? Parent => _parent;
    internal int AssetSourceCount { get; private set; }
    internal OverrideStore CaptureOverrides() => _store.Clone();
    internal bool HasValue(string path) => _store.Values.ContainsKey(path) || _store.Structures.ContainsKey(path)
        || _store.Values.Keys.Any(key => key.StartsWith(path + "/", StringComparison.Ordinal))
        || _store.Structures.Keys.Any(key => key.StartsWith(path + "/", StringComparison.Ordinal));
    internal bool HasStructure(string path) => _store.Structures.ContainsKey(path);

    internal void SetAssetSources(InheritanceAsset[] sources)
    {
        _assets = CollectAssets(sources);
        AssetSourceCount = sources.Length;
        SourceChanged();
    }

    internal void RestoreState(OverrideStore store, InheritanceAsset[] sources)
    {
        _assets = CollectAssets(sources);
        AssetSourceCount = sources.Length;
        _store = store;
        Rebuild();
    }

    private AssetLayers CollectAssets(InheritanceAsset[] sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var layers = new AssetLayers();
        foreach (var asset in sources)
        {
            ArgumentNullException.ThrowIfNull(asset);
            if (!ReferenceEquals(Schema, asset.Schema))
                throw new ArgumentException("アセットにはルートと同じスキーマインスタンスを指定してください。", nameof(sources));
            asset.AppendTo(layers);
        }
        return layers;
    }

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

    private void SourceChanged()
    {
        // 構造を固定した要素は、すべての継承元から ID が消えたときだけ、直前の実効値を保持する。
        var previousLinks = _linkedItems;
        var previousNodes = Nodes;
        ResolveCurrent();
        OverrideStore? next = null;
        foreach (var pair in _store.Structures)
        foreach (var entry in pair.Value)
        {
            var path = ItemPath(pair.Key, entry.Id);
            if (previousLinks.Contains(path) && !_linkedItems.Contains(path) && previousNodes.TryGetValue(path, out var old))
                (next ??= _store.Clone()).Detached[path] = old;
        }
        if (next is not null)
        {
            _store = next;
            ResolveCurrent();
        }
        Changed?.Invoke();
    }

    private void Rebuild()
    {
        ResolveCurrent();
        Changed?.Invoke();
    }

    private void ResolveCurrent()
    {
        _linkedItems = new(StringComparer.Ordinal);
        Current = Resolve(Schema, "", _parent?.Current, linked: true);
        Nodes = Flatten(Current);
    }

    private Effective Resolve(ValueSchema schema, string path, Effective? source, bool linked)
    {
        if (source is null && !linked) _store.Detached.TryGetValue(path, out source);
        if (schema is ScalarSchema scalar)
        {
            if (!_store.Values.TryGetValue(path, out var value) && (!linked || !_assets.Values.TryGetValue(path, out value)))
                value = source is not null ? source.Scalar : scalar.DefaultValue;
            return new(schema, value, new Dictionary<string, Effective>(), Array.Empty<EffectiveEntry>());
        }
        if (schema is ObjectSchema obj)
        {
            var fields = new Dictionary<string, Effective>(StringComparer.Ordinal);
            foreach (var property in obj.Properties)
            {
                Effective? child = null;
                source?.Fields.TryGetValue(property.Id, out child);
                fields.Add(property.Id, Resolve(property.Value, FieldPath(path, property.Id), child, linked));
            }
            return new(schema, null, fields, Array.Empty<EffectiveEntry>());
        }
        var element = schema switch { ListSchema list => list.Element, DictionarySchema map => map.Value, _ => throw new InvalidOperationException() };
        var entries = _store.Structures.TryGetValue(path, out var local) ? local
            : linked && _assets.Structures.TryGetValue(path, out var asset) ? asset
            : source?.Entries.Select(e => e.Identity).ToArray() ?? Array.Empty<Entry>();
        var inherited = source?.Entries.ToDictionary(e => e.Identity.Id);
        var resolved = new EffectiveEntry[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            var itemPath = ItemPath(path, entry.Id);
            EffectiveEntry? match = null;
            inherited?.TryGetValue(entry.Id, out match);
            var itemLinked = linked && (match is not null || _assets.Items.Contains(itemPath));
            if (itemLinked) _linkedItems.Add(itemPath);
            resolved[index] = new(entry, Resolve(element, itemPath, match?.Value, itemLinked));
        }
        return new(schema, null, new Dictionary<string, Effective>(), resolved);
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

    public void Dispose() { if (_parent is not null) _parent.Changed -= SourceChanged; }
}
