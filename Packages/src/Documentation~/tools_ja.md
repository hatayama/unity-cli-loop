# ツールリファレンス

[English](tools.md) | 日本語

Unity CLI Loop に内蔵されている各ツールの詳細な説明です。全体像や設計思想は [README](../../../README_ja.md) を参照してください。

## 自律開発ループ系ツール

### 1. compile - コンパイルの実行
AssetDatabase.Refresh()をした後、Domain Reload完了まで待ってコンパイル結果を返却します。内蔵のLinterでは発見できないエラー・警告を見つける事ができます。
差分コンパイルと強制全体コンパイルを選択できます。
即時に戻したい場合だけ `--no-wait-for-domain-reload` を指定します。
```text
→ compile実行、エラー・警告内容を解析
→ 該当ファイルを自動修正
→ 再度compileで確認
```

### 2. get-logs - UnityのConsoleと同じ内容のLogを取得します
LogTypeや検索対象の文字列で絞り込む事ができます。また、stacktraceの有無も選択できます。
これにより、コンテキストを小さく保ちながらlogを取得できます。
**MaxCountの動作**: 最新のログから指定数を取得します（tail的な動作）。MaxCount=10なら最新の10件のログを返します。
**新しいログだけを読む**: どの応答にも、どこまで読んだかを表す `Next` が付きます。それを `After` に渡すと、その後に出たログだけが返ります。その間に Console が消されていたときは、いま残っているログをすべて返し、`Message` でそう知らせます。
**高度な検索機能**:
- **正規表現サポート**: `UseRegex: true`で強力なパターンマッチングが可能
- **スタックトレース検索**: `SearchInStackTrace: true`でスタックトレース内も検索対象
```text
→ get-logs (LogType: Error, SearchText: "NullReference", MaxCount: 10)
→ get-logs (LogType: All, SearchText: "(?i).*error.*", UseRegex: true, MaxCount: 20)
→ get-logs (LogType: All, SearchText: "MyClass", SearchInStackTrace: true, MaxCount: 50)
→ get-logs (LogType: Error, After: "128-4310-9f3a")
→ スタックトレースから原因箇所を特定、該当コードを修正
```

### 3. run-tests - TestRunnerの実行 (EditMode、PlayMode、または両方)
Unity Test Runnerを実行し、テスト結果を取得します。FilterTypeとFilterValueで条件を設定できます。
- TestMode: EditMode（デフォルト）、PlayMode、All（EditMode、PlayMode の順に実行し、両方の結果を1つにまとめて返す）
- FilterType: all（全テスト）、exact（個別テストメソッド名）、regex（テストのフルネームに対する正規表現）、assembly（アセンブリ名）、class（テストクラス名。名前空間付きでも可）、category（テスト、そのフィクスチャ、またはアセンブリに付いたカテゴリ名）
- FilterValue: フィルタータイプに応じた値（クラス名、名前空間など）
- UnsavedChanges: テスト前の未保存 Scene / Prefab Stage 変更の扱い。`save`（デフォルト）は保存、`fail` は残っていれば停止、`discard` はディスク状態へ戻す（Untitled シーンは破棄できず失敗）。
- RerunFailed: 同じ TestMode で直近に完了した実行で失敗・inconclusive だったテストだけを再実行します。FilterType / FilterValue とは併用できません。
- ListOnly: フィルターに合うテストとそのカテゴリを、実行せずに一覧します。全件は JSON ファイルに書き出します。実行にだけ関わるオプションとは併用できません。
- LogStackTraces: 実行中もプロジェクトのログのスタックトレース設定をそのまま使います。run-tests は既定でこの設定を切ります。スタックトレースは Editor のネイティブメモリと `Editor.log` を増やし、そのメモリは Editor を再起動するまで解放されないためです。既定のままだと、ログ出力だけで失敗したテストには `File` と `Line` が付かず、ログのスタックトレースを読むテストは失敗します。その場合はこのオプションを付けて実行し直してください。
テスト結果をxmlで出力する事が可能です。出力pathを返すので、それをAIに読み取ってもらう事ができます。
これもコンテキストを圧迫しないための工夫です。
```text
→ run-tests (FilterType: exact, FilterValue: "PlayerControllerTests.TestJump")
→ run-tests (--unsaved-changes fail、未保存のエディタ変更があれば停止)
→ run-tests (FilterType: category, FilterValue: "Smoke")
→ run-tests (--list-only、どんなテストとカテゴリがあるかを実行せずに確認)
→ run-tests (--rerun-failed、直近に完了した実行で失敗したものだけを再実行)
→ run-tests (--test-mode All、EditMode と PlayMode のテストを1つのコマンドで実行)
→ 失敗したテストを確認、実装を修正してテストをパス
```
> [!WARNING]
> PlayModeテスト実行の際、`--respect-enter-play-mode-settings` を指定しない限りDomain Reloadは強制的にOFFにされます。(テスト終了後に元の設定に戻ります)
> Domain Reloadが強制OFFの間はStatic変数がリセットされない事に注意して下さい。`--respect-enter-play-mode-settings` を付けた場合はプロジェクト設定に従ってリセットされるかどうかが決まります。
> Domain Reloadを強制OFFにせずプロジェクトのEnter Play Mode設定を維持したい場合は `--respect-enter-play-mode-settings` を指定してください。

