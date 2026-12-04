namespace PropertyGraphKit.Generators.Test;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

public sealed class GeneratorTests
{
    private const string Header = "using PropertyGraphKit.Core.Inheritance; using System.ComponentModel;\n";
    private static readonly MetadataReference[] References = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator).Append(typeof(InheritableObject).Assembly.Location)
        .Append(typeof(System.ComponentModel.DefaultValueAttribute).Assembly.Location)
        .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => MetadataReference.CreateFromFile(path)).ToArray();

    [Fact]
    public void プロパティの実装とスキーマとコンストラクターを生成してコンパイルできる()
    {
        // Arrange（準備）
        const string source = """
            namespace Example;
            [Inheritable("example.model")]
            public sealed partial class Model : InheritableObject
            {
                [InheritableProperty("stable-score"), DefaultValue(42)]
                public partial int Score { get; set; }
                [DefaultValue("name")]
                public partial string? Name { get; private set; }
                public partial InheritableList<int> Numbers { get; }
                public partial InheritableDictionary<string, int> Map { get; }
            }
            """;

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Empty(result.Errors);
        Assert.Contains("stable-score", result.Code);
        Assert.Contains("example.model", result.Code);
        Assert.Contains("private set => base.Set", result.Code);
        Assert.Contains("static () => new @Model()", result.Code);
    }

    [Fact]
    public void 名前空間のないクラスとキーワードを含む名前でもコンパイルできる()
    {
        // Arrange（準備）
        const string source = """
            [Inheritable] public partial class @class : InheritableObject
            {
                public partial int @event { get; init; }
            }
            """;

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Empty(result.Errors);
        Assert.Contains("@event", result.Code);
        Assert.Contains("init => base.Set", result.Code);
    }

    [Fact]
    public void 列挙型とヌル許容値型と数値変換の既定値を生成できる()
    {
        // Arrange（準備）
        const string source = """
            public enum Mode { First, Second }
            [Inheritable] public partial class Model : InheritableObject
            {
                [DefaultValue(Mode.Second)] public partial Mode Mode { get; set; }
                [DefaultValue(null)] public partial int? Optional { get; set; }
                [DefaultValue(7)] public partial long Count { get; set; }
                public partial System.Guid Id { get; set; }
            }
            """;

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void 同名のクラスが別の名前空間にあっても生成ファイル名が衝突しない()
    {
        // Arrange（準備）
        const string source = """
            namespace A { [Inheritable] public partial class Model : InheritableObject { public partial int A { get; set; } } }
            namespace B { [Inheritable] public partial class Model : InheritableObject { public partial int B { get; set; } } }
            """;

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.GeneratedCount);
    }

    [Fact]
    public void 非対応のクラス宣言には診断を出す()
    {
        // Arrange（準備）
        const string source = "[Inheritable] public class Model : InheritableObject { }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Contains(result.Errors, error => error.Id == "PGK001");
        Assert.Equal(0, result.GeneratedCount);
    }

    [Fact]
    public void 通常の自動プロパティを継承対象として黙って無視しない()
    {
        // Arrange（準備）
        const string source = "[Inheritable] public partial class Model : InheritableObject { public int Value { get; set; } }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Contains(result.Errors, error => error.Id == "PGK002");
    }

    [Fact]
    public void コレクション全体の代入を診断で拒否する()
    {
        // Arrange（準備）
        const string source = "[Inheritable] public partial class Model : InheritableObject { public partial InheritableList<int> Values { get; set; } }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Contains(result.Errors, error => error.Id == "PGK002");
    }

    [Fact]
    public void 未対応の可変オブジェクト型を診断で拒否する()
    {
        // Arrange（準備）
        const string source = "[Inheritable] public partial class Model : InheritableObject { public partial System.Collections.Generic.List<int> Values { get; } }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Contains(result.Errors, error => error.Id == "PGK003");
    }

    [Fact]
    public void 重複するプロパティ識別子を診断で拒否する()
    {
        // Arrange（準備）
        const string source = """
            [Inheritable] public partial class Model : InheritableObject
            {
                [InheritableProperty("same")] public partial int A { get; set; }
                [InheritableProperty("same")] public partial int B { get; set; }
            }
            """;

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Contains(result.Errors, error => error.Id == "PGK004");
    }

    [Fact]
    public void プロパティ型と一致しない既定値を診断で拒否する()
    {
        // Arrange（準備）
        const string source = "[Inheritable] public partial class Model : InheritableObject { [DefaultValue(\"bad\")] public partial int Value { get; set; } }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Contains(result.Errors, error => error.Id == "PGK004");
    }

    [Fact]
    public void 正でないスキーマのバージョンを診断で拒否する()
    {
        // Arrange（準備）
        const string source = "[Inheritable(Version = 0)] public partial class Model : InheritableObject { }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Contains(result.Errors, error => error.Id == "PGK004");
        Assert.Equal(0, result.GeneratedCount);
    }

    [Fact]
    public void コレクションを経由する循環参照を診断で拒否する()
    {
        // Arrange（準備）
        const string source = """
            [Inheritable] public partial class A : InheritableObject { public partial InheritableList<B> Values { get; } }
            [Inheritable] public partial class B : InheritableObject { public partial A Owner { get; } }
            """;

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Equal(2, result.Errors.Count(error => error.Id == "PGK005"));
        Assert.Equal(0, result.GeneratedCount);
    }

    [Fact]
    public void 空のスキーマと通常の計算プロパティを持つクラスを生成できる()
    {
        // Arrange（準備）
        const string source = "[Inheritable] public partial class Model : InheritableObject { public int Calculated => 1; }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.GeneratedCount);
    }

    [Fact]
    public void 長い完全修飾名でも生成ファイル名がファイルシステムの制限内に収まる()
    {
        // Arrange（準備）
        var source = "namespace " + new string('N', 80)
            + "; [Inheritable] public partial class Model : InheritableObject { public partial int A { get; set; } }";

        // Act（実行）
        var result = Generate(source);

        // Assert（検証）
        Assert.Empty(result.Errors);
        Assert.All(result.HintNames, name => Assert.True(name.Length <= 200, $"生成ファイル名が長すぎます: {name.Length} 文字"));
    }

    private static GenerationResult Generate(string source)
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview);
        var input = CSharpCompilation.Create("GeneratorValidation", new[] { CSharpSyntaxTree.ParseText(Header + source, options) },
            References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new InheritableObjectGenerator().AsSourceGenerator() }, parseOptions: options);
        driver = driver.RunGeneratorsAndUpdateCompilation(input, out var output, out var generatorDiagnostics);
        var generated = driver.GetRunResult().Results.SelectMany(r => r.GeneratedSources).ToArray();
        return new GenerationResult(output.GetDiagnostics().Concat(generatorDiagnostics).Where(d => d.Severity == DiagnosticSeverity.Error).ToArray(),
            string.Join("\n", generated.Select(g => g.SourceText.ToString())), generated.Length, generated.Select(g => g.HintName).ToArray());
    }

    private sealed record GenerationResult(Diagnostic[] Errors, string Code, int GeneratedCount, string[] HintNames);
}
