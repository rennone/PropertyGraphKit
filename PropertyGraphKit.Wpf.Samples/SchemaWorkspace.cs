using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PropertyGraphKit.Core;
using PropertyGraphKit.Core.Inheritance;

namespace PropertyGraphKit.Wpf.Samples;

/// <summary>外部定義で作った親子と、ウィンドウ内の共有編集履歴を管理する。</summary>
internal sealed class SchemaWorkspace : IDisposable
{
    private const string ParentReference = "prefab";
    private static readonly JsonSerializerOptions FileOptions = new()
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    private readonly JsonElement _definition;
    public Document Document { get; }
    public DynamicInheritableObject Parent { get; }
    public DynamicInheritableObject Child { get; }
    public IReadOnlyList<WorkspaceAsset> Assets { get; private set; } = [];

    private SchemaWorkspace(JsonElement definition, Document document,
        DynamicInheritableObject parent, DynamicInheritableObject child)
    {
        _definition = definition;
        Document = document;
        Parent = parent;
        Child = child;
    }

    public static SchemaWorkspace FromSchema(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var definition = json.RootElement.Clone();
        var schema = InheritanceSchemaJson.Read(definition);
        var document = new Document();
        var parent = new DynamicInheritableObject(schema, context: document.InheritanceContext);
        var child = new DynamicInheritableObject(schema, parent, document.InheritanceContext);
        return new SchemaWorkspace(definition, document, parent, child);
    }

    public static SchemaWorkspace Open(string path)
    {
        using var input = File.OpenRead(path);
        var saved = JsonSerializer.Deserialize<SavedWorkspace>(input, FileOptions)
            ?? throw new JsonException("保存データがありません。");
        if (saved.Parent.ParentReference is not null || saved.Child.ParentReference != ParentReference)
            throw new JsonException("保存データの親子関係が正しくありません。");
        ValidateEntries(saved.Parent);
        ValidateEntries(saved.Child);

        var schema = InheritanceSchemaJson.Read(saved.Definition);
        var assets = (saved.Assets ?? []).Select(entry => ReadAsset(entry, schema)).ToArray();
        var sources = assets.Select(asset => asset.Reference).ToArray();
        if (sources.Distinct(StringComparer.Ordinal).Count() != sources.Length
            || !saved.Child.AssetReferences.SequenceEqual(sources, StringComparer.Ordinal))
            throw new JsonException("保存された Asset の ID または優先順が編集状態と一致しません。");
        var sourcesById = assets.ToDictionary(asset => asset.Reference, StringComparer.Ordinal);
        var document = new Document();
        var parent = saved.Parent.Restore(
            _ => new DynamicInheritableObject(schema, context: document.InheritanceContext),
            decodeScalar: DecodeScalar);
        try
        {
            var child = saved.Child.Restore(
                source => new DynamicInheritableObject(schema, source, document.InheritanceContext),
                _ => parent, id => sourcesById[id].Asset, DecodeScalar);
            return new SchemaWorkspace(saved.Definition, document, parent, child) { Assets = assets };
        }
        catch
        {
            parent.Dispose();
            throw;
        }
    }

    public void AddAsset(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var saved = new SavedAsset(Guid.NewGuid(), Path.GetFileName(path), document.RootElement.Clone());
        SetAssets([.. Assets, ReadAsset(saved, Child.Schema)]);
    }

    public void RemoveAsset(int index)
    {
        var assets = Assets.ToList();
        assets.RemoveAt(index);
        SetAssets(assets.ToArray());
    }

    public void MoveAsset(int from, int to)
    {
        var assets = Assets.ToList();
        var asset = assets[from];
        assets.RemoveAt(from);
        assets.Insert(to, asset);
        SetAssets(assets.ToArray());
    }

    private void SetAssets(WorkspaceAsset[] assets)
    {
        Child.SetAssetSources(assets.Select(item => item.Asset).ToArray());
        Assets = assets;
    }

    private static WorkspaceAsset ReadAsset(SavedAsset saved, ObjectSchema schema)
    {
        if (saved is null || saved.Id == Guid.Empty || string.IsNullOrWhiteSpace(saved.Name))
            throw new JsonException("保存された Asset には空でない ID とファイル名を指定してください。");
        return new WorkspaceAsset(saved.Id, saved.Name, saved.Definition, InheritanceAssetJson.Read(saved.Definition, schema));
    }

    public void Save(string path)
    {
        var saved = new SavedWorkspace(_definition, InheritanceState.Capture(Parent),
            InheritanceState.Capture(Child, ParentReference, Assets.Select(asset => asset.Reference).ToArray()),
            Assets.Select(item => new SavedAsset(item.Id, item.Name, item.Definition)).ToArray());
        var target = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(target)!, $".{Guid.NewGuid():N}.tmp");

        // 出力が完了したファイルだけを保存先に移し、途中の書き込みで元データを壊さない。
        var created = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(output, saved, FileOptions);
            }
            File.Move(temp, target, overwrite: true);
            created = false;
        }
        finally
        {
            if (created)
                File.Delete(temp);
        }
    }

    private static void ValidateEntries(InheritanceState state)
    {
        static bool ContainsNull(IReadOnlyList<SavedScalar> values, IReadOnlyList<SavedStructure> structures)
            => values.Any(value => value is null)
                || structures.Any(structure => structure is null || structure.Elements.Any(element => element is null));

        if (ContainsNull(state.Values, state.Structures)
            || state.DetachedElements.Any(element => element is null || ContainsNull(element.Values, element.Structures)))
            throw new JsonException("保存された差分や要素の項目に null は指定できません。");
    }

    private static object? DecodeScalar(object value, Type type)
        => ((JsonElement)value).Deserialize(type, FileOptions);

    public void Dispose()
    {
        Child.Dispose();
        Parent.Dispose();
    }

    private sealed record SavedWorkspace(
        JsonElement Definition,
        InheritanceState Parent,
        InheritanceState Child,
        IReadOnlyList<SavedAsset>? Assets = null);

    private sealed record SavedAsset(Guid Id, string Name, JsonElement Definition);
}

/// <summary>子モデルで使用中の Asset と保存ファイル内での参照を保持する。</summary>
internal sealed record WorkspaceAsset(Guid Id, string Name, JsonElement Definition, InheritanceAsset Asset)
{
    public string Reference => Id.ToString("N");
}
