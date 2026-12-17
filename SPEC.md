# PropertyGraphKit 編集要件

## モデルと解決規則

- Core は UI に依存しない。型付き・動的モデルともに `InheritableObject` と `ObjectSchema` を使う。項目 ID は表示名を変更しても維持する。
- 実効値はローカル上書き、指定順の Asset、親、既定値の順で解決する。許可された明示的な null と上書き解除は区別する。
- 子オブジェクトと [構造体の編集ビュー](STRUCT_MEMBERS.md) は項目単位で継承する。
- リストと辞書では順序・キーなどの構造と要素値の上書きを分ける。構造変更後も同じ要素 ID の未編集項目は上流に追従する。上流で削除した要素を子が構造として保持する場合は直前の値を退避し、同じ ID が復帰したら再接続する。

## 編集・通知・保存

- モデルのアクセサー、コレクション、`PropertyInspection` を編集入口とする。取得だけで上書きや履歴を増やさない。不正な型や添字を拒否するときは値と履歴を維持する。
- 同じ `InheritanceContext` を渡したモデルは操作順に履歴を共有する。トランザクション成功時は一括で Undo/Redo でき、失敗時は元の値と既存の Redo を保持する。
- 通常 100 要素程度を想定し、表示対象のモデルに検査ビューを作る。各行は変更した項目を通知し、並べ替え後も要素 ID で行を再利用する。履歴操作の完了は `HistoryChanged` で通知する。表示終了時は検査ビューを破棄し、モデルは所有者が破棄する。
- `InheritanceState` で編集差分を保存する。復元時は親・Asset を再接続し、操作履歴は復元しない。[詳細な契約](INHERITANCE.md)

## テスト要件（最低限）
1. Scalar: override OFFでSource値、ONでLocal値、OFFに戻してSource値
2. Source優先順位: Asset > Prefab > Default の解決
3. Array: Local0 / PrefabCount3 → EffectiveCount3
4. Array: 構造操作(Add/Remove/Move/Sort)でHasStructureOverride=true
5. Array: 構造override後も要素内の値リンクが継続（overrideしてないフィールドは上流変化に追従）
6. Array: 親要素削除時にリンク解除が発生し、親編集が子を破壊しない
7. Undo/Redo: Set/RemoveなどでDo/Undoが整合し、getterのみでUndoが増えない
