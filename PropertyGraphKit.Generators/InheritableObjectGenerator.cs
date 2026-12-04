namespace PropertyGraphKit.Generators;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

/// <summary>partial プロパティを既存のランタイム継承コアへ接続する。</summary>
[Generator(LanguageNames.CSharp)]
public sealed class InheritableObjectGenerator : IIncrementalGenerator
{
    private const string Runtime = "global::PropertyGraphKit.Core.Inheritance.";
    private const string Marker = "PropertyGraphKit.Core.Inheritance.InheritableAttribute";
    private const string PropertyMarker = "PropertyGraphKit.Core.Inheritance.InheritablePropertyAttribute";
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static readonly DiagnosticDescriptor InvalidClass = Rule("PGK001", "生成対象のクラス宣言が不正です");
    private static readonly DiagnosticDescriptor InvalidProperty = Rule("PGK002", "生成対象のプロパティ宣言が不正です");
    private static readonly DiagnosticDescriptor UnsupportedType = Rule("PGK003", "プロパティの型に対応していません");
    private static readonly DiagnosticDescriptor InvalidMetadata = Rule("PGK004", "スキーマの識別子、バージョン、または既定値が不正です");
    private static readonly DiagnosticDescriptor RecursiveSchema = Rule("PGK005", "循環するスキーマは生成できません");

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var classes = context.SyntaxProvider.ForAttributeWithMetadataName(Marker,
            static (node, _) => node is TypeDeclarationSyntax,
            static (source, _) => (INamedTypeSymbol)source.TargetSymbol);
        context.RegisterSourceOutput(classes.Collect().Combine(context.CompilationProvider),
            static (output, input) => Generate(output, input.Left, input.Right));
    }

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "PropertyGraphKit", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static void Generate(SourceProductionContext output, ImmutableArray<INamedTypeSymbol> symbols, Compilation compilation)
    {
        var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var symbol in symbols)
        {
            output.CancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(symbol)) continue;
            var valid = ValidateClass(output, symbol);
            var properties = new List<PropertyModel>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in symbol.GetMembers().OfType<IPropertySymbol>().OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                var syntax = property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(output.CancellationToken) as PropertyDeclarationSyntax;
                if (syntax is null) continue;
                if (!syntax.Modifiers.Any(SyntaxKind.PartialKeyword))
                {
                    // 通常の自動プロパティは捕捉できないため、追跡対象から黙って除外しない。
                    if (Attribute(property, PropertyMarker) is not null || syntax.AccessorList?.Accessors.All(a => a.Body is null && a.ExpressionBody is null) == true)
                        valid &= Error(output, InvalidProperty, property, "継承するプロパティには partial を付けてください。計算プロパティは明示的な本体を記述してください。");
                    continue;
                }
                var model = BuildProperty(output, compilation, property, syntax);
                if (model is null) { valid = false; continue; }
                if (!ids.Add(model.Id)) valid &= Error(output, InvalidMetadata, property, $"プロパティ ID '{model.Id}' が重複しています。");
                properties.Add(model);
            }

            var marker = Attribute(symbol, Marker);
            var schemaId = marker?.ConstructorArguments.FirstOrDefault().Value as string ?? symbol.ToDisplayString();
            var schemaVersion = marker?.NamedArguments.FirstOrDefault(argument => argument.Key == "Version").Value.Value
                is int declaredVersion ? declaredVersion : 1;
            if (string.IsNullOrWhiteSpace(schemaId)) valid &= Error(output, InvalidMetadata, symbol, "スキーマ ID は空にできません。");
            if (schemaVersion < 1) valid &= Error(output, InvalidMetadata, symbol, "スキーマのバージョンは 1 以上にしてください。");
            if (HasCycle(symbol, new HashSet<ISymbol>(SymbolEqualityComparer.Default)))
                valid &= Error(output, RecursiveSchema, symbol, "オブジェクトのプロパティ型に循環参照があります。現行コアは有限のスキーマツリーを必要とします。");
            if (!valid) continue;

            // 完全修飾名を固定長に変換し、名前空間が長くてもファイル名の制限を超えない。
            using (var hash = SHA256.Create())
            {
                var hint = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(symbol.ToDisplayString()))).Replace("-", "");
                output.AddSource("Inheritance." + hint + ".g.cs", SourceText.From(Render(symbol, schemaId, schemaVersion, properties), Encoding.UTF8));
            }
        }
    }

    private static bool ValidateClass(SourceProductionContext output, INamedTypeSymbol type)
    {
        var declarations = type.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).ToArray();
        if (type.TypeKind != TypeKind.Class || type.IsRecord || type.IsAbstract || type.IsStatic || type.Arity != 0
            || type.ContainingType is not null || declarations.Any(d => d is not ClassDeclarationSyntax c
                || !c.Modifiers.Any(SyntaxKind.PartialKeyword) || c.Modifiers.Any(SyntaxKind.FileKeyword) || c.ParameterList is not null)
            || type.BaseType?.ToDisplayString() != "PropertyGraphKit.Core.Inheritance.InheritableObject")
            return Error(output, InvalidClass, type, "InheritableObject を直接継承する、トップレベルの非ジェネリック partial class を宣言してください。abstract、record、file、プライマリコンストラクターには対応していません。");
        if (type.InstanceConstructors.Any(c => !c.IsImplicitlyDeclared) || type.GetMembers("Definition").Length != 0)
            return Error(output, InvalidClass, type, "コンストラクターと Definition は自動生成されるため、手動では宣言しないでください。");
        return true;
    }

    private static PropertyModel? BuildProperty(SourceProductionContext output, Compilation compilation, IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        if (property.IsStatic || property.IsIndexer || property.ReturnsByRef || property.ReturnsByRefReadonly
            || syntax.Initializer is not null || syntax.ExpressionBody is not null || syntax.AccessorList is null
            || syntax.AccessorList.Accessors.Any(a => a.Body is not null || a.ExpressionBody is not null)
            || property.GetMethod is null || syntax.Modifiers.Any(m => m.IsKind(SyntaxKind.AbstractKeyword)
                || m.IsKind(SyntaxKind.VirtualKeyword) || m.IsKind(SyntaxKind.OverrideKeyword) || m.IsKind(SyntaxKind.RequiredKeyword)
                || m.IsKind(SyntaxKind.NewKeyword) || m.IsKind(SyntaxKind.ExternKeyword))
            || property.ContainingType.BaseType!.GetMembers(property.Name).Length != 0 || property.Name == "Definition")
        {
            Error(output, InvalidProperty, property, "本体・初期化子を持たないインスタンス partial プロパティを宣言してください。既定値には DefaultValue 属性を使用し、基底クラスのメンバー名と重複させないでください。");
            return null;
        }
        var schema = SchemaExpression(property.Type);
        if (schema is null)
        {
            Error(output, UnsupportedType, property, $"型 '{property.Type}' は未対応です。不変スカラー、生成対象のオブジェクト、またはそれらを要素とする InheritableList / InheritableDictionary を使用してください。複合型の null 許容宣言には対応していません。");
            return null;
        }
        var isList = IsCollection(property.Type, "InheritableList", 1);
        var isMap = IsCollection(property.Type, "InheritableDictionary", 2);
        if ((isList || isMap) && property.SetMethod is not null)
        {
            Error(output, InvalidProperty, property, "コレクションは getter のみ宣言し、Add / Remove 等の専用 API から編集してください。");
            return null;
        }

        var marker = Attribute(property, PropertyMarker);
        var id = marker is null ? property.Name : marker.ConstructorArguments.FirstOrDefault().Value as string;
        if (string.IsNullOrWhiteSpace(id))
        {
            Error(output, InvalidMetadata, property, "プロパティ ID は空にできません。");
            return null;
        }

        var defaultValue = Attribute(property, "System.ComponentModel.DefaultValueAttribute");
        if (defaultValue is not null)
        {
            if (!IsScalar(property.Type) || defaultValue.ConstructorArguments.Length != 1
                || !CanAssignDefault(compilation, property.Type, defaultValue.ConstructorArguments[0]))
            {
                Error(output, InvalidMetadata, property, "DefaultValue には、スカラー型へ暗黙変換できる単一の定数を指定してください。型と文字列を指定する形式には対応していません。");
                return null;
            }
            var value = defaultValue.ConstructorArguments[0];
            schema = $"new {Runtime}ScalarSchema(typeof({TypeOf(property.Type)}), ({Display(property.Type)})({value.ToCSharpString()}))";
        }

        var getter = isList
            ? $"base.GetList<{Display(((INamedTypeSymbol)property.Type).TypeArguments[0])}>({Literal(property.Name)})"
            : isMap
                ? $"base.GetDictionary<{string.Join(", ", ((INamedTypeSymbol)property.Type).TypeArguments.Select(Display))}>({Literal(property.Name)})"
                : $"base.Get<{Display(property.Type)}>({Literal(property.Name)})";
        return new PropertyModel(property, syntax, id!, schema, getter);
    }

    private static bool CanAssignDefault(Compilation compilation, ITypeSymbol target, TypedConstant value)
    {
        if (value.IsNull) return target.IsReferenceType || IsNullable(target);
        return value.Type is not null && compilation.ClassifyCommonConversion(value.Type, Unwrap(target)).IsImplicit;
    }

    private static string? SchemaExpression(ITypeSymbol type)
    {
        if (IsScalar(type)) return $"new {Runtime}ScalarSchema(typeof({TypeOf(type)}))";
        if (type.NullableAnnotation == NullableAnnotation.Annotated) return null;
        if (Attribute(type, Marker) is not null) return Display(type) + ".Definition";
        if (type is not INamedTypeSymbol named) return null;
        if (IsCollection(type, "InheritableList", 1))
        {
            var item = SchemaExpression(named.TypeArguments[0]);
            return item is null ? null : $"new {Runtime}ListSchema({item})";
        }
        if (IsCollection(type, "InheritableDictionary", 2))
        {
            var key = named.TypeArguments[0];
            var value = SchemaExpression(named.TypeArguments[1]);
            return !IsScalar(key) || key.NullableAnnotation == NullableAnnotation.Annotated || IsNullable(key) || value is null
                ? null : $"new {Runtime}DictionarySchema(new {Runtime}ScalarSchema(typeof({TypeOf(key)})), {value})";
        }
        return null;
    }

    private static bool IsCollection(ITypeSymbol type, string name, int arity) => type is INamedTypeSymbol named
        && named.Name == name && named.Arity == arity && named.ContainingNamespace.ToDisplayString() == "PropertyGraphKit.Core.Inheritance";

    private static bool IsNullable(ITypeSymbol type) => type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
    private static ITypeSymbol Unwrap(ITypeSymbol type) => IsNullable(type) ? ((INamedTypeSymbol)type).TypeArguments[0] : type;

    private static bool IsScalar(ITypeSymbol type)
    {
        type = Unwrap(type);
        if (type.TypeKind == TypeKind.Enum) return true;
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean: case SpecialType.System_Byte: case SpecialType.System_SByte:
            case SpecialType.System_Char: case SpecialType.System_Int16: case SpecialType.System_UInt16:
            case SpecialType.System_Int32: case SpecialType.System_UInt32: case SpecialType.System_Int64:
            case SpecialType.System_UInt64: case SpecialType.System_Single: case SpecialType.System_Double:
            case SpecialType.System_Decimal: case SpecialType.System_String: case SpecialType.System_IntPtr:
            case SpecialType.System_UIntPtr: return true;
        }
        var name = type.ToDisplayString();
        return name == "System.Guid" || name == "System.DateTime" || name == "System.DateTimeOffset" || name == "System.TimeSpan";
    }

    private static bool HasCycle(INamedTypeSymbol type, HashSet<ISymbol> ancestors)
    {
        if (!ancestors.Add(type)) return true;
        foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
        {
            if (!property.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is PropertyDeclarationSyntax p && p.Modifiers.Any(SyntaxKind.PartialKeyword))) continue;
            var target = property.Type;
            while (IsCollection(target, "InheritableList", 1) || IsCollection(target, "InheritableDictionary", 2))
                target = ((INamedTypeSymbol)target).TypeArguments.Last();
            if (target is INamedTypeSymbol child && Attribute(child, Marker) is not null && HasCycle(child, ancestors)) return true;
        }
        ancestors.Remove(type);
        return false;
    }

    private static string Render(INamedTypeSymbol type, string schemaId, int schemaVersion, List<PropertyModel> properties)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
        if (!type.ContainingNamespace.IsGlobalNamespace) source.Append("namespace ").Append(type.ContainingNamespace.ToDisplayString()).Append(";\n\n");
        source.Append(type.DeclaredAccessibility == Accessibility.Public ? "public" : "internal")
            .Append(" partial class @").Append(type.Name).Append("\n{\n")
            .Append("    /// <summary>生成されたクラスと動的オブジェクトで共有するスキーマ。</summary>\n")
            .Append("    public static ").Append(Runtime).Append("ObjectSchema Definition { get; } = new(\n        ")
            .Append(Literal(schemaId)).Append(", new ").Append(Runtime).Append("PropertySchema[]\n        {\n");
        foreach (var p in properties)
            source.Append("            new(").Append(Literal(p.Id)).Append(", ").Append(Literal(p.Symbol.Name)).Append(", ").Append(p.Schema).Append("),\n");
        source.Append("        }, static () => new @").Append(type.Name).Append("())");
        if (schemaVersion != 1)
            source.Append(" { Version = ").Append(schemaVersion.ToString(CultureInfo.InvariantCulture)).Append(" }");
        source.Append(";\n\n")
            .Append("    /// <summary>継承元を持たないオブジェクトを生成する。</summary>\n")
            .Append("    public @").Append(type.Name).Append("() : this(null, null) { }\n\n")
            .Append("    /// <summary>継承元と、必要なら共有する編集コンテキストを指定する。</summary>\n")
            .Append("    public @").Append(type.Name).Append('(').Append(Display(type)).Append("? parent, ")
            .Append(Runtime).Append("InheritanceContext? context = null)\n        : base(Definition, parent, context) { }\n");
        foreach (var p in properties)
        {
            // 定義側の可視性とアクセサー修飾子をそのまま維持する。
            source.Append("\n    ").Append(string.Join(" ", p.Syntax.Modifiers.Select(m => m.Text))).Append(' ')
                .Append(Display(p.Symbol.Type)).Append(" @").Append(p.Symbol.Name).Append("\n    {\n");
            foreach (var accessor in p.Syntax.AccessorList!.Accessors)
            {
                source.Append("        ").Append(string.Join(" ", accessor.Modifiers.Select(m => m.Text)));
                if (accessor.Modifiers.Count > 0) source.Append(' ');
                source.Append(accessor.Keyword.Text).Append(" => ");
                if (accessor.IsKind(SyntaxKind.GetAccessorDeclaration)) source.Append(p.Getter);
                else source.Append("base.Set<").Append(Display(p.Symbol.Type)).Append(">(value, ").Append(Literal(p.Symbol.Name)).Append(')');
                source.Append(";\n");
            }
            source.Append("    }\n");
        }
        return source.Append("}\n").ToString();
    }

    private static string Display(ITypeSymbol type) => type.ToDisplayString(TypeFormat);
    private static string TypeOf(ITypeSymbol type) => Display(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated));
    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);
    private static AttributeData? Attribute(ISymbol symbol, string name) => symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == name);
    private static bool Error(SourceProductionContext context, DiagnosticDescriptor rule, ISymbol symbol, string message)
    {
        context.ReportDiagnostic(Diagnostic.Create(rule, symbol.Locations.FirstOrDefault(), message));
        return false;
    }

    private sealed class PropertyModel
    {
        internal IPropertySymbol Symbol { get; }
        internal PropertyDeclarationSyntax Syntax { get; }
        internal string Id { get; }
        internal string Schema { get; }
        internal string Getter { get; }
        internal PropertyModel(IPropertySymbol symbol, PropertyDeclarationSyntax syntax, string id, string schema, string getter)
        { Symbol = symbol; Syntax = syntax; Id = id; Schema = schema; Getter = getter; }
    }
}