### 4. hot-reload - メソッド本体の変更を再コンパイルなしで即時適用
編集した `.cs` ファイルのメソッド本体を、再コンパイルもDomain Reloadも挟まずに実行中のEditor（EditMode / PlayMode）へ直接反映します。属性やソースマーカーは不要で、private / internalメンバーへのアクセス、staticメソッド、asyncメソッド、イテレータも動作します。PlayModeを止めずにゲームロジックを修正して、その場で挙動を確かめられます。

新しいメソッドやフィールドの追加も適用できます（追加したメンバーは、同じファイル内の編集済みコードからのみ参照できます）。新しい型の追加や、他ファイルから参照されるメンバーの追加には `compile` が必要です。反映できないメソッドはメソッド単位で `Skipped` / `Failed` として報告され、1つのメソッドが失敗しても残りの適用は止まりません。

事前の仕込みが一切要らないのも特徴です。既存のホットリロード手法には、対象メソッドにあらかじめ属性を付けてコンパイルしておく必要があるものや、対象にできるメソッドの種類が限定されるものがあります。uloopのhot reloadはこうした事前準備や制限なしで、すでに実行中のPlayModeの任意のメソッドに後から適用できます。メソッド本体の編集にとどまらず、ローカル変数の型や、メソッドの戻り値・引数といったシグネチャの変更も反映できます。

### 5. pause-point - コードを書き換えずに任意の行で止めて変数を見る
ソースを編集することも再コンパイルすることもなく、任意の `file:line` でPlayModeを停止します。コンパイル済みのメソッドを直接パッチするため、PlayMode実行中に仕掛けることもできます。

ヒット時のレスポンスには `CapturedVariables` が含まれます。これは対象行が実行される**直前**に取得した、メソッドのローカル変数・引数・`this` のインスタンスフィールドで、IDEのブレークポイントとまったく同じタイミングです。値はライブ参照ではなくその時点の文字列として記録されるため、Unityが再開した後も証拠として有効です。`Debug.Log` を仕込んでコンパイルし直す往復が不要になります。

3つのキャプチャモードがあります。`single-shot`（デフォルト）は最初のヒットで自動解除、`continuous` はヒットのたびに停止して履歴を保持、`trace` は停止せずヒットだけを記録します。watch式（`enable-watch` / `get-watch-values`）を使うと、停止中のStepごとに値が自動で再評価されるため、フレーム単位の変化を追えます。

> [!NOTE]
> EditorのCode OptimizationモードはDebugである必要があります（Releaseの場合は対処方法を示して拒否されます）。また、コンパイルやドメインリロードが起きるとパッチは解除されるので、その後は仕掛け直してください。

