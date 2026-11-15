namespace PropertyGraphKit.Core.Inheritance;

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

/// <summary>キー構造を固定した後も、安定 ID により親の値を継承できる辞書。</summary>
public sealed class InheritableDictionary<TKey, TValue> : IDictionary<TKey, TValue>, IReadOnlyDictionary<TKey, TValue>,
    INotifyCollectionChanged, INotifyPropertyChanged, ICollectionView where TKey : notnull
{
    private readonly InheritanceGraph _graph;
    private readonly string _path;
    internal InheritableDictionary(InheritanceGraph graph, string path)
    {
        _graph = graph; _path = path;
        graph.Changed += () =>
        {
            if (!graph.Nodes.ContainsKey(path)) return;
            PropertyChanged?.Invoke(this, new(null));
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
        };
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
    private Effective Node => _graph.Nodes[_path];
    Effective ICollectionView.Snapshot => Node;
    private EffectiveEntry Find(TKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Node.Entries.FirstOrDefault(e => EqualityComparer<TKey>.Default.Equals((TKey)e.Identity.Key!, key))
            ?? throw new KeyNotFoundException($"キー '{key}' は存在しません。");
    }
    private string ItemPath(TKey key) => InheritanceGraph.ItemPath(_path, Find(key).Identity.Id);
    public int Count => Node.Entries.Count;
    public bool IsReadOnly => false;
    public bool HasStructureOverride => _graph.HasStructure(_path);
    public void ClearStructureOverride() => _graph.ClearStructure(_path);
    public Guid GetElementId(TKey key) => Find(key).Identity.Id;
    public bool HasValueOverride(TKey key) => _graph.HasValue(ItemPath(key));
    public void ClearValueOverride(TKey key) => _graph.ClearValue(ItemPath(key));
    public ICollection<TKey> Keys => Node.Entries.Select(e => (TKey)e.Identity.Key!).ToArray();
    public ICollection<TValue> Values => Keys.Select(k => this[k]).ToArray();
    IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => Keys;
    IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;

    public TValue this[TKey key]
    {
        get => ValueAccess.Read<TValue>(_graph, ItemPath(key));
        set { if (ContainsKey(key)) _graph.SetValue(ItemPath(key), value); else Add(key, value); }
    }

    public void Add(TKey key, TValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        var schema = (DictionarySchema)Node.Schema;
        schema.Key.Validate(key);
        if (ContainsKey(key)) throw new ArgumentException("キーが重複しています。", nameof(key));
        var captured = ValueAccess.Capture(schema.Value, value);
        var entry = new Entry(Guid.NewGuid(), key);
        _graph.Structure(_path, entries => entries.Append(entry).ToArray(),
            store => InheritanceGraph.Seed(store, InheritanceGraph.ItemPath(_path, entry.Id), captured));
    }

    public void RenameKey(TKey oldKey, TKey newKey)
    {
        ArgumentNullException.ThrowIfNull(newKey);
        ((DictionarySchema)Node.Schema).Key.Validate(newKey);
        var entry = Find(oldKey).Identity;
        if (EqualityComparer<TKey>.Default.Equals(oldKey, newKey)) return;
        if (ContainsKey(newKey)) throw new ArgumentException("キーが重複しています。", nameof(newKey));
        _graph.Structure(_path, entries => entries.Select(e => e.Id == entry.Id ? e with { Key = newKey } : e).ToArray());
    }

    public bool Remove(TKey key)
    {
        if (!ContainsKey(key)) return false;
        var id = GetElementId(key);
        _graph.Structure(_path, entries => entries.Where(e => e.Id != id).ToArray());
        return true;
    }

    public bool ContainsKey(TKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Node.Entries.Any(e => EqualityComparer<TKey>.Default.Equals((TKey)e.Identity.Key!, key));
    }
    public bool TryGetValue(TKey key, out TValue value)
    {
        if (ContainsKey(key)) { value = this[key]; return true; }
        value = default!; return false;
    }
    public void Clear() => _graph.Structure(_path, _ => Array.Empty<Entry>());
    public void Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);
    public bool Contains(KeyValuePair<TKey, TValue> item) => TryGetValue(item.Key, out var value) && EqualityComparer<TValue>.Default.Equals(value, item.Value);
    public bool Remove(KeyValuePair<TKey, TValue> item) => Contains(item) && Remove(item.Key);
    public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) => this.Select(pair => pair).ToArray().CopyTo(array, arrayIndex);
    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { foreach (var key in Keys) yield return new(key, this[key]); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
