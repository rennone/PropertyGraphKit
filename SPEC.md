# PropertyGraphKit 要件定義

## 目的
WPFのレベルエディタ等で使用する「詳細パネル」向けに、階層プロパティを編集可能なコアライブラリを提供する。
対象データは「辞書 + 配列 + スカラー + 構造体」から構成され、Prefab継承および追加ソース（例: 3Dモデルアセット）からの値/構造の供給をサポートする。

## スコープ
- コアライブラリはUI非依存（WPF依存はオプションの別プロジェクト）
- Undo/Redoをドキュメント単位で統合管理
- 「Effective（見かけの値）」と「Local（差分/上書き）」を分離
- 編集は「編集ハンドル（Handle）」を介して行う（生データを直接変更させない）
- 外部の JSON 定義から動的モデルのランタイムスキーマを作成する。[JSON スキーマ定義](INHERITANCE.md#json-からスキーマを読み込む)

## 非目標
- 永続化フォーマット（JSON/YAML等）の確定（ただし拡張点は用意）
- 独自構文を持つスキーマ定義言語の提供
- 全オブジェクト常時監視/反映（オープンワールド規模は“アクティブ編集対象のみ”を前提）

---

## 用語
- **Document**: Undo/Redoとソースチェーンを保持する編集単位。複数Modelの同時編集やプラグイン操作もここに統合。
- **PropertyData**: 永続データ（ノード）。Scalar/Array/Structの派生を持つ。セッション依存を含めない。
- **Handle (EditHandle)**: 編集用の薄いプロキシ。Document/EditContextを参照し、変更をコマンド化して適用する。
- **LocalValue / LocalStructure**: ノード自身の保持する差分（override時のみ意味を持つ値、構造override時の配列要素等）。
- **EffectiveValue / EffectiveStructure**: ソースチェーンを解決した最終的に見える値/構造。
- **Value Override**: スカラー等の「値の上書き」。ONならソースを無視してLocalを採用。
- **Structure Override**: 配列/辞書等の「構造（要素増減/順序/キー）」の上書き。ONなら上流の構造変更に追従しない。
- **Value Link**: 配列要素・構造体フィールド等が、上流要素と同名パスで値を継承する状態。
- **Source**: Prefab親、Asset、Defaultなど。優先順位付きのチェーンとして解決される。

---

## 実装ルール
- ドキュメントやコメントは日本語で記述
- コメントは可能な限り記述

## データモデル要件

### クラス階層
- PropertyDataBase
  - PropertyDataScalar
    - PropertyDataNumber
    - PropertyDataString
    - PropertyDataBoolean
  - PropertyDataComposit
    - PropertyDataArray
    - PropertyDataStruct

### 共通要件
- 一部ノードは安定識別子（NodeId）を持つ
  - 配列の要素等、プレハブとのリンク関係維持のため
- 値overrideフラグ（HasValueOverride）を持つ
- 親参照を持てる（パス生成・バブリング通知等に使用可能）
- 生のノードは「編集セッション依存情報（UndoStack、購読状態等）」を保持しない

### スカラー要件
- LocalValueを保持可能（未設定はnull）
- Effective解決:
  1. HasValueOverride=true → LocalValue
  2. HasValueOverride=false → SourceChain優先順に同名パスを探索し最初に見つかった値
  3. 見つからない場合はnull（またはスキーマ既定値：将来拡張）

### 構造体要件
- フィールドは名称で保持（固定/動的どちらも許容）
- フィールド単位でValue Overrideが可能（フィールドノードが持つ）
- Effective解決はフィールド単位（同名パス継承）を基本とする

### 配列要件（重要）
- 配列は「構造リンク」と「値リンク」を分離する
- HasStructureOverride=false のとき:
  - 上流ソース（Prefab/Asset等）の配列構造変化（要素追加/削除/順序）をEffectiveに反映する
  - 初期状態でLocal要素数が0でも、Effective要素数は上流に一致し得る
- HasStructureOverride=true のとき:
  - 構造はLocalが真実（上流の構造変更は反映しない）
  - ただし要素内の値リンクは維持可能（要素単位で上流要素IDへのリンクを保持）
- Move/Sort等の構造操作はリンク解除方針（HasStructureOverride=true）で問題ない
- 上流要素が削除された場合の方針:
  - 「リンク解除」を行う（リンク先を失った要素はローカル化）
  - 値は現Effectiveを焼き付けるか、下位ソースへフォールバック（実装方針を明示する）

---

## ソースチェーン要件（Prefab + Asset など）
- Sourceは優先順位付きリストとして扱う（例: Asset > PrefabParent > Default）
- Value OverrideがONの場合はソースを無視する
- Structure OverrideがONの場合はソースの構造変更を無視する
- Sourceは必要に応じて「構造」も提供できる（配列サイズ等）
- 詳細パネルで使うスキーマベースのモデルでは、`SetAssetSources` に渡す順序で Asset を参照する。値の欠落は次のソースへ進み、明示的な null は値として採用する。コレクションの構造と要素内の値は個別に解決し、同じ要素 ID で値リンクを維持する。[Asset と Prefab の解決規則](INHERITANCE.md#アセットと-prefab-の併用)
- `InheritanceState` はルートの差分、要素 ID、退避値、親参照と優先順の Asset 参照を取得し、利用側が選んだ保存形式から継承関係を再構成できる。[編集状態の保存と復元](INHERITANCE.md#編集状態の保存と復元)
- 保存状態のスキーマバージョンが復元先と異なる場合は、同じスキーマ ID に対する移行手順を利用側が指定する。バージョンを保存していないデータは 1 として扱う。[保存状態の移行](INHERITANCE.md#保存状態の移行)

---

## 編集要件（Handle / Command / Undo）

### 編集の基本原則
- 生の構造体・配列・スカラーを「可変参照として直接返さない」
- `PropertyData` の編集は Handle 経由で行い、スキーマベースのモデルの編集は生成アクセサーや `PropertyInspection` などの編集 API を使う
- copy-on-write（ローカル実体化）は getter で行わず、書き込み操作時のみ実行する
- Undo/RedoはDocument単位で統合し、詳細パネル以外（別ウィンドウ/プラグイン）操作も同一スタックに積む

### Handle要件（A案）
- HandleはノードとEditContext/Documentを受け取り生成される（Factory）
- Handleは薄い（基本は保持しない。必要ならVM側でキャッシュ）
- Handleの型:
  - ScalarHandle: GetEffective / SetOverrideValue / ClearOverride
  - StructHandle: Field(name) で子Handleを取得
  - ArrayHandle: IList相当で要素アクセス・構造操作を提供
- ArrayHandle(IList)のgetterは副作用なし（ローカル化しない）
- 書き込み/構造操作はコマンド化されDocument.Applyで適用される

### Undo/Redo要件
- UndoコマンドはDo/Undoが対になる
- `Document` はハンドルによる編集と、`Document.InheritanceContext` を渡したスキーマベースのモデルによる編集を、適用順に一つの履歴で管理する
- `Document.Undo` / `Document.Redo` と共有コンテキストの Undo/Redo は同じ履歴を操作する。単独で生成した `InheritanceContext` は独立した履歴を持つ
- `Document.InheritanceContext.RunTransaction(Action)` はモデルの編集と `Document.Apply` を一つの履歴にまとめる。失敗時は適用済みの編集を逆順に取り消し、既存の Redo 履歴を保持する
- 「実体化（ローカル化）」は単独コマンドとして積まない
  - 必ずユーザー操作（Set/Remove/Insert等）のコマンド内に内包し、Undoで元に戻せるよう記録する
- 配列構造操作は、要素数が小さい前提（~100）ではスナップショット方式も許容

---

## 通知要件（WPF連携の前提）
- `Document.NodeChanged` はハンドルの操作・Undo・Redo・トランザクションの復元時に、変更後のノード ID を通知する。配列の構造編集では配列自身の ID を返す。履歴ボタンの更新には処理確定後の `Document.InheritanceContext.HistoryChanged` を使う。通知ハンドラーでは再入編集を行わず、例外を投げない。
- スキーマベースのモデルを表示する場合は `PropertyInspection.Rows` でスカラーの実効値と上書き状態を取得できる。各行は変更された項目を通知し、配列の並べ替えでは要素 ID を基に同じ行を再利用する。表示終了時に `PropertyInspection.Dispose()` で購読を解除する。
- WPF Bindingが依存するのは INotifyPropertyChanged / INotifyCollectionChanged
- Documentは「変更の集約ハブ」として機能し、ChangedNodeId等の情報を外部に公開できる
- DetailPanelViewModel等のUI層は Documentの変更を購読し、NodeId -> RowViewModel のマップで必要な行のみ更新する
- RowViewModelの購読リークを避けるため、行VMがノードへ直接強参照購読しない設計を推奨
- WeakEvent利用や、ViewのUnloadedでDetailPanelVMをDisposeする併用を許容

---

## パフォーマンス要件
- 配列操作の対象サイズは通常 <= 100 を想定
- 大量オブジェクト環境では「アクティブ編集対象のみ」通知/ハンドル生成を行う
- getterは副作用なし、書き込み時のみcopy-on-write/Undo記録を行う

---

## テスト要件（最低限）
1. Scalar: override OFFでSource値、ONでLocal値、OFFに戻してSource値
2. Source優先順位: Asset > Prefab > Default の解決
3. Array: Local0 / PrefabCount3 → EffectiveCount3
4. Array: 構造操作(Add/Remove/Move/Sort)でHasStructureOverride=true
5. Array: 構造override後も要素内の値リンクが継続（overrideしてないフィールドは上流変化に追従）
6. Array: 親要素削除時にリンク解除が発生し、親編集が子を破壊しない
7. Undo/Redo: Set/RemoveなどでDo/Undoが整合し、getterのみでUndoが増えない