```text
→ enable-pause-point (File: "Assets/Scripts/Enemy.cs", Line: 42, Await: true,
                      Trigger: "simulate-keyboard --action Press --key Space")
→ CapturedVariablesから、その瞬間のローカル変数・引数・フィールドを読み取る
→ 原因を特定して修正
```

## Unity Editor 自動化・探索ツール

### 6. clear-console - ログのクリーンアップ
log検索時、ノイズのとなるlogをクリアする事ができます。
```text
→ clear-console
→ 新しいデバッグセッションを開始
```

### 7. find-game-objects - シーン内オブジェクト検索
オブジェクトを取得し、コンポーネントのパラメータを調べます。また、Unity Editorで選択中のGameObject（複数可）の情報も取得できます。
```text
→ find-game-objects (RequiredComponents: ["Camera"])
→ Cameraコンポーネントのパラメータを調査

→ find-game-objects (SearchMode: "selected")
→ Unity Editorで選択中のGameObjectの詳細情報を取得（複数選択対応）

→ find-game-objects (PrefabPath: "Assets/UI/Panel.prefab", RequiredComponents: ["Button"])
→ Prefabを開かずに、Prefabアセットの中のコンポーネントを調査
```

### 8. get-hierarchy - シーン構造の解析
現在アクティブなHierarchyの情報をネストされたJSON形式で取得します。ランタイムでも動作します。
**レスポンスかファイルで出力**: 1 行の JSON にして 16 KB 以下のHierarchyは、`Context` と `Hierarchy` としてレスポンスにそのまま入ります。それより大きい場合は`{project_root}/.uloop/outputs/HierarchyResults/`ディレクトリにJSONとして保存され、レスポンスにはファイルパスのみが返るため、大きなシーンでもトークン消費を抑えられます。
**選択モード**: `uloop get-hierarchy --use-selection` を指定すると、Unity Editorで選択中のGameObjectから階層を取得できます。複数選択にも対応 - 親子両方が選択されている場合、重複を避けるため親のみがルートとして使用されます。
**Prefabアセット**: `uloop get-hierarchy --prefab-path Assets/UI/Panel.prefab` を指定すると、Prefabやモデルのアセットを開かずに、その中の階層を取得できます。
```text
→ GameObject間の親子関係を理解。構造的な問題を発見・修正
→ 小さいHierarchyはレスポンスにそのまま入り、大きい場合はファイルに保存されてパスだけが返されます
→ uloop get-hierarchy --use-selection
→ パスを手動で指定せずに、選択中のGameObjectの階層を取得
```

### 9. focus-window - Unity Editorウィンドウを前面化（macOS / Windows対応）
macOS / Windows Editor上で、Unity Editor ウィンドウを最前面に表示させます。
他アプリにフォーカスが奪われた後でも、視覚的なフィードバックをすぐ確認できます。（Linuxは未対応）

### 10. screenshot - EditorWindowのスクリーンショット
任意のEditorWindowのスクリーンショットをPNGとして保存します。ウィンドウ名（タイトルバーに表示されている文字列）を指定してキャプチャできます。
同じ種類のウィンドウが複数開いている場合（例：Inspectorを3つ開いている場合）、すべてのウィンドウを連番で保存します。
3つのマッチングモードをサポート: `exact`（デフォルト）、`prefix`、`contains` - すべて大文字小文字を区別しません。

`CaptureMode: rendering` を指定すると、EditorWindowの見た目ではなくGame Viewのレンダリング結果を直接キャプチャします。ゲーム画面を、Editorのウィンドウ枠やスケーリングの影響を受けずに取得したい場合に使います。PlayMode中だけでなくEdit Modeでも使え、Edit Modeでは開いているシーンを、未保存の変更も含めて今の状態で描画します。
PlayMode中に `AnnotateRaycastGrid: true` を併用すると、キャプチャ画像に座標グリッドが重ねて描画されます。画像を見たAIが `simulate-mouse-input` に渡す座標を決めやすくなります。

