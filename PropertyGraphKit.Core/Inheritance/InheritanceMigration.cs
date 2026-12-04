namespace PropertyGraphKit.Core.Inheritance;

/// <summary>同じスキーマ ID の保存状態を変換する、利用側が定義したバージョン間の移行。</summary>
/// <remarks>Transform は新しい状態を返し、元の状態を変更しない。バージョンの更新はライブラリが行う。</remarks>
public sealed record InheritanceMigration(int FromVersion, int ToVersion,
    Func<InheritanceState, InheritanceState> Transform);
