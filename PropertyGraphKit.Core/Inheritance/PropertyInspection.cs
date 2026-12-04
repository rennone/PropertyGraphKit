namespace PropertyGraphKit.Core.Inheritance;

using System.Collections.ObjectModel;
using System.ComponentModel;

/// <summary>編集中のモデルのスカラーを列挙し、値、上書き状態、並びの変更を通知する。</summary>
public sealed class PropertyInspection : IDisposable
{
    private readonly InheritableObject _model;
    private readonly ObservableCollection<InspectedProperty> _rows = new();
    private readonly ObservableCollection<InspectedList> _lists = new();
    public ReadOnlyObservableCollection<InspectedProperty> Rows { get; }
    /// <summary>空のリストを含む、現在表示できるリストの構造編集。</summary>
    public ReadOnlyObservableCollection<InspectedList> Lists { get; }

    public PropertyInspection(InheritableObject model)
    {
        ArgumentNullException.ThrowIfNull(model);
        _model = model;
        Rows = new(_rows);
        Lists = new(_lists);
        Refresh();
        _model.PropertyChanged += ModelChanged;
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs args) => Refresh();

    private void Refresh()
    {
        var graph = _model.Graph;
        var rowsByPath = _rows.ToDictionary(row => row.Path);
        var listsByPath = _lists.ToDictionary(list => list.Path);
        var position = 0;
        var listPosition = 0;

        // 要素の位置やキーを変更しても、同じ要素 ID の行を再利用する。
        void Visit(string path, string label, Effective node)
        {
            switch (node.Schema)
            {
                case ScalarSchema scalar:
                    if (!rowsByPath.TryGetValue(path, out var row))
                    {
                        row = new InspectedProperty(graph, path, scalar);
                        row.Refresh(label, node.Scalar);
                        _rows.Insert(position, row);
                    }
                    else
                    {
                        row.Refresh(label, node.Scalar);
                        if (!ReferenceEquals(_rows[position], row))
                            _rows.Move(_rows.IndexOf(row), position);
                    }
                    position++;
                    break;
                case ObjectSchema schema:
                    foreach (var field in schema.Properties)
                        Visit(InheritanceGraph.FieldPath(path, field.Id),
                            label.Length == 0 ? field.Name : label + "." + field.Name, node.Fields[field.Id]);
                    break;
                default:
                    if (node.Schema is ListSchema)
                    {
                        if (!listsByPath.TryGetValue(path, out var list))
                        {
                            list = new InspectedList(graph, path);
                            list.Refresh(label, node);
                            _lists.Insert(listPosition, list);
                        }
                        else
                        {
                            list.Refresh(label, node);
                            if (!ReferenceEquals(_lists[listPosition], list))
                                _lists.Move(_lists.IndexOf(list), listPosition);
                        }
                        listPosition++;
                    }
                    for (var index = 0; index < node.Entries.Count; index++)
                    {
                        var entry = node.Entries[index];
                        Visit(InheritanceGraph.ItemPath(path, entry.Identity.Id),
                            $"{label}[{entry.Identity.Key ?? index}]", entry.Value);
                    }
                    break;
            }
        }

        if (graph.Nodes.TryGetValue(_model.Path, out var root))
            Visit(_model.Path, "", root);
        while (_rows.Count > position)
            _rows.RemoveAt(_rows.Count - 1);
        while (_lists.Count > listPosition)
            _lists.RemoveAt(_lists.Count - 1);
    }

    public void Dispose() => _model.PropertyChanged -= ModelChanged;
}

/// <summary>表示中のリストの構造。要素の選択は現在の位置から独立した ID で扱う。</summary>
public sealed class InspectedList : INotifyPropertyChanged
{
    private readonly InheritanceGraph _graph;
    internal string Path { get; }
    public string Name { get; private set; } = "";
    public bool HasStructureOverride { get; private set; }
    public IReadOnlyList<InspectedListItem> Items { get; private set; } = [];
    public event PropertyChangedEventHandler? PropertyChanged;

    internal InspectedList(InheritanceGraph graph, string path)
    {
        _graph = graph;
        Path = path;
    }

    private InheritableList<object?> List => ValueAccess.Read<InheritableList<object?>>(_graph, Path);

    public void Add() => List.AddDefault();
    public void ClearStructureOverride() => List.ClearStructureOverride();
    public void Remove(Guid elementId) => List.RemoveAt(IndexOf(elementId));
    public void Move(Guid elementId, int newIndex) => List.Move(IndexOf(elementId), newIndex);

    private int IndexOf(Guid elementId)
    {
        var entries = _graph.Nodes[Path].Entries;
        for (var index = 0; index < entries.Count; index++)
            if (entries[index].Identity.Id == elementId)
                return index;
        throw new ArgumentException("選択した要素がリストにありません。", nameof(elementId));
    }

    internal void Refresh(string name, Effective node)
    {
        if (Name != name)
        {
            Name = name;
            PropertyChanged?.Invoke(this, new(nameof(Name)));
        }
        var overridden = _graph.HasStructure(Path);
        if (HasStructureOverride != overridden)
        {
            HasStructureOverride = overridden;
            PropertyChanged?.Invoke(this, new(nameof(HasStructureOverride)));
        }
        if (Items.Count == node.Entries.Count
            && Items.Select(item => item.Id).SequenceEqual(node.Entries.Select(entry => entry.Identity.Id)))
            return;
        Items = Array.AsReadOnly(node.Entries.Select((entry, index) =>
            new InspectedListItem(entry.Identity.Id, index, index + 1 < node.Entries.Count)).ToArray());
        PropertyChanged?.Invoke(this, new(nameof(Items)));
    }
}

/// <summary>リスト構造の操作で選択する要素の ID と現在の位置。</summary>
public sealed record InspectedListItem(Guid Id, int Index, bool CanMoveDown)
{
    public bool CanMoveUp => Index > 0;
}

/// <summary>詳細表示の一行。書き込みと上書き解除は元のモデルの編集履歴を使う。</summary>
public sealed class InspectedProperty : INotifyPropertyChanged
{
    private readonly InheritanceGraph _graph;
    internal string Path { get; }
    public ScalarSchema Schema { get; }
    public string Name { get; private set; } = "";
    public object? Value { get; private set; }
    public bool HasOverride { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;

    internal InspectedProperty(InheritanceGraph graph, string path, ScalarSchema schema)
    {
        _graph = graph;
        Path = path;
        Schema = schema;
    }

    public void SetValue(object? value) => _graph.SetValue(Path, value);
    public void ClearOverride() => _graph.ClearValue(Path);

    internal void Refresh(string name, object? value)
    {
        if (Name != name)
        {
            Name = name;
            PropertyChanged?.Invoke(this, new(nameof(Name)));
        }
        if (!Equals(Value, value))
        {
            Value = value;
            PropertyChanged?.Invoke(this, new(nameof(Value)));
        }
        var overridden = _graph.HasValue(Path);
        if (HasOverride != overridden)
        {
            HasOverride = overridden;
            PropertyChanged?.Invoke(this, new(nameof(HasOverride)));
        }
    }
}
