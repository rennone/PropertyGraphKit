using PropertyGraphKit.Core.Inheritance;
using Xunit;

namespace PropertyGraphKit.Test;

public sealed class InheritanceAssetTests
{
    [Fact]
    public void アセットに値がなければ次のソースを参照し明示的なヌル値を継承する()
    {
        // Arrange（準備）
        using var prefab = new GeneratedHoge { A = 8, B = "Prefab" };
        using var child = new GeneratedHoge(prefab);
        var lower = new InheritanceAsset(GeneratedHoge.Definition);
        lower.Field("B").SetScalar("下位アセット");
        lower.Field("stable-a").SetScalar(15);
        var higher = new InheritanceAsset(GeneratedHoge.Definition);
        higher.Field("B").SetScalar(null);
        prefab.Child.Name = "Prefab の子";

        // Act（実行）
        child.SetAssetSources(higher, lower);

        // Assert（検証）
        Assert.Null(child.B);
        Assert.Equal(15, child.A);
        Assert.Equal("Prefab の子", child.Child.Name);
        Assert.Equal(10, child.Child.Score);
        Assert.False(child.HasOverride("B"));
        Assert.False(child.Context.CanUndo);
    }

    [Fact]
    public void ローカルの値を上書き解除するとアセットの値が実効値になる()
    {
        // Arrange（準備）
        using var prefab = new GeneratedHoge { A = 8 };
        using var child = new GeneratedHoge(prefab) { A = 18 };
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        asset.Field("stable-a").SetScalar(12);
        child.SetAssetSources(asset);
        Assert.Equal(18, child.A);

        // Act（実行）
        child.ClearOverride("A");

        // Assert（検証）
        Assert.Equal(12, child.A);
        Assert.Equal(8, prefab.A);
        Assert.True(child.Context.Undo());
        Assert.Equal(18, child.A);
    }

    [Fact]
    public void アセットのリスト構造が並びを決め同じ要素IDの値をPrefabから継承する()
    {
        // Arrange（準備）
        using var prefab = new GeneratedHoge();
        using var first = new GeneratedChild { Score = 21, Name = "共通名" };
        using var second = new GeneratedChild { Score = 32, Name = "共通名" };
        prefab.Children.Add(first);
        prefab.Children.Add(second);
        using var child = new GeneratedHoge(prefab);
        var firstId = prefab.Children.GetElementId(0);
        var secondId = prefab.Children.GetElementId(1);
        var addedId = Guid.NewGuid();
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        var structure = asset.Field("Children");
        structure.SetList(secondId, firstId, addedId);
        structure.Element(firstId).Field("Name").SetScalar("アセット名");
        structure.Element(addedId).Field("Name").SetScalar("アセットの追加要素");

        // Act（実行）
        child.SetAssetSources(asset);

        // Assert（検証）
        Assert.Equal(new[] { secondId, firstId, addedId }, Enumerable.Range(0, child.Children.Count).Select(child.Children.GetElementId));
        Assert.Equal(new[] { 32, 21, 10 }, child.Children.Select(item => item.Score));
        Assert.Equal(new[] { "共通名", "アセット名", "アセットの追加要素" }, child.Children.Select(item => item.Name));
        Assert.False(child.Children.HasStructureOverride);
        Assert.False(child.Context.CanUndo);
    }

    [Fact]
    public void Prefabの並べ替え後にアセットの値とローカルの値が要素IDに追従する()
    {
        // Arrange（準備）
        using var prefab = new GeneratedHoge();
        using var item = new GeneratedChild { Name = "共通名" };
        prefab.Children.Add(item);
        prefab.Children.Add(item);
        using var child = new GeneratedHoge(prefab);
        var firstId = prefab.Children.GetElementId(0);
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        asset.Field("Children").Element(firstId).Field("Name").SetScalar("アセット名");
        child.SetAssetSources(asset);
        child.Children[0].Score = 40;

        // Act（実行）
        prefab.Children.Move(0, 1);

        // Assert（検証）
        Assert.Equal(firstId, child.Children.GetElementId(1));
        Assert.Equal(new[] { "共通名", "アセット名" }, child.Children.Select(value => value.Name));
        Assert.Equal(new[] { 10, 40 }, child.Children.Select(value => value.Score));
        Assert.False(child.Children.HasStructureOverride);
    }

