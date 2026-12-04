namespace PropertyGraphKit.Core.Inheritance;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>JSON のスキーマ定義から、動的継承モデルに渡すルートスキーマを構築する。</summary>
public static class InheritanceSchemaJson
{
    private static readonly IReadOnlyDictionary<string, Type> ScalarTypes = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        ["bool"] = typeof(bool),
        ["byte"] = typeof(byte),
        ["sbyte"] = typeof(sbyte),
        ["short"] = typeof(short),
        ["ushort"] = typeof(ushort),
        ["int"] = typeof(int),
        ["uint"] = typeof(uint),
        ["long"] = typeof(long),
        ["ulong"] = typeof(ulong),
        ["float"] = typeof(float),
        ["double"] = typeof(double),
        ["decimal"] = typeof(decimal),
        ["char"] = typeof(char),
        ["string"] = typeof(string),
        ["guid"] = typeof(Guid),
        ["dateTime"] = typeof(DateTime),
        ["dateTimeOffset"] = typeof(DateTimeOffset),
        ["timeSpan"] = typeof(TimeSpan)
    };

    private static readonly JsonSerializerOptions ScalarOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    /// <summary>JSON テキストに記載されたルートスキーマを取得する。</summary>
    public static ObjectSchema Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return Read(document.RootElement);
    }

    /// <summary>JSON のルート要素に記載されたルートスキーマを取得する。</summary>
    public static ObjectSchema Read(JsonElement definition)
    {
        var root = new Fields(definition, "$");
        root.Validate("root", "objects");
        var rootId = root.Text("root");
        var declarations = new Dictionary<string, Fields>(StringComparer.Ordinal);
        foreach (var entry in root.Array("objects"))
        {
            entry.Validate("id", "version", "properties");
            var id = entry.Text("id");
            if (!declarations.TryAdd(id, entry))
                throw Error(entry.Path + ".id", $"オブジェクト ID '{id}' が重複しています。");
        }

        return new Compiler(declarations).Build(rootId);
    }

    private sealed class Compiler(IReadOnlyDictionary<string, Fields> declarations)
    {
        // オブジェクト参照を展開した後も、JSON の既定と同じ深さに収める。
        private const int MaxDepth = 64;
        private readonly Dictionary<string, Compiled> _objects = new(StringComparer.Ordinal);
        private readonly HashSet<string> _resolving = new(StringComparer.Ordinal);

        public ObjectSchema Build(string rootId)
        {
            var root = ReadObject(rootId, "$.root", 1);
            foreach (var entry in declarations)
                ReadObject(entry.Key, entry.Value.Path, 1);
            return (ObjectSchema)root.Schema;
        }

        private Compiled ReadObject(string id, string path, int depth)
        {
            CheckDepth(depth, path);
            if (_objects.TryGetValue(id, out var cached))
            {
                CheckDepth(depth + cached.Height - 1, path);
                return cached;
            }
            if (!declarations.TryGetValue(id, out var declaration))
                throw Error(path, $"オブジェクト ID '{id}' は定義されていません。");
            if (!_resolving.Add(id))
                throw Error(path, $"オブジェクト ID '{id}' への循環参照があります。");

            var properties = new List<PropertySchema>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var version = declaration.PositiveInt("version", 1);
            var height = 1;
            foreach (var property in declaration.Array("properties"))
            {
                property.Validate("id", "name", "schema");
                var propertyId = property.Text("id");
                var name = property.Text("name");
                if (!ids.Add(propertyId))
                    throw Error(property.Path + ".id", $"プロパティ ID '{propertyId}' が重複しています。");
                if (!names.Add(name))
                    throw Error(property.Path + ".name", $"プロパティ名 '{name}' が重複しています。");
                var value = ReadValue(property.Child("schema"), depth + 1);
                properties.Add(new PropertySchema(propertyId, name, value.Schema));
                height = Math.Max(height, 1 + value.Height);
            }

            var current = new Compiled(new ObjectSchema(id, properties) { Version = version }, height);
            _objects.Add(id, current);
            _resolving.Remove(id);
            return current;
        }

        private Compiled ReadValue(Fields value, int depth)
        {
            CheckDepth(depth, value.Path);
            switch (value.Text("kind"))
            {
                case "scalar":
                    value.Validate("kind", "type", "nullable", "default");
                    return new Compiled(ReadScalar(value), 1);
                case "object":
                    value.Validate("kind", "id");
                    return ReadObject(value.Text("id"), value.Path + ".id", depth);
                case "list":
                    value.Validate("kind", "element");
                    var element = ReadValue(value.Child("element"), depth + 1);
                    return new Compiled(new ListSchema(element.Schema), element.Height + 1);
                case "dictionary":
                    value.Validate("kind", "key", "value");
                    var key = new ScalarSchema(ScalarType(value.Text("key"), value.Path + ".key"));
                    var mapValue = ReadValue(value.Child("value"), depth + 1);
                    return new Compiled(new DictionarySchema(key, mapValue.Schema), mapValue.Height + 1);
                default:
                    throw Error(value.Path + ".kind", "種別は scalar、object、list、dictionary のいずれかを指定してください。");
            }
        }

        private static void CheckDepth(int depth, string path)
        {
            if (depth > MaxDepth)
                throw Error(path, $"参照を解決したスキーマの深さは {MaxDepth} 以下にしてください。");
        }

        private readonly record struct Compiled(ValueSchema Schema, int Height);
    }

    private static ScalarSchema ReadScalar(Fields fields)
    {
        var type = ScalarType(fields.Text("type"), fields.Path + ".type");
        if (fields.Boolean("nullable") && type.IsValueType)
            type = typeof(Nullable<>).MakeGenericType(type);

        var defaultValue = fields.Optional("default");
        if (defaultValue.ValueKind == JsonValueKind.Undefined)
            return new ScalarSchema(type);

        var path = fields.Path + ".default";
        if (defaultValue.ValueKind == JsonValueKind.Null && type.IsValueType && Nullable.GetUnderlyingType(type) is null)
            throw Error(path, $"型 '{type.Name}' の既定値に null は指定できません。");
        try
        {
            return new ScalarSchema(type, defaultValue.Deserialize(type, ScalarOptions));
        }
        catch (JsonException error)
        {
            throw new JsonException($"型 '{type.Name}' に一致する既定値を指定してください。", path, null, null, error);
        }
    }

    private static Type ScalarType(string name, string path) => ScalarTypes.TryGetValue(name, out var type)
        ? type
        : throw Error(path, $"スカラー型 '{name}' は定義されていません。");

    private sealed class Fields
    {
        private readonly Dictionary<string, JsonElement> _members = new(StringComparer.Ordinal);
        public string Path { get; }

        public Fields(JsonElement node, string path)
        {
            Path = path;
            if (node.ValueKind != JsonValueKind.Object)
                throw Error(path, "JSON オブジェクトを指定してください。");
            foreach (var member in node.EnumerateObject())
                if (!_members.TryAdd(member.Name, member.Value))
                    throw Error(path + "." + member.Name, "同じ項目が複数あります。");
        }

        public void Validate(params string[] allowed)
        {
            foreach (var member in _members.Keys)
                if (!allowed.Contains(member))
                    throw Error(Path + "." + member, "未定義の項目です。");
        }

        public string Text(string name)
        {
            var value = Required(name);
            if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                throw Error(Path + "." + name, "空でない文字列を指定してください。");
            return value.GetString()!;
        }

        public bool Boolean(string name) => Optional(name).ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.False => false,
            JsonValueKind.True => true,
            _ => throw Error(Path + "." + name, "真偽値を指定してください。")
        };

        public int PositiveInt(string name, int defaultValue)
        {
            var value = Optional(name);
            if (value.ValueKind == JsonValueKind.Undefined)
                return defaultValue;
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number) || number < 1)
                throw Error(Path + "." + name, "1 以上の整数を指定してください。");
            return number;
        }

        public Fields Child(string name) => new(Required(name), Path + "." + name);

        public IEnumerable<Fields> Array(string name)
        {
            var path = Path + "." + name;
            var value = Required(name);
            if (value.ValueKind != JsonValueKind.Array)
                throw Error(path, "配列を指定してください。");
            var index = 0;
            foreach (var item in value.EnumerateArray())
                yield return new Fields(item, $"{path}[{index++}]");
        }

        public JsonElement Optional(string name) => _members.GetValueOrDefault(name);

        private JsonElement Required(string name) => _members.TryGetValue(name, out var element)
            ? element
            : throw Error(Path + "." + name, "必須の項目がありません。");
    }

    private static JsonException Error(string path, string message) => new(message, path, null, null);
}
