namespace PropertyGraphKit.Core.Inheritance;

using System.ComponentModel;
using System.Runtime.CompilerServices;

/// <summary>スキーマに基づく継承オブジェクト。型付きクラスは Get/Set をプロパティから呼ぶ。</summary>
public class InheritableObject : INotifyPropertyChanged, IDisposable
{
    internal InheritanceGraph Graph { get; private set; }
    internal string Path { get; private set; } = "";
    private bool _ownsGraph = true;
    public ObjectSchema Schema { get; private set; }
    public InheritanceContext Context => Graph.Context;
    public event PropertyChangedEventHandler? PropertyChanged;

    protected InheritableObject(ObjectSchema schema, InheritableObject? parent = null, InheritanceContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (parent is not null && parent.Path.Length != 0)
            throw new ArgumentException("継承元にはルートオブジェクトを指定してください。", nameof(parent));
        Schema = schema;
        Graph = new(schema, parent?.Graph, context);
        Graph.Changed += Notify;
    }

    public T Get<T>([CallerMemberName] string name = "") => ValueAccess.Read<T>(Graph, PropertyPath(name));
    public object? Get(string name) => Get<object?>(name);
    public void Set<T>(T value, [CallerMemberName] string name = "") => Graph.SetValue(PropertyPath(name), value);
    public bool HasOverride(string name) => Graph.HasValue(PropertyPath(name));
    public void ClearOverride(string name) => Graph.ClearValue(PropertyPath(name));
    public T GetObject<T>([CallerMemberName] string name = "") where T : InheritableObject => Get<T>(name);

    public InheritableList<T> GetList<T>([CallerMemberName] string name = "")
    {
        var path = PropertyPath(name);
        if (Graph.Nodes[path].Schema is not ListSchema list) throw new InvalidOperationException("リストではありません。");
        ValueAccess.ValidateType<T>(list.Element);
        return ValueAccess.View(Graph, path, () => new InheritableList<T>(Graph, path));
    }

    public InheritableDictionary<TKey, TValue> GetDictionary<TKey, TValue>([CallerMemberName] string name = "") where TKey : notnull
    {
        var path = PropertyPath(name);
        if (Graph.Nodes[path].Schema is not DictionarySchema map) throw new InvalidOperationException("辞書ではありません。");
        if (map.Key.Type != typeof(TKey)) throw new ArgumentException("キー型がスキーマと一致しません。");
        ValueAccess.ValidateType<TValue>(map.Value);
        return ValueAccess.View(Graph, path, () => new InheritableDictionary<TKey, TValue>(Graph, path));
    }

    internal string PropertyPath(string name) => InheritanceGraph.FieldPath(Path, Schema.Find(name).Id);

    internal void Bind(InheritanceGraph graph, string path, ObjectSchema schema)
    {
        Graph.Changed -= Notify;
        if (_ownsGraph) Graph.Dispose();
        Graph = graph; Path = path; Schema = schema; _ownsGraph = false;
        graph.Changed += Notify;
    }

    private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    /// <summary>ルートの破棄で継承元の購読を解除する。配下のビューも以後利用しないこと。</summary>
    public void Dispose()
    {
        Graph.Changed -= Notify;
        if (_ownsGraph) Graph.Dispose();
    }
}

/// <summary>C# クラスを定義せず、DSL 等から作ったスキーマを直接利用する。</summary>
public sealed class DynamicInheritableObject(ObjectSchema schema, InheritableObject? parent = null, InheritanceContext? context = null)
    : InheritableObject(schema, parent, context);

internal static class ValueAccess
{
    internal static void ValidateType<T>(ValueSchema schema)
    {
        if (typeof(T) == typeof(object)) return;
        if (schema is ScalarSchema scalar && scalar.Type != typeof(T))
            throw new ArgumentException("値型がスキーマと一致しません。");
        if (schema is ObjectSchema && !typeof(InheritableObject).IsAssignableFrom(typeof(T)))
            throw new ArgumentException("オブジェクト型を指定してください。");
    }

    internal static T View<T>(InheritanceGraph graph, string path, Func<T> create) where T : class
    {
        var key = path + "|" + typeof(T).FullName;
        if (!graph.Views.TryGetValue(key, out var view)) graph.Views.Add(key, view = create());
        return (T)view;
    }

    internal static T Read<T>(InheritanceGraph graph, string path)
    {
        var node = graph.Nodes[path];
        object? result = node.Scalar;
        if (node.Schema is ObjectSchema schema)
        {
            result = View(graph, path, () =>
            {
                var obj = schema.Factory?.Invoke() ?? new DynamicInheritableObject(schema);
                if (!ReferenceEquals(obj.Schema, schema)) throw new InvalidOperationException("ファクトリのスキーマが一致しません。");
                obj.Bind(graph, path, schema);
                return obj;
            });
        }
        else if (node.Schema is ListSchema)
            result = View(graph, path, () => new InheritableList<object?>(graph, path));
        else if (node.Schema is DictionarySchema)
            result = View(graph, path, () => new InheritableDictionary<object, object?>(graph, path));
        return (T)result!;
    }

    internal static Effective Capture<T>(ValueSchema schema, T value)
    {
        if (schema is ScalarSchema scalar)
        {
            scalar.Validate(value);
            return new(schema, value, new Dictionary<string, Effective>(), Array.Empty<EffectiveEntry>());
        }
        if (schema is ObjectSchema && value is InheritableObject obj && ReferenceEquals(schema, obj.Schema))
            return obj.Graph.Nodes[obj.Path];
        throw new ArgumentException("値がスキーマと一致しません。オブジェクトは同じスキーマから生成してください。", nameof(value));
    }
}