`uloop set-game-view-size --width 1920 --height 1080` でGame Viewのカスタム解像度を固定できます。`CaptureMode: rendering` の座標系を実行ごとに安定させたいときに使ってください（引数なしで実行すると現在の解像度を取得できます）。固定したサイズは Game View のサイズ一覧に `uloop` という項目として追加され、Unity のユーザー共通の設定に保存されます。`uloop set-game-view-size --reset` でその項目を消して元の選択に戻せます。Device Simulator 表示中はこのサイズは効かないため、先に `uloop game-view-mode --to GameView` で切り替えてください。
```text
→ screenshot (WindowName: "Console")
→ Console画面の状態をPNGで保存
→ AIに視覚的なフィードバックを提供
```

### 11. record-video - Play Mode中のGame View録画
`uloop record-video` でPlay Mode中のGame Viewを録画できます。`start` はすぐ戻るので録画中に他コマンドを実行でき、`stop` で `.uloop/outputs/Videos/` にMP4（LinuxではWebM）を確定します。
```text
uloop record-video --action start
uloop simulate-keyboard --key W --duration 2
uloop record-video --action stop
```

### 12. profile - Play Modeが重い原因の特定
`uloop profile` を使うと、Profilerのコードを書かずにPlay Modeを計測できます。上限を超えた遅いフレームの原因、1フレームあたりの時間が長い処理、ガベージの多いメソッドを返します。`--lines` で1つのメソッドのソース行ごとの時間を確認でき、`--compare` で前回の計測と並べて比較できるため、`hot-reload` で当てた修正の効果をPlay Modeを抜けずに確かめられます。
```text
uloop profile --seconds 5
uloop profile --seconds 5 --lines Spiker.Update
uloop hot-reload
uloop profile --seconds 5 --compare
```
`--trigger "<uloop command>"` は計測中にコマンドを実行し、`--action start` / `--action stop` は複数のコマンドをはさんで計測します。`--allocations` はガベージが発生するファイルと行を加えます。Profilerの設定は計測後に元へ戻ります。

### 13. control-play-mode - Play Modeの制御
Unity EditorのPlay Modeを制御します。Play（再生開始/一時停止解除）、Stop（停止）、Pause（一時停止）の3つのアクションを実行できます。

端末の枠の中でゲームを確認したいときは、再生の前に `uloop game-view-mode --to Simulator` を実行します。現在のGame Viewタブをその場でDevice Simulatorに置き換え（Game / Simulatorドロップダウンと同じ動き）、Player Settingsが許す範囲でGame Viewの向きに合わせて端末を回転させます。`--to GameView` で元に戻し、引数なしで実行すると現在どちらのビューかを報告します。`--device "iPhone 12"` でその端末を映し（`--to Simulator` を含意します）、`--list-devices` で選べる端末名を一覧できます。再生状態は変更しません。
```text
→ control-play-mode (Action: Play)
→ Play Modeを開始してゲームの動作を確認
→ control-play-mode (Action: Pause)
→ 一時停止して状態を確認
```

### 14. execute-dynamic-code - 動的C#コード実行
Unity Editor内で動的にC#コードを実行します。

**Async対応**:
- スニペット内で await が利用可能です（Task / ValueTask / UniTask など awaitable 全般）
- CancellationToken をツールに渡すと、キャンセルが末端まで伝播します

**実行をまとめて元に戻す（Edit Mode）**:
- `--undoable` を付けると、コードが失敗したときは開いているシーンが実行前の状態に戻ります。成功したときは、シーンへの変更をすべて Undo 1 回で戻せます

有効化されている場合、動的コード実行はUnity Editorプロセスの権限で実行され、Unity API、.NET API、プロジェクトのアセンブリを利用できます。AIエージェントに任意のC#コードを実行させたくない場合は、Tool Settingsのトグルでこのツールを無効化してください。
```text
→ execute-dynamic-code (Code: "GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube); return \"Cube created\";")
→ プロトタイプの迅速な検証、バッチ処理の自動化
→ 信頼できる自動化向けにUnity Editor APIへフルアクセス
```

## PlayMode 自動テスト系ツール

