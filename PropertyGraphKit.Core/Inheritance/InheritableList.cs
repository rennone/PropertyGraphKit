namespace PropertyGraphKit.Core.Inheritance;

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

/// <summary>構造の継承と要素値の継承を分離するリスト。取得だけでは差分や履歴を作らない。</summary>
public sealed class InheritableList<T> : IList<T>, IReadOnlyList<T>, INotifyCollectionChanged, INotifyPropertyChanged, ICollectionView
{
    private readonly InheritanceGraph _graph;
    private readonly string _path;
    internal InheritableList(InheritanceGraph graph, string path)
    {
        _graph = graph; _path = path;
        graph.Changed += () =>
        {
            if (!graph.Nodes.ContainsKey(path)) return;
            PropertyChanged?.Invoke(this, new(nameof(Count)));
            PropertyChanged?.Invoke(this, new("Item[]"));
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
        };
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
    private Effective Node => _graph.Nodes[_path];
    Effective ICollectionView.Snapshot => Node;
    public int Count => Node.Entries.Count;
    public bool IsReadOnly => false;
    public bool HasStructureOverride => _graph.HasStructure(_path);
    public void ClearStructureOverride() => _graph.ClearStructure(_path);
    public Guid GetElementId(int index) => Node.Entries[index].Identity.Id;
    private string ItemPath(int index) => InheritanceGraph.ItemPath(_path, GetElementId(index));
    public bool HasValueOverride(int index) => _graph.HasValue(ItemPath(index));
    public void ClearValueOverride(int index) => _graph.ClearValue(ItemPath(index));

    public T this[int index]
    {
        get => ValueAccess.Read<T>(_graph, ItemPath(index));
        set => _graph.SetValue(ItemPath(index), value);
    }

    public void Add(T item) => Insert(Count, item);

    internal void AddDefault()
    {
        var entry = new Entry(Guid.NewGuid(), null);
        _graph.Structure(_path, entries => entries.Append(entry).ToArray());
    }

    public void Insert(int index, T item)
    {
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        var captured = ValueAccess.Capture(((ListSchema)Node.Schema).Element, item);
        var entry = new Entry(Guid.NewGuid(), null);
        _graph.Structure(_path, entries =>
        {
            var list = entries.ToList(); list.Insert(index, entry); return list.ToArray();
        }, store => InheritanceGraph.Seed(store, InheritanceGraph.ItemPath(_path, entry.Id), captured));
    }

    public void RemoveAt(int index)
    {
        _ = GetElementId(index);
        _graph.Structure(_path, entries => entries.Where((_, i) => i != index).ToArray());
    }

    public void Move(int oldIndex, int newIndex)
    {
        _ = GetElementId(oldIndex); _ = GetElementId(newIndex);
        if (oldIndex == newIndex) return;
        _graph.Structure(_path, entries =>
        {
            var list = entries.ToList(); var item = list[oldIndex]; list.RemoveAt(oldIndex); list.Insert(newIndex, item); return list.ToArray();
        });
    }

    /// <summary>要素を並べ替え、要素 ID と各要素の値リンクは維持する。</summary>
    public void Sort(Comparison<T> comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var sorted = Node.Entries.Select((entry, i) => (entry.Identity, Value: this[i])).ToList();
        sorted.Sort((a, b) => comparison(a.Value, b.Value));
        _graph.Structure(_path, _ => sorted.Select(x => x.Identity).ToArray());
    }

    public void Resize(int count, Func<T> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == Count) return;
        var additions = Enumerable.Range(0, Math.Max(0, count - Count))
            .Select(_ => (Entry: new Entry(Guid.NewGuid(), null), Value: ValueAccess.Capture(((ListSchema)Node.Schema).Element, create()))).ToArray();
        _graph.Structure(_path, entries => entries.Take(count).Concat(additions.Select(a => a.Entry)).ToArray(), store =>
        {
            foreach (var addition in additions) InheritanceGraph.Seed(store, InheritanceGraph.ItemPath(_path, addition.Entry.Id), addition.Value);
        });
    }

    public void Clear() => _graph.Structure(_path, _ => Array.Empty<Entry>());
    public int IndexOf(T item) { for (var i = 0; i < Count; i++) if (EqualityComparer<T>.Default.Equals(this[i], item)) return i; return -1; }
    public bool Contains(T item) => IndexOf(item) >= 0;
    public bool Remove(T item) { var index = IndexOf(item); if (index < 0) return false; RemoveAt(index); return true; }
    public void CopyTo(T[] array, int arrayIndex) => Enumerable.Range(0, Count).Select(i => this[i]).ToArray().CopyTo(array, arrayIndex);
    public IEnumerator<T> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
