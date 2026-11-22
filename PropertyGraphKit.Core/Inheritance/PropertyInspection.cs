namespace PropertyGraphKit.Core.Inheritance;

using System.Collections.ObjectModel;
using System.ComponentModel;

/// <summary>編集中のモデルのスカラーを列挙し、値、上書き状態、並びの変更を通知する。</summary>
public sealed class PropertyInspection : IDisposable
{
    private readonly InheritableObject _model;
    private readonly ObservableCollection<InspectedProperty> _rows = new();
    public ReadOnlyObservableCollection<InspectedProperty> Rows { get; }

    public PropertyInspection(InheritableObject model)
    {
        ArgumentNullException.ThrowIfNull(model);
        _model = model;
        Rows = new(_rows);
        Refresh();
        _model.PropertyChanged += ModelChanged;
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs args) => Refresh();

    private void Refresh()
    {
        var graph = _model.Graph;
        var rowsByPath = _rows.ToDictionary(row => row.Path);
        var position = 0;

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
    }

    public void Dispose() => _model.PropertyChanged -= ModelChanged;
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
