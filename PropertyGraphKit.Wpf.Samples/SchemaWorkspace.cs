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
        var document = new Document();
        var parent = saved.Parent.Restore(
            _ => new DynamicInheritableObject(schema, context: document.InheritanceContext),
            decodeScalar: DecodeScalar);
        try
        {
            var child = saved.Child.Restore(
                source => new DynamicInheritableObject(schema, source, document.InheritanceContext),
                _ => parent, decodeScalar: DecodeScalar);
            return new SchemaWorkspace(saved.Definition, document, parent, child);
        }
        catch
        {
            parent.Dispose();
            throw;
        }
    }

    public void Save(string path)
    {
        var saved = new SavedWorkspace(_definition, InheritanceState.Capture(Parent),
            InheritanceState.Capture(Child, ParentReference));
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
        InheritanceState Child);
}