### 15. simulate-mouse-ui - PlayMode UI要素のマウス操作シミュレーション
PlayMode中のUI要素に対してマウスクリック・長押し・ドラッグをシミュレーションします。EventSystemとExecuteEventsを使ってポインタイベントを直接ディスパッチするため、旧Input System・新Input Systemの両方に依存せず動作します。ゲームロジックがInput Systemを直接読み取る場合（例：`Mouse.current.leftButton.wasPressedThisFrame`）は、`simulate-mouse-input` を使用してください。

6つのアクションに対応: Click、LongPress、Drag（ワンショット）、DragStart/DragMove/DragEnd（分割ドラッグ）。Click・LongPress・ドラッグは、注釈の座標で UI Toolkit のコントロールにも届きます（EventSystem は不要）。

```text
→ screenshot (CaptureMode: rendering, AnnotateElements: true)
→ AnnotatedElementsから要素の座標（SimX/SimY）を取得
→ simulate-mouse-ui (Action: Click, X: 400, Y: 300)
→ simulate-mouse-ui (Action: LongPress, X: 400, Y: 300, Duration: 5.0)
→ simulate-mouse-ui (Action: Drag, FromX: 100, FromY: 500, X: 400, Y: 300)
→ simulate-mouse-ui (Action: DragStart, X: 100, Y: 500)
→ simulate-mouse-ui (Action: DragMove, X: 200, Y: 400, DragSpeed: 300)
→ simulate-mouse-ui (Action: DragEnd, X: 400, Y: 300)
```
https://github.com/user-attachments/assets/c7ee9103-c282-4f90-8b01-64bb17400f3e

### 16. simulate-mouse-input - Input System経由のPlayModeマウス入力シミュレーション
Input System経由でPlayMode中のマウス入力をシミュレーションします。ボタンクリック、マウスデルタ、スクロールホイールを`Mouse.current`に直接注入します。EventSystemのポインタイベントを発火する`simulate-mouse-ui`と異なり、`Mouse.current`を直接読み取るゲームロジック向けのツールです。このツールは Input System パッケージ導入時のみ利用可能で、Player SettingsのActive Input Handlingを`Input System Package (New)`または`Both`に設定する必要があります。

5つのアクションに対応: Click、LongPress、MoveDelta、SmoothDelta、Scroll

`--dry-run` を付けると、マウス入力を注入する代わりに、その座標が3D物理で何にヒットするか（GameObjectの名前とパス、レイヤー、距離、ヒット位置・法線）だけを返します。スクリーンショットで決めた座標にクリックを送る前の確認に使います。dry-runはEditModeでも動作し、Input Systemパッケージも不要です。

```text
→ simulate-mouse-input (DryRun: true, X: 400, Y: 300)
→ simulate-mouse-input (Action: Click, X: 400, Y: 300)
→ simulate-mouse-input (Action: Click, X: 400, Y: 300, Button: Right)
→ simulate-mouse-input (Action: LongPress, X: 400, Y: 300, Duration: 2.0)
→ simulate-mouse-input (Action: MoveDelta, DeltaX: 100, DeltaY: 0)
→ simulate-mouse-input (Action: Scroll, ScrollY: 120)
→ simulate-mouse-input (Action: SmoothDelta, DeltaX: 300, DeltaY: 0, Duration: 0.5)
```

### 17. simulate-keyboard - PlayModeでのキーボード入力シミュレーション
Input System経由でPlayMode中のキーボード入力をシミュレーションします。単発のキータップ、長押し、複数キーの同時押し（例：Shift+Wでスプリント）に対応しています。このツールは Input System パッケージ導入時のみ利用可能で、Player SettingsのActive Input Handlingを `Input System Package (New)` または `Both` に設定する必要があります。ゲームコードがInput System API（例: `Keyboard.current[Key.W].isPressed`）で入力を読み取っている必要があり、レガシーの `Input.GetKey()` には対応していません。

3つのアクションに対応: Press（ワンショットタップまたは時間指定ホールド）、KeyDown（キーを押し続ける）、KeyUp（押下中のキーを解放）。`Keyboard.current.spaceKey.wasPressedThisFrame` のような立ち上がり検出には Press を使います。KeyDown は最初の押下エッジを1回だけ発行し、その後は押下状態を保つだけなので、意図的にキーを保持したい場合だけ KeyDown/KeyUp を使います。

