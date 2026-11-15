namespace PropertyGraphKit.Samples.Models;

using System.ComponentModel;
using PropertyGraphKit.Core.Inheritance;

/// <summary>リストと辞書の要素に使う生成対象クラス。</summary>
[Inheritable("samples.child")]
public sealed partial class Child : InheritableObject
{
    [DefaultValue("子要素")]
    public partial string Name { get; set; }

    [DefaultValue(10)]
    public partial int Score { get; set; }
}