    [Fact]
    public void 固定された子の配列は削除直前の値を保持しPrefabのUndoで再びアセット値を継承する()
    {
        // Arrange（準備）
        using var prefab = new GeneratedHoge();
        using var item = new GeneratedChild { Score = 21, Name = "Prefab 名" };
        prefab.Children.Add(item);
        using var child = new GeneratedHoge(prefab);
        var itemId = prefab.Children.GetElementId(0);
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        var score = asset.Field("Children").Element(itemId).Field("Score");
        score.SetScalar(30);
        child.SetAssetSources(asset);
        child.Children.Insert(0, item);
        var retained = child.Children[1];
        prefab.Children.RemoveAt(0);
        score.SetScalar(41);
        child.SetAssetSources(asset);
        Assert.Equal(30, retained.Score);
        Assert.Equal("Prefab 名", retained.Name);

        // Act（実行）
        var undone = prefab.Context.Undo();

        // Assert（検証）
        Assert.True(undone);
        Assert.True(child.Children.HasStructureOverride);
        Assert.Equal(itemId, child.Children.GetElementId(1));
        Assert.Equal(41, retained.Score);
        Assert.Equal("Prefab 名", retained.Name);
    }

    [Fact]
    public void アセットによる辞書のキー変更後も要素IDで継承した値に追従する()
    {
        // Arrange（準備）
        using var prefab = new GeneratedHoge();
        using var item = new GeneratedChild { Score = 21, Name = "Prefab 名" };
        prefab.Lookup.Add("Prefab キー", item);
        using var child = new GeneratedHoge(prefab);
        var itemId = prefab.Lookup.GetElementId("Prefab キー");
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        asset.Field("Lookup").SetDictionary(new Dictionary<Guid, string> { [itemId] = "アセットキー" });
        asset.Field("Lookup").Element(itemId).Field("Name").SetScalar(null);
        child.SetAssetSources(asset);
        child.Lookup.RenameKey("アセットキー", "子のキー");

        // Act（実行）
        prefab.Lookup["Prefab キー"].Score = 42;

        // Assert（検証）
        Assert.Equal(itemId, child.Lookup.GetElementId("子のキー"));
        Assert.Equal(42, child.Lookup["子のキー"].Score);
        Assert.Null(child.Lookup["子のキー"].Name);
        Assert.True(child.Lookup.HasStructureOverride);
    }

    [Fact]
    public void アセットの再設定は派生先の詳細表示に反映され履歴を変更しない()
    {
        // Arrange（準備）
        using var parent = new GeneratedHoge();
        using var child = new GeneratedHoge(parent) { A = 50 };
        Assert.True(child.Context.Undo());
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        var assetValue = asset.Field("stable-a");
        assetValue.SetScalar(20);
        parent.SetAssetSources(asset);
        using var inspection = new PropertyInspection(child);
        var row = Assert.Single(inspection.Rows, row => row.Name == "A");
        var notifications = new List<string?>();
        row.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        assetValue.SetScalar(30);
        Assert.Equal(20, row.Value);

        // Act（実行）
        parent.SetAssetSources(asset);

        // Assert（検証）
        Assert.Equal(30, child.A);
        Assert.Equal(30, row.Value);
        Assert.Contains(nameof(InspectedProperty.Value), notifications);
        Assert.False(child.Context.CanUndo);
        Assert.True(child.Context.CanRedo);
    }

    [Fact]
    public void 異なるスキーマのアセットが含まれていれば既存のソースを保持する()
    {
        // Arrange（準備）
        using var model = new GeneratedHoge();
        var installed = new InheritanceAsset(GeneratedHoge.Definition);
        installed.Field("stable-a").SetScalar(21);
        model.SetAssetSources(installed);
        var replacement = new InheritanceAsset(GeneratedHoge.Definition);
        replacement.Field("stable-a").SetScalar(32);
        var wrong = new InheritanceAsset(GeneratedChild.Definition);

        // Act（実行）
        var exception = Record.Exception(() => model.SetAssetSources(replacement, wrong));

        // Assert（検証）
        Assert.IsType<ArgumentException>(exception);
        Assert.Equal(21, model.A);
        Assert.False(model.Context.CanUndo);
    }

    [Fact]
    public void 重複した要素IDでリストを設定してもアセットの構造は変わらない()
    {
        // Arrange（準備）
        var asset = new InheritanceAsset(GeneratedHoge.Definition);
        var list = asset.Field("Children");
        var originalId = Guid.NewGuid();
        var duplicatedId = Guid.NewGuid();
        list.SetList(originalId);
        using var model = new GeneratedHoge();

        // Act（実行）
        var exception = Record.Exception(() => list.SetList(duplicatedId, duplicatedId));

        // Assert（検証）
        Assert.IsType<ArgumentException>(exception);
        model.SetAssetSources(asset);
        Assert.Single(model.Children);
        Assert.Equal(originalId, model.Children.GetElementId(0));
    }
}
