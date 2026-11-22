namespace PropertyGraphKit.Core.Inheritance;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>継承を解決した現在の値を JSON に出力する。</summary>
public static class InheritanceJson
{
    private static readonly JsonSerializerOptions ScalarOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    /// <summary>現在の実効値を指定の JSON ライターに書き込む。</summary>
    /// <remarks>プロパティにはスキーマ上の名前を使用する。辞書はキー型を保つため key/value の配列として出力する。</remarks>
    public static void WriteEffective(Utf8JsonWriter writer, InheritableObject value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        WriteNode(writer, value.Graph.Nodes[value.Path]);
    }

    private static void WriteNode(Utf8JsonWriter writer, Effective node)
    {
        switch (node.Schema)
        {
            case ScalarSchema scalar:
                WriteScalar(writer, node.Scalar, scalar.Type);
                break;
            case ObjectSchema schema:
                writer.WriteStartObject();
                foreach (var property in schema.Properties)
                {
                    writer.WritePropertyName(property.Name);
                    WriteNode(writer, node.Fields[property.Id]);
                }
                writer.WriteEndObject();
                break;
            case ListSchema:
                writer.WriteStartArray();
                foreach (var entry in node.Entries)
                    WriteNode(writer, entry.Value);
                writer.WriteEndArray();
                break;
            case DictionarySchema dictionary:
                writer.WriteStartArray();
                foreach (var entry in node.Entries)
                {
                    writer.WriteStartObject();
                    writer.WritePropertyName("key");
                    WriteScalar(writer, entry.Identity.Key, dictionary.Key.Type);
                    writer.WritePropertyName("value");
                    WriteNode(writer, entry.Value);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                break;
            default:
                throw new InvalidOperationException("JSON 出力に対応していないスキーマです。");
        }
    }

    private static void WriteScalar(Utf8JsonWriter writer, object? value, Type type)
    {
        // CLR のネイティブ整数を JSON 数値に変換する。
        if (value is null)
            writer.WriteNullValue();
        else if (value is nint signed)
            writer.WriteNumberValue((long)signed);
        else if (value is nuint unsigned)
            writer.WriteNumberValue((ulong)unsigned);
        else
            JsonSerializer.Serialize(writer, value, type, ScalarOptions);
    }
}