```text
→ simulate-keyboard (Action: Press, Key: Space)
→ simulate-keyboard (Action: Press, Key: W, Duration: 2.0)
→ simulate-keyboard (Action: KeyDown, Key: LeftShift)
→ simulate-keyboard (Action: KeyDown, Key: W)
→ screenshot (CaptureMode: rendering)
→ simulate-keyboard (Action: KeyUp, Key: W)
→ simulate-keyboard (Action: KeyUp, Key: LeftShift)
```

### 18. replay-input - 記録された入力のPlayMode再生
記録されたキーボード・マウス入力をPlayMode中に再生します。JSON記録を読み込み、Input System経由でフレーム単位で入力を注入します。ループ再生と進捗モニタリングに対応しています。このツールは Input System パッケージ導入時のみ利用可能で、Player SettingsのActive Input Handlingを `Input System Package (New)` または `Both` に設定する必要があります。記録ファイルは、まず Unity Editor の **Window > Unity CLI Loop > Recordings** で **Start Recording** と **Stop Recording** を使って作成します。CLI に記録コマンドはありません。

```text
→ replay-input (Action: start)
→ replay-input (Action: start, InputPath: "scripts/my-play.json", Loop: true)
→ replay-input (Action: status)
→ replay-input (Action: stop)
```

terminal から uloop コマンドを実行するE2Eは、shell 系統ごとに1つのrunnerから実行します:

```bash
sh scripts/run-posix-e2e.sh --project-path /path/to/unity-project
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-windows-e2e.ps1
```

`run-posix-e2e.sh` は、デフォルトでチェックイン済みのネイティブCLIバイナリを使い、すべての `uloop` 呼び出しに明示的な `--project-path` を渡します。CLI recovery/readiness、simulate-mouse UI、UI Toolkit のスクリーンショット注釈とクリックを1つの流れで検証します（最後のものは `--skip-uitoolkit-annotation` で省けます）。Recordingsウィンドウで作成したJSONの replay-input 検証は `verify-replay-via-cli.sh` を個別に実行します。

## Editor 状態確認ツール

### 19. status - Editor がコマンドを受けられるか確認
Unity が起動中・コンパイル中・処理中・終了している可能性があるときは、コマンドを送る前に `uloop status` を使います。副作用なしで応答し、`State` 欄に状態を 1 つだけ返します: `Busy`（uloop のコマンドが実行枠を持っている。他のコマンドはその終了を待つ）、`Starting`、`MainThreadBlocked`（main thread が 5 秒以上動いていない。多くはモーダルダイアログ）、`Compiling`、`ImportingAssets`、`Ready`（exit code 0 になる唯一の状態）、`NotResponding`、`ServerUnavailable`、`NotRunning`、`Unreachable`。

main thread がブロックされている間に送ったコマンドは、その解除を待ちます。コマンドのコードがまだ 1 行も動いていない状態で停止が 30 秒に達すると、Unity は待機をやめてコマンドの実行枠を解放し、コマンドは `MAIN_THREAD_BLOCKED` と停止秒数を返して失敗します。何も実行されていないので、ブロックが解けた後に送り直しても安全です。専用のエラーコードと案内を表示するのは project runner 3.12.3 以降で、このパッケージはそれを pin しています。古い runner では同じメッセージが `UNITY_RPC_ERROR` として表示されます。コマンド自身のコードが main thread をブロックしている場合は止めません。代わりに CLI が 60 秒ごとに stderr へ停止の通知を出し、5 分で `UNITY_EDITOR_UNRESPONSIVE` を返して諦めます。ただし `execute-dynamic-code` は例外で、スニペットが main thread を塞いでいる間は打ち切りません。

```text
→ status
→ State: MainThreadBlocked, SecondsSinceLastMainThreadTick: 12.3
→ Dismiss the dialog (or run focus-window to find it), then send the command once more
```
