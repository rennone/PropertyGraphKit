namespace PropertyGraphKit.Core.Inheritance;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>外部の JSON から指定スキーマへの Asset を読み込む。</summary>
public static class InheritanceAssetJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    /// <summary>JSON テキストを Asset に変換する。</summary>
    public static InheritanceAsset Parse(string json, ObjectSchema schema)
    {
        using var document = JsonDocument.Parse(json);
        return Read(document.RootElement, schema);
    }

    /// <summary>JSON のルート要素を Asset に変換する。</summary>
    public static InheritanceAsset Read(JsonElement definition, ObjectSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var data = definition.Deserialize<AssetDefinition>(Options)
            ?? throw new JsonException("Asset の定義を指定してください。");
        if (data.SchemaId != schema.Id || data.SchemaVersion != schema.Version)
            throw new JsonException("Asset のスキーマ ID とバージョンが対象の定義に一致しません。");

        var values = data.Values ?? [];
        var structures = data.Structures ?? [];
        if (values.Any(item => item is null) || structures.Any(item => item is null
            || item.Elements.Any(element => element is null)))
            throw new JsonException("Asset の値、構造、要素の項目にはオブジェクトを指定してください。");

        try
        {
            var entries = InheritanceState.ReadOverrides(schema, values, structures,
                (value, type) => ((JsonElement)value).Deserialize(type, Options));
            return new InheritanceAsset(schema, entries);
        }
        catch (ArgumentException error)
        {
            throw new JsonException(error.Message, error);
        }
    }

    private sealed record AssetDefinition(string SchemaId, int SchemaVersion,
        IReadOnlyList<SavedScalar>? Values = null, IReadOnlyList<SavedStructure>? Structures = null);
}
