namespace PropertyGraphKit.Core.Inheritance;

/// <summary>スキーマの一部に対する外部アセットの値とコレクション構造を定義する。</summary>
public sealed class InheritanceAsset(ObjectSchema schema)
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry[]> _structures = new(StringComparer.Ordinal);

    public ObjectSchema Schema { get; } = schema ?? throw new ArgumentNullException(nameof(schema));

    internal InheritanceAsset(ObjectSchema schema, OverrideStore entries) : this(schema)
    {
        _values = entries.Values;
        _structures = entries.Structures;
    }

    /// <summary>ルートのプロパティをスキーマ ID で取得する。</summary>
    public Node Field(string propertyId) => new Node(this, "", Schema).Field(propertyId);

    internal void AppendTo(AssetLayers layers)
    {
        foreach (var pair in _values)
            layers.Values.TryAdd(pair.Key, pair.Value);
        foreach (var pair in _structures)
        {
            layers.Structures.TryAdd(pair.Key, pair.Value);
            foreach (var entry in pair.Value)
                layers.Items.Add(InheritanceGraph.ItemPath(pair.Key, entry.Id));
        }
    }

    /// <summary>アセットが供給する値や構造をスキーマ上の一箇所に指定する。</summary>
    public sealed class Node
    {
        private readonly InheritanceAsset _asset;
        private readonly string _path;
        private readonly ValueSchema _schema;

        internal Node(InheritanceAsset asset, string path, ValueSchema schema)
        {
            _asset = asset;
            _path = path;
            _schema = schema;
        }

        /// <summary>入れ子のプロパティをスキーマ ID で取得する。</summary>
        public Node Field(string propertyId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(propertyId);
            if (_schema is not ObjectSchema schema)
                throw new InvalidOperationException("オブジェクトのプロパティを指定してください。");
            var field = schema.Properties.FirstOrDefault(property => property.Id == propertyId)
                ?? throw new KeyNotFoundException($"プロパティ ID '{propertyId}' は定義されていません。");
            return new(_asset, InheritanceGraph.FieldPath(_path, field.Id), field.Value);
        }

        /// <summary>リストや辞書の要素を安定 ID で取得する。</summary>
        public Node Element(Guid elementId)
        {
            ArgumentOutOfRangeException.ThrowIfEqual(elementId, Guid.Empty);
            var schema = _schema switch
            {
                ListSchema list => list.Element,
                DictionarySchema dictionary => dictionary.Value,
                _ => throw new InvalidOperationException("リストまたは辞書の要素を指定してください。")
            };
            return new(_asset, InheritanceGraph.ItemPath(_path, elementId), schema);
        }

        /// <summary>明示的な null を含むスカラー値を供給する。</summary>
        public void SetScalar(object? value)
        {
            if (_schema is not ScalarSchema scalar)
                throw new InvalidOperationException("スカラーを指定してください。");
            scalar.Validate(value);
            _asset._values[_path] = value;
        }

        /// <summary>リストの順序と要素 ID を供給する。空の場合は空リストを供給する。</summary>
        public void SetList(params Guid[] elementIds)
        {
            ArgumentNullException.ThrowIfNull(elementIds);
            if (_schema is not ListSchema)
                throw new InvalidOperationException("リストを指定してください。");
            var entries = elementIds.Select(id => new Entry(id, null)).ToArray();
            SetStructure(entries);
        }

        /// <summary>要素 ID とキーの組を列挙順に辞書の構造として供給する。</summary>
        public void SetDictionary<TKey>(IEnumerable<KeyValuePair<Guid, TKey>> elements) where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(elements);
            if (_schema is not DictionarySchema dictionary)
                throw new InvalidOperationException("辞書を指定してください。");
            if (dictionary.Key.Type != typeof(TKey))
                throw new ArgumentException("キー型がスキーマと一致しません。", nameof(elements));
            var entries = elements.Select(pair => new Entry(pair.Key, pair.Value)).ToArray();
            if (entries.Any(entry => entry.Key is null) || entries.Select(entry => entry.Key).Distinct().Count() != entries.Length)
                throw new ArgumentException("辞書のキーは null 以外の一意の値を指定してください。", nameof(elements));
            SetStructure(entries);
        }

        private void SetStructure(Entry[] entries)
        {
            var ids = new HashSet<Guid>();
            if (entries.Any(entry => entry.Id == Guid.Empty || !ids.Add(entry.Id)))
                throw new ArgumentException("各要素に空でない一意の ID を指定してください。");
            _asset._structures[_path] = entries;
        }
    }
}

internal sealed class AssetLayers
{
    internal Dictionary<string, object?> Values { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, Entry[]> Structures { get; } = new(StringComparer.Ordinal);
    internal HashSet<string> Items { get; } = new(StringComparer.Ordinal);
}
