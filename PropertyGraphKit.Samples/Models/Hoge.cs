namespace PropertyGraphKit.Samples.Models;

using System.ComponentModel;
using PropertyGraphKit.Core.Inheritance;

/// <summary>スキーマやアクセサーを手書きせず、継承できるモデルを宣言する例。</summary>
[Inheritable("samples.hoge")]
public sealed partial class Hoge : InheritableObject
{
    // 名前を変更しても、保存上のプロパティ識別子は維持できる。
    [InheritableProperty("value-a"), DefaultValue(100)]
    public partial int A { get; set; }

    [DefaultValue("既定の名前")]
    public partial string? B { get; set; }

    // 要素のプロパティ編集と、リスト構造の編集は別の上書きとして扱う。
    public partial InheritableList<Child> Children { get; }

    // キーを変更しても、要素 ID を通じて親の値を継承できる。
    public partial InheritableDictionary<string, Child> Lookup { get; }

    // 入れ子のオブジェクトもフィールド単位で上書きできる。
    public partial Settings Settings { get; }
}
