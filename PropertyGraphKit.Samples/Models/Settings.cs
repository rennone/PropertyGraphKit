namespace PropertyGraphKit.Samples.Models;

using System.ComponentModel;
using PropertyGraphKit.Core.Inheritance;

/// <summary>入れ子のプロパティを定義する例。</summary>
[Inheritable("samples.settings")]
public sealed partial class Settings : InheritableObject
{
    [DefaultValue(true)]
    public partial bool Enabled { get; set; }

    [DefaultValue(10)]
    public partial int Power { get; set; }
}
