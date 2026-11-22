using PropertyGraphKit.Core;
using PropertyGraphKit.Core.PropertyData;
using Xunit;

namespace PropertyGraphKit.Test;

public sealed class DocumentNotificationTests
{
    [Fact]
    public void 編集と取り消しとやり直しで変更対象の識別子と更新後の値を取得できる()
    {
        // Arrange（準備）
        var document = new Document();
        var root = new PropertyDataString(NodeId.New());
        document.Register(root);
        var context = new EditContext { Document = document, Root = root };
        var handle = (IScalarHandle)new EditHandleFactory().Create(root, context);
        var changes = new List<(NodeId, object?)>();
        document.NodeChanged += id => changes.Add((id, handle.GetEffective()));

        // Act（実行）
        handle.SetOverrideValue("変更");
        document.Undo();
        document.Redo();

        // Assert（検証）
        Assert.Equal([(root.Id, "変更"), (root.Id, null), (root.Id, "変更")], changes);
    }
}
