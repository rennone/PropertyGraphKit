# 継承オブジェクトのサンプル

.NET 9 以降の SDK（C# 13 以降）を使用します。
リポジトリのルートで実行してください。

```powershell
dotnet run --project PropertyGraphKit.Samples
```

`Models/Hoge.cs` が主な宣言例です。`Child.cs` はコレクションの要素、
`Settings.cs` は入れ子のオブジェクトを定義します。

```csharp
[Inheritable]
public sealed partial class Hoge : InheritableObject
{
    public partial int A { get; set; }
    public partial string? B { get; set; }
    public partial InheritableList<Child> Children { get; }
}
```

Source Generator が `Definition`、コンストラクター、各プロパティの実装を作成します。
リストと辞書は getter のみ宣言します。要素の追加・削除・並べ替えは専用 API を使用します。

`Program.cs` で次を確認できます。

1. 親からの値の継承、上書き、上書き解除、Undo/Redo
2. 明示的な null と、入れ子のプロパティの上書き
3. コレクション構造を固定しない要素内の値の編集
4. 構造を固定したリストでの値リンクの維持
5. 辞書のキー変更後の値リンクの維持
6. 親要素の削除時の値の退避と、Undo による値リンクの再開
7. 生成スキーマと DynamicInheritableObject の共用
8. 複数のプロパティ編集をまとめて取り消す
9. 継承と上書きを反映した値の JSON 出力
10. `Document.InheritanceContext` を使った生成モデルとハンドルの共通 Undo/Redo
11. `InheritanceAsset` で一部のフィールドを供給し、同じ要素 ID の他のフィールドを Prefab から継承する
12. 親子の編集状態を JSON に変換して別のドキュメントで開き直し、Asset・Prefab と要素 ID のリンクを復元する
13. 保存済みのプロパティ ID を移行し、新しいスキーマで上書きを復元する
14. [Enemy.json](Schemas/Enemy.json) から動的モデルを作り、[Training](Assets/Training.asset.json) と [Elite](Assets/Elite.asset.json) を優先順に適用して、Prefab と Asset の継承、Undo を確認する

生成コードはビルド後の `obj/Generated/` 以下で確認できます。
スキーマを手書きする API と未対応の宣言形式は、ルートの `INHERITANCE.md` を参照してください。
