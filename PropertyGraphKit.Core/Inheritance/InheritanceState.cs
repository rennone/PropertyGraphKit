namespace PropertyGraphKit.Core.Inheritance;

/// <summary>プロパティ ID と要素 ID で指定したスカラー値。null も明示的な値として保存する。</summary>
public sealed record SavedScalar(string Path, object? Value);

/// <summary>コレクション内の要素 ID と辞書キー。リストの場合は Key が null になる。</summary>
public sealed record SavedElement(Guid Id, object? Key);

/// <summary>コレクションの構造と要素の順序。空の一覧も構造の指定になる。</summary>
public sealed record SavedStructure(string Path, IReadOnlyList<SavedElement> Elements);

/// <summary>上流から消えた要素が保持していた実効値と構造。</summary>
public sealed record SavedDetachedElement(string Path, IReadOnlyList<SavedScalar> Values,
    IReadOnlyList<SavedStructure> Structures);

/// <summary>再編集に必要なルートの差分と、アプリケーションが管理する継承元の参照。</summary>
public sealed record InheritanceState(string SchemaId, string? ParentReference, IReadOnlyList<string> AssetReferences,
    IReadOnlyList<SavedScalar> Values, IReadOnlyList<SavedStructure> Structures,
    IReadOnlyList<SavedDetachedElement> DetachedElements)
{
    /// <summary>継承元の参照を指定し、現在の差分を履歴に触れずに取得する。</summary>
    public static InheritanceState Capture(InheritableObject model, string? parentReference = null,
        IReadOnlyList<string>? assetReferences = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.Path.Length != 0)
            throw new ArgumentException("ルートオブジェクトを指定してください。", nameof(model));
        var graph = model.Graph;
        var assets = assetReferences?.ToArray() ?? [];
        ValidateReferences(parentReference, assets);
        if ((parentReference is null) != (graph.Parent is null))
            throw new ArgumentException("モデルに設定した親の有無と参照を一致させてください。", nameof(parentReference));
        if (assets.Length != graph.AssetSourceCount)
            throw new ArgumentException("モデルに設定した順にすべてのアセット参照を指定してください。", nameof(assetReferences));

        var store = graph.CaptureOverrides();
        return new(model.Schema.Id, parentReference, assets, SaveValues(store), SaveStructures(store),
            store.Detached.Select(pair => SaveDetached(pair.Key, pair.Value)).ToArray());
    }

    /// <summary>解決した親で新しいルートを生成し、アセットと差分を復元する。</summary>
    /// <remarks>ファクトリは新規ルートを返す。復号が必要なら、保存値とスキーマの CLR 型を受け取る変換を渡す。</remarks>
    public T Restore<T>(Func<InheritableObject?, T> createRoot,
        Func<string, InheritableObject>? resolveParent = null, Func<string, InheritanceAsset>? resolveAsset = null,
        Func<object, Type, object?>? decodeScalar = null) where T : InheritableObject
    {
        ArgumentNullException.ThrowIfNull(createRoot);
        var references = AssetReferences.ToArray();
        ValidateReferences(ParentReference, references);
        var parent = ParentReference is { } reference
            ? resolveParent?.Invoke(reference) ?? throw InvalidState($"親 '{reference}' を解決できません。")
            : null;
        var assets = references.Select(id => resolveAsset?.Invoke(id)
            ?? throw InvalidState($"アセット '{id}' を解決できません。")).ToArray();

        var model = createRoot(parent) ?? throw InvalidState("ファクトリはルートを生成してください。");
        if (ReferenceEquals(model, parent) || model.Path.Length != 0)
            throw InvalidState("ファクトリは新規のルートを生成してください。");
        try
        {
            if (!ReferenceEquals(model.Graph.Parent, parent?.Graph) || model.Schema.Id != SchemaId)
                throw InvalidState("復元先のスキーマ ID と親を保存状態に一致させてください。");
            var store = ReadOverrides(model.Schema, Values, Structures, decodeScalar);
            foreach (var detached in DetachedElements)
            {
                var lastSegment = detached.Path.LastIndexOf('/');
                var schema = ResolveSchema(model.Schema, detached.Path);
                if (!detached.Path.AsSpan(lastSegment + 1).StartsWith("e:", StringComparison.Ordinal))
                    throw InvalidState("退避値はコレクション要素を指定してください。");
                var saved = ReadOverrides(model.Schema, detached.Values, detached.Structures, decodeScalar);
                var value = ReadDetached(schema, detached.Path, saved);
                if (saved.Values.Count != 0 || saved.Structures.Count != 0 || !store.Detached.TryAdd(detached.Path, value))
                    throw InvalidState($"退避値 '{detached.Path}' に重複した項目があるか、構造外の値があります。");
            }
            model.Graph.RestoreState(store, assets);
            return model;
        }
        catch
        {
            model.Dispose();
            throw;
        }
    }

    private static SavedScalar[] SaveValues(OverrideStore store)
        => store.Values.Select(pair => new SavedScalar(pair.Key, pair.Value)).ToArray();

    private static SavedStructure[] SaveStructures(OverrideStore store)
        => store.Structures.Select(pair => new SavedStructure(pair.Key,
            pair.Value.Select(entry => new SavedElement(entry.Id, entry.Key)).ToArray())).ToArray();

    private static SavedDetachedElement SaveDetached(string path, Effective node)
    {
        var store = new OverrideStore();
        void Visit(string currentPath, Effective current)
        {
            switch (current.Schema)
            {
                case ScalarSchema:
                    store.Values.Add(currentPath, current.Scalar);
                    break;
                case ObjectSchema:
                    foreach (var field in current.Fields)
                        Visit(InheritanceGraph.FieldPath(currentPath, field.Key), field.Value);
                    break;
                default:
                    store.Structures.Add(currentPath, current.Entries.Select(entry => entry.Identity).ToArray());
                    foreach (var item in current.Entries)
                        Visit(InheritanceGraph.ItemPath(currentPath, item.Identity.Id), item.Value);
                    break;
            }
        }
        Visit(path, node);
        return new(path, SaveValues(store), SaveStructures(store));
    }

    private static OverrideStore ReadOverrides(ObjectSchema root, IReadOnlyList<SavedScalar> values,
        IReadOnlyList<SavedStructure> structures, Func<object, Type, object?>? decode)
    {
        var store = new OverrideStore();
        foreach (var scalar in values)
        {
            if (ResolveSchema(root, scalar.Path) is not ScalarSchema schema)
                throw InvalidState($"'{scalar.Path}' はスカラーではありません。");
            if (!store.Values.TryAdd(scalar.Path, ReadScalar(schema, scalar.Value, decode)))
                throw InvalidState($"スカラー '{scalar.Path}' が重複しています。");
        }
        foreach (var structure in structures)
        {
            var schema = ResolveSchema(root, structure.Path);
            _ = ElementSchema(schema);
            var ids = new HashSet<Guid>();
            var keys = new HashSet<object>();
            var entries = new List<Entry>();
            foreach (var element in structure.Elements)
            {
                if (element.Id == Guid.Empty || !ids.Add(element.Id))
                    throw InvalidState($"'{structure.Path}' の要素 ID は空にせず一意にしてください。");
                var key = schema is DictionarySchema map ? ReadScalar(map.Key, element.Key, decode) : element.Key;
                if (schema is DictionarySchema ? key is null || !keys.Add(key) : key is not null)
                    throw InvalidState($"'{structure.Path}' のキーがコレクションの定義と一致しません。");
                entries.Add(new Entry(element.Id, key));
            }
            if (!store.Structures.TryAdd(structure.Path, entries.ToArray()))
                throw InvalidState($"構造 '{structure.Path}' が重複しています。");
        }
        return store;
    }

    private static Effective ReadDetached(ValueSchema schema, string path, OverrideStore saved)
    {
        var fields = new Dictionary<string, Effective>();
        if (schema is ObjectSchema obj)
        {
            foreach (var field in obj.Properties)
                fields.Add(field.Id, ReadDetached(field.Value, InheritanceGraph.FieldPath(path, field.Id), saved));
            return new(schema, null, fields, []);
        }
        if (schema is ScalarSchema)
        {
            if (!saved.Values.Remove(path, out var value))
                throw InvalidState($"退避値 '{path}' がありません。");
            return new(schema, value, fields, []);
        }

        if (!saved.Structures.Remove(path, out var entries))
            throw InvalidState($"退避した構造 '{path}' がありません。");
        var element = ElementSchema(schema);
        return new(schema, null, fields, entries.Select(entry =>
            new EffectiveEntry(entry, ReadDetached(element, InheritanceGraph.ItemPath(path, entry.Id), saved))).ToArray());
    }

    private static ValueSchema ResolveSchema(ObjectSchema root, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.StartsWith('/'))
            throw InvalidState($"'{path}' はプロパティのパスではありません。");
        ValueSchema schema = root;
        foreach (var part in path[1..].Split('/'))
        {
            if (schema is ObjectSchema obj && part.StartsWith("p:", StringComparison.Ordinal))
            {
                var field = obj.Properties.FirstOrDefault(p => InheritanceGraph.FieldPath("", p.Id).AsSpan(1).SequenceEqual(part));
                schema = field?.Value ?? throw InvalidState($"'{path}' のプロパティ ID が見つかりません。");
            }
            else if (part.StartsWith("e:", StringComparison.Ordinal)
                && Guid.TryParseExact(part.AsSpan(2), "N", out var id) && id != Guid.Empty
                && InheritanceGraph.ItemPath("", id).AsSpan(1).SequenceEqual(part))
            {
                schema = ElementSchema(schema);
            }
            else
            {
                throw InvalidState($"'{path}' はスキーマと一致しません。");
            }
        }
        return schema;
    }

    private static ValueSchema ElementSchema(ValueSchema schema) => schema switch
    {
        ListSchema list => list.Element,
        DictionarySchema map => map.Value,
        _ => throw InvalidState("コレクションのパスを指定してください。")
    };

    private static object? ReadScalar(ScalarSchema schema, object? input, Func<object, Type, object?>? decode)
    {
        var value = input is not null && decode is not null ? decode(input, schema.Type) : input;
        schema.Validate(value);
        return value;
    }

    private static void ValidateReferences(string? parent, IReadOnlyList<string> assets)
    {
        if (parent is not null && string.IsNullOrWhiteSpace(parent))
            throw InvalidState("親の参照は空にできません。");
        if (assets.Any(string.IsNullOrWhiteSpace))
            throw InvalidState("アセットの参照は空にできません。");
    }

    private static ArgumentException InvalidState(string message) => new(message);
}
