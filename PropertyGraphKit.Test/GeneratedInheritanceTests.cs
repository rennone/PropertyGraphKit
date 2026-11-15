namespace PropertyGraphKit.Test;

using System.ComponentModel;
using PropertyGraphKit.Core.Inheritance;
using Xunit;

[Inheritable("test.generated-child")]
public sealed partial class GeneratedChild : InheritableObject
{
    [DefaultValue(10)]
    public partial int Score { get; set; }
    [DefaultValue("default")]
    public partial string? Name { get; set; }
}

[Inheritable("test.generated-root")]
public sealed partial class GeneratedHoge : InheritableObject
{
    [InheritableProperty("stable-a"), DefaultValue(3)]
    public partial int A { get; set; }
    public partial string? B { get; set; }
    public partial GeneratedChild Child { get; }
    public partial InheritableList<GeneratedChild> Children { get; }
    public partial InheritableDictionary<string, GeneratedChild> Lookup { get; }
}

public sealed class GeneratedInheritanceTests
{
    [Fact]
    public void 生成されたスキーマに既定値と安定した識別子が含まれる()
    {
        // Arrange（準備）
        using var value = new GeneratedHoge();

        // Act（実行）
        var schema = GeneratedHoge.Definition;

        // Assert（検証）
        Assert.Equal("test.generated-root", schema.Id);
        Assert.Equal("stable-a", schema.Properties.Single(p => p.Name == "A").Id);
        Assert.Equal(3, value.A);
        Assert.Equal(10, value.Child.Score);
        Assert.False(value.Context.CanUndo);
    }

    [Fact]
    public void 生成されたプロパティで子の値を上書きしても親は変更されない()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge { A = 5 };
        using var child = new GeneratedHoge(parent);

        // Act（実行）
        child.A = 20;

        // Assert（検証）
        Assert.Equal(20, child.A);
        Assert.Equal(5, parent.A);
        Assert.True(child.HasOverride("A"));
    }

    [Fact]
    public void 生成されたプロパティの上書きを解除すると親の値に戻る()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge { A = 5 };
        using var child = new GeneratedHoge(parent) { A = 20 };

        // Act（実行）
        child.ClearOverride("A");

        // Assert（検証）
        Assert.Equal(5, child.A);
        Assert.False(child.HasOverride("A"));
    }

    [Fact]
    public void 生成された子クラスのフィールド編集で配列構造は固定されない()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge();
        using var item = new GeneratedChild { Score = 1 };
        parent.Children.Add(item);
        using var child = new GeneratedHoge(parent);

        // Act（実行）
        child.Children[0].Score = 50;

        // Assert（検証）
        Assert.False(child.Children.HasStructureOverride);
        Assert.Equal(50, child.Children[0].Score);
        Assert.Equal(1, parent.Children[0].Score);
    }

    [Fact]
    public void 生成された辞書でキーを変更しても親の要素の値に追従する()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge();
        using var item = new GeneratedChild();
        parent.Lookup.Add("parent-key", item);
        using var child = new GeneratedHoge(parent);
        child.Lookup.RenameKey("parent-key", "local-key");

        // Act（実行）
        parent.Lookup["parent-key"].Score = 80;

        // Assert（検証）
        Assert.True(child.Lookup.HasStructureOverride);
        Assert.Equal(80, child.Lookup["local-key"].Score);
    }

    [Fact]
    public void 生成された型付きオブジェクトを親にして動的オブジェクトを生成できる()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge { A = 90 };

        // Act（実行）
        using var child = new DynamicInheritableObject(GeneratedHoge.Definition, parent);

        // Assert（検証）
        Assert.Equal(90, child.Get<int>("A"));
        Assert.Same(parent.Schema, child.Schema);
    }

    [Fact]
    public void 生成されたコンストラクターで共有した履歴から編集を取り消せる()
    {
        // Arrange（準備）
        var edits = new InheritanceContext();
        using var parent = new GeneratedHoge(null, edits);
        using var child = new GeneratedHoge(parent, edits) { A = 40 };

        // Act（実行）
        var undone = edits.Undo();

        // Assert（検証）
        Assert.True(undone);
        Assert.Equal(3, child.A);
        Assert.False(child.HasOverride("A"));
    }
}
