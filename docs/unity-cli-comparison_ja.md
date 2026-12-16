# 公式 Unity CLI との比較（実測）

[English](unity-cli-comparison.md) | 日本語

この文書は、[README](../README_ja.md) の比較表で（実測）と書いた行の裏付けです。環境、コマンド、生の結果を記録しているので、どちらかのツールが新しい版を出したときに同じ計測をやり直せます。最終計測日は 2026-12-05 です。

## 版と環境

- macOS、Unity 6000.5.8f1、Input System 1.20.0（Active Input Handling: Input System only）、uGUI 2.5.0。EventSystem は `InputSystemUIInputModule` を使う。
- 公式：Unity CLI 1.3.0、`com.unity.pipeline` 1.0.1。
- uloop：Unity パッケージ 3.37.0、dispatcher 3.18.4、project runner 3.15.0。
- macOS の Editor で計測した。入力とコードの変更は Play Mode、ダイアログは Edit Mode（ビルドしたプレイヤーではない）。Game ビューは 2361x826 だった。
- テスト用の画面：Play Mode に入ると、下のプローブのスクリプトが Screen Space - Overlay の Canvas を作り、uGUI の Button（クリック回数をログに出す）、ドラッグ用の箱（`IBeginDragHandler` / `IDragHandler` / `IEndDragHandler`。ドラッグすると箱が動く）、長押し用の箱（`IPointerDownHandler` / `IPointerUpHandler`。押されていた秒数をログに出す）を置く。キーは 3 つの読み方で同時にログに出す：(a) デバイスを直接読む `Keyboard.current.spaceKey.wasPressedThisFrame` / `isPressed`、(b) InputAction のポーリング `action.WasPressedThisFrame()` / `action.IsPressed()`、(c) InputAction のコールバック `started` / `performed` / `canceled`。
- コンパイル、テスト、出力量、スキルは、同じ日に同じ版で、2 回目の計測として測った。行に書いていない限り Edit Mode。Unity はずっと背面（ほかのアプリケーションが前面）だった。テストはこの文書の最後にあるプローブのテスト。

## 結果：公式 Unity CLI

使ったコマンドは `unity command runtime simulate_pointer` と `unity command runtime simulate_key` です。

| 操作 | 結果 |
|---|---|
| Unity が背面のときのすべてのコマンド（Game ビューにフォーカスがない） | どのコマンドも成功を報告するが、ゲームには何も届かない。原因は Input System の既定値 `editorInputBehaviorInPlayMode = PointersAndKeyboardsRespectGameViewFocus` |
| `editor focus` | Unity は前面に来るが、フォーカスはほかの Editor ウィンドウ（Project Settings）に残る。`editor invoke_menu "Window/General/Game"` で Game ビューにフォーカスしてはじめて、入力がゲームに届く。Unity が背面のときは、`invoke_menu` だけではフォーカスしない |
| 以下の行はすべて Game ビューにフォーカスした状態 | |
| ボタンをクリック（`--action click`） | ゲームに届く（onClick が 1 回発火） |
| ドラッグ（`down`、`move` で +200px、`up`） | ドラッグにならない。`BeginDrag` は届かず、ポインターアップは移動先で `dragging=False` のまま届く。間に 4 回の `move`（+20、+60、+120、+200）を挟むと、ポインターアップは最初の `move` の位置で届いた。`move` を送るとボタンが離される |
| 1.5 秒の長押し（`down`、シェルで 1.5 秒待ってから `up`） | ゲームに届くが、箱が押されていた時間は 2.243〜2.566 秒だった。コマンドはそれぞれ 0.7〜1.1 秒かかる（最初の 1 つは 2.5 秒） |
| `simulate_key --key Space`（press = 押して離す） | (a) `wasPressedThisFrame` も `isPressed` も一度も true にならない。(b) `WasPressedThisFrame()` は一度も true にならない。(c) コールバックの `started`、`performed`、`canceled` が同じフレームで届く |
| W を `--action down`、1 秒後に `--action up` | (a) `isPressed` は約 2.05 秒 true。`wasPressedThisFrame` は一度も true にならない。(b) `IsPressed()` は true。`WasPressedThisFrame()` は一度も true にならない。(c) down で `started` と `performed`、up で `canceled` が届く |

公式の実装（パッケージの `Runtime/Commands/RuntimeInputCommand.cs`）は、`InputSystem.QueueEvent` で状態イベントを積み、その直後に `InputSystem.Update()` を呼びます。これは、押下がゲームのフレームの外で処理されるため、フレームごとの押下を調べる `Update` のコードからは見えない、ということと辻褄が合います。

## 結果：uloop

Unity は背面で、Finder が前面にありました（`Application.isFocused` は false）。

| 操作 | 結果 |
|---|---|
| `screenshot --capture-mode rendering --annotate-elements --elements-only` | 3 つの要素すべてについて `SimX` / `SimY` を返す。ボタンと長押し用の箱は `Interaction: Click`、ドラッグ用の箱は `Interaction: Drag` |
| `simulate-mouse-ui --action Click` | ゲームに届く（onClick が 1 回発火） |
| `simulate-mouse-ui --action Drag`（+200px） | 1 つのコマンドでドラッグする：`BeginDrag`、56 回の `Drag` イベント、`EndDrag`。箱は目標の位置まで動く |
| `simulate-mouse-ui --action LongPress --duration 1.5` | 箱が押されていた時間は 1.512 秒だった |
| `simulate-keyboard --action Press --key Space` | (a) `wasPressedThisFrame` が true。キーは 5 フレーム（0.027〜0.031 秒）押されたまま。(b) `WasPressedThisFrame()` が true。(c) `started` と `performed`、その 5 フレーム後に `canceled` |
| `simulate-keyboard --action Press --key W --duration 1` | 1.004〜1.013 秒押されていた。(a)、(b)、(c) のすべてが受け取る |
| 実行後 | Finder は前面のまま。uloop は Unity を前面に出さなかった |

## 結果：Play Mode でのコードの変更

プローブは 1 秒ごとに、属性の無い private メソッド（`PlainVersion`）から `plain=<version>` を、public の `[MethodReload]` メソッド（`TaggedVersion`）から `tagged=<version>` をログに出します。Play Mode の間、Unity は背面でした。

| 手順 | 公式 `script.methodreload reload <file>` | uloop `hot-reload` |
|---|---|---|
| 両方のメソッドのバージョン文字列を変える | `TaggedVersion` だけを反映した（結果には `OfficialCliProbe.TaggedVersion` が並んだ）。`plain` はエラーも出ずに古いバージョンのまま | 両方を反映した（`PatchedTotal=2`） |
| public フィールド `ExtraCounter` を足し、`TaggedVersion` でインクリメントする | コンパイルに失敗した：CS1061、`'OfficialCliProbe' does not contain a definition for 'ExtraCounter'`。何も反映されなかった | 反映した。フィールドの値はログの中で増えていった |

## 結果：Edit Mode でのモーダルダイアログ

`EditorApplication.delayCall` から `EditorUtility.DisplayDialog("Probe dialog", ..., "OK", "Cancel")` でダイアログを開き、開いたままの状態で各コマンドを実行しました。

| コマンド | 結果 | 時間 |
|---|---|---|
| `unity status` | Editor を `unreachable` と報告した（exit 12）。ダイアログには触れない | 5.3 s |
| `unity command console status`（メインスレッドを必要としない） | 応答した | 1.1 s |
| `unity command scene list_open`（メインスレッドを必要とする） | 60 秒のタイムアウトまで待ってから exit 18：モーダルダイアログが開いていて、どのコマンドも応答できないので Editor で閉じるように、という内容。ダイアログのタイトルとボタンは出なかった | 61.1 s |
| `unity command editor dialog` | `No command named 'editor dialog' is available.` | 0.7 s |
| `uloop status` | `BlockedByDialog`。タイトル、本文、ボタン付き | 1.3 s |
| `uloop get-dialogs` | タイトル、本文、ボタン | 0.2 s |
| `uloop get-hierarchy` | `BLOCKED_BY_DIALOG`："was not run" | 1.2 s |
| `uloop press-dialog-button --label Cancel` | Cancel を押した。ダイアログは閉じた | 0.6 s |
| `uloop status`（押したあと） | `Ready` | 0.1 s |

## 結果：コンパイル

公式は、コンパイルの完了を待つ `unity recompile`、uloop は `uloop compile` です。毎回の実行の前に、プローブのスクリプトにある定数の値を変えました。

| 手順 | 公式 `unity recompile` | uloop `compile` |
|---|---|---|
| コンパイルが通る変更、3 回 | 6.4 s、5.1 s、3.0 s。その次のコマンドは 0.8 s、1.4 s、3.1 s かかった | 6.2 s、6.5 s、5.2 s で、そのうちドメインリロードが約 3 s。その次のコマンドは 0.2〜0.8 s かかった |
| コンパイルエラーになる変更 | 3.2 s で exit 6。エラーごとのファイル、行、列、エラー番号、メッセージを持つ `errors` | 1.7 s で exit 1。エラーごとのメッセージ（行と列を含む）、ファイル、行を持つ `Errors` |
| エラーが残ったまま何も変えずに、同じコマンドをもう一度 | exit 6："Scripts still have compile errors; nothing was recompiled. Read them with the console get command." エラーは一覧されなかった | 1 回目と同じエラー |
| コンパイルが始まって 1 秒後に送った別のコマンド | `unity command scene list_open` は、コンパイルが終わる前に 1.9 s で応答した | `uloop get-hierarchy` は、コンパイルを待って 12.6 s で応答した |

`unity command script recompile` は非同期の形です。コンパイルを始めてすぐに戻り、結果は `script recompile_status` を繰り返し呼んで受け取ります。

## 結果：テストの実行

プローブのテストはこの文書の最後にあります。EditMode の `Passes`、`Fails`（3 を期待し、2 を得る）、`TakesFiveSeconds`、PlayMode の `PassesAfterFrames` と `FailsAfterFrame` です。

| 手順 | 公式 `unity command test run` | uloop `run-tests` |
|---|---|---|
| EditMode、失敗するテストが 1 つ | `--mode editor`：15.0 s で exit 6。スタックトレース付きの、全テストの表 | 14.5 s で exit 1。メッセージ、ファイル、行を持つ `FailedTests` |
| `Fails` を 2 を期待するように変えて保存し、コンパイルせずにもう一度実行 | 古いコードで走った："Expected: 3 But was: 2" で失敗したままで、12.0 s で exit 6。警告はなかった | 先にコンパイルし（結果に `CompileNote`）、そのあと通った：20.3 s で exit 0 |
| PlayMode、結果を待つ | `--async-tests` なしの `--mode playmode`：1.2 s で exit 2、"PlayMode tests cannot run synchronously over HTTP ... Re-run asynchronously (--async-tests) and poll the test status command" | `--test-mode PlayMode`：1 つのコマンドで結果まで、9.6 s |
| PlayMode、非同期 | `--async-tests` のあと `test status` を 5 回呼び、合計約 15 s | — |
| PlayMode、開いているシーンに未保存の変更がある | Unity が「Scene(s) Have Been Modified」（Save / Don't Save / Cancel）を出し、実行はそこで止まった。`test status` は実行中と報告し続け、Cancel を押してから 8 s 以上たっても同じだった。`test cancel` で取り消せた | `--unsaved-changes fail`：1.1 s で、`ExecutionFailed` と未保存のシーンの名前を返して止まった。`--unsaved-changes discard`：変更を破棄し、確認なしで 9.6 s で実行した。既定の `save` は計測していない |
| 失敗したテストだけを再実行 | `test run` にはない。トップレベルの `unity test --rerun-failed` は、プロジェクトがすでに Editor で開かれているため拒否した（1.3 s で exit 6） | `--rerun-failed`：前回の EditMode の実行で失敗した 1 つのテストだけを、8.7 s で実行した |

Unity が編集されたスクリプトを取り込むのは、Auto Refresh が有効な状態で前面に来たとき、またはコマンドがコンパイルしたときです。`test run` はどちらもしないので、Unity が背面のときは前回のコンパイルのときのコードで走りました。上のコンパイルの結果では、`unity recompile` は Unity が背面のままで編集をコンパイルしました。

## 結果：出力量

サイズは各コマンドが出力したバイト数（stdout と stderr）で、`wc -c` で数えました。トークンには換算していません。

| 読んだもの | 公式 | uloop |
|---|---|---|
| Play Mode 中にゲームのコードの `Debug.Log` が出した、直近 20 件のログ | `console get --tail 20 --result-only`：9,796 バイト。どのログにもスタックトレースが付いていて、外すパラメーターはない | `get-logs --max-count 20`：2,240 バイト。`--include-stack-trace` 付きで 7,099 |
| `execute-dynamic-code` で実行したコード（スタックトレースが深い）の `Debug.Log` が出した、直近 20 件のログ | `console get --tail 20`：50,674 バイト（`--result-only` 付きで 52,115） | `get-logs --max-count 20`：2,184 バイト |
| シーンの階層、GameObject 8 個 | `scene get_hierarchy --result-only`：2,430 バイト | `get-hierarchy`：出力は 208 バイトで、それとは別に階層を書いた 2,931 バイトの JSON ファイル |
| Game ビューのスクリーンショット | `capture game_view --result-only`：42,231 バイト。PNG を base64 で結果に入れる（`--output-path` を付けるとパスだけ） | `screenshot`：827 バイト。PNG はファイルに保存し、結果にはそのパスが入る |
| タイプミスのある C# のコード片 `UnityEngine.GameObject.Fnd("Main Camera")` | `script eval`：147 バイト | `execute-dynamic-code`：2,163 バイト（パッケージ 3.37.0）。大半は包んだコードと、結果の中で重複したフィールド |
| コマンド名のタイプミス `scene get_hierarchyy` / `get-hierarchyy` | 90 バイト、候補 1 つ | 624 バイト、候補 5 つと `NextActions` |
| オプションのタイプミス `console get --tial 5` / `get-logs --max-cont 5` | 725 バイト、使い方の全文 | 509 バイト、"Did you mean" |

## 結果：エージェントのスキル

- 公式 Unity CLI 1.3.0（`unity skill show`）：スキルは 37 個。`unity-cli` の SKILL.md は 20,433 バイト、Editor のコマンドを扱う `unity-pipeline` は 18,361 バイト。その references には `playmode-verification-loop.md`（18,993 バイト）と `common-workflows.md`（29,064 バイト）がある。
- uloop（パッケージ 3.37.0）：スキルは 21 個で、ほとんどはコマンドごとに 1 つ。どの SKILL.md も 8,000 バイト以下：`get-logs` 1,496 バイト、`compile` 7,991、`run-tests` 7,501、`screenshot` 7,665、`simulate-keyboard` 7,505。コンパイルし、テストを実行し、ログを読み、スクリーンショットを撮るループでは、4 つのスキル、合計 24,653 バイトを読み込む。
- リリース済みの Codex は、8,000 バイトを超える SKILL.md の本文をプロンプトに入れるときに切り詰める。このリポジトリがスキルをその大きさまでに抑えているのはそのため。公式の 2 つのスキルが切り詰められるかどうかは確かめていない。

## 差が見られなかったもの

- コンパイルの時間（上のコンパイルの結果を参照）。
- Play Mode の開始：`editor.playmode start` は 1.2 s で戻り、直後に `isPlaying` は true だった。
- EditMode のテストの実行時間：15.0 s と 14.5 s。
- コマンド名のタイプミス：どちらも正しいコマンドを提案した。

## そのほかに見たこと

- Pipeline パッケージを 0.8.0-exp.1 から 1.0.1 に上げると、1.0 で `[CodeReload]` が `[MethodReload]`（名前空間 `Unity.Pipeline.MethodReload`）に改名されたため、既存のスクリプトがコンパイルできなくなり、Editor は「Enter Safe Mode?」の確認で止まった。`unity status --until-ready --timeout 400` は `starting` を報告し続け、ダイアログには触れなかった。`unity pipeline editors` は `serverReachable=false` を示し、`safeMode` の列は空だった。
- Unity 6000.5.8f1 では、`unity command editor dialog` は `No command named 'editor dialog' is available.` を返した。公式 CLI のリリースノート（1.0.0-beta.16、2026-11-03）には "In Unity Editor versions that support it" と "needs an Editor that serves its own endpoint" とある。CLI 1.3.0 のリリースノートには "Only Unity 7.0 Editors answer these commands." とある。
- 公式 CLI 1.3.0 の `unity open` には、Editor がコマンドを受け付けられるようになるまで待つ `--until-ready` がある。
- 公式の `test run`（`filter` は部分一致、`filter-type` は TestName、Assembly、Category のいずれか）、`console get`（`tail` / `level` / `since`）、`scene get_hierarchy`（シーン全体）、`editor.playmode start` / `pause` / `stop`（1 フレームずつ進める手段はない）は、Pipeline 1.0 のコマンドリファレンスでも既存の表の行のとおりだった。
- コマンドの往復時間（ウォームアップを 1 回したあとの 5 回の中央値。Editor は Edit Mode で何もしておらず、背面）：`unity command console get --tail 10` は 0.71 s、`uloop get-logs --max-count 10` は 0.10 s。`unity command scene get_hierarchy` は 0.84 s、`uloop get-hierarchy` は 0.10 s。2026-12-05 に測り直すと、公式は 1.05 s と 1.08 s、uloop はどちらも 0.10 s だった（`get-logs` は別の 5 回で 0.17 s）。同じ 2 つの公式のコマンドを、1 つのプロセスが Editor につながったままになる `unity shell --protocol ndjson` で送ると、0.06 s と 0.16 s だった。shell の起動から最初の応答までは 0.31 s。`unity --version` は 0.03 s なので、1 回ずつ実行したときの時間のうち、プロセスの起動のぶんはわずかだった。
- EditMode のプローブの実行が `TakesFiveSeconds` にある間、実行開始の 2 s 後と 4 s 後に送った `unity command scene list_open` は、実行を待ってから、2 回ともテストの一時シーン（名前とパスが空、ルートオブジェクト 2 個）を返した。同じように送った `uloop get-hierarchy` は、実行を待って SampleScene（GameObject 8 個）を返した。2 つは別のコマンドで、これは 2 回の試行で見たもの。
- 非同期の PlayMode の実行のあと、最後の `unity command test status --result-only` は "Unknown error"（exit 6）を返し、`--result-only` なしの `test status` は結果を返した。公式ドキュメントに出てくる `test results` は "No command named 'test results'" を返した。どれも 1 回だけ見たもの。

## 試していないこと

- ビルドしたプレイヤー（公式 CLI は `--runtime` でプレイヤーにも入力を送れる）
- IL2CPP、Windows、Linux
- UI Toolkit のランタイムパネルへの入力
- 従来の Input Manager を使うプロジェクト
- `PlayerInput` コンポーネントの Send Messages または Unity Events の動作で入力を受け取るゲーム
- Unity 7.0 以降でのダイアログのコマンド。公式の `editor dialog` のコマンドに応答するのは、この版以降の Editor だけ。
- Unity が前面のときのテストの実行。この場合、公式の `test run` が始まる前に、Auto Refresh が編集されたスクリプトを取り込む
- 既定の `run-tests --unsaved-changes save`
- 公式 CLI の `unity open --batchmode` と `unity build`。README のこの 2 つの行は、公式 CLI 1.3.0 の help とリリースノートに書いてあることを書いた

## 計測のやり直し方

1. Input System パッケージ（Active Input Handling: Input System）を入れた Unity 6.x のプロジェクトに、両方のツールを入れます：`unity pipeline install --force` と uloop のパッケージ。EventSystem に入力モジュールが無いか、すでに `InputSystemUIInputModule` があるシーンを使います。プローブは、EventSystem に入力モジュールが無いときだけ `InputSystemUIInputModule` を足します。
2. 下のプローブのスクリプトを `Assets/` の下に置き、コンパイルします。
3. Play Mode に入る前に、3 つの要素がすべて画面に入るよう、Game ビューの幅を 800 ピクセル以上にします。計測では 2361x826 を使いました（たとえば `uloop set-game-view-size --width 2361 --height 826`）。Play Mode に入ります。プローブは、ボタン、ドラッグ用の箱、長押し用の箱の画面上の中心（原点は左下）を、`[PROBE] layout ...` としてログに出します。
4. 公式 CLI：先に Game ビューにフォーカスし（`unity command editor focus`、続けて `unity command editor invoke_menu "Window/General/Game"`）、その座標で `unity command runtime simulate_pointer` / `simulate_key` を実行します。
5. uloop：ほかのアプリケーション（たとえば Finder）を前面に出して Unity を背面にし、`uloop screenshot --capture-mode rendering --annotate-elements --elements-only`（原点は左上）で座標を取り、`uloop simulate-mouse-ui` / `uloop simulate-keyboard` を実行します。
6. `[PROBE]` の行を、`uloop get-logs --search-text "[PROBE]"` または `unity command console get` で読みます。
7. コードの変更：Play Mode で `PlainVersion` と `TaggedVersion` のバージョン文字列を書き換え、`unity command script.methodreload reload <absolute path of the probe file>` または `uloop hot-reload` を実行して、`[PROBE] reload` の行を読みます。新しいフィールドを確かめるには、`public int ExtraCounter;` を足し、`TaggedVersion` でインクリメントしてログの行に含めてから、`unity command script.methodreload reload` と `uloop hot-reload` をこの順に実行します。ファイルは Unity が背面のときに編集し、両方のコマンドを実行し終えるまで背面のままにします。Auto Refresh が有効な状態で Unity が前面に来ると、Unity が自分で変更をコンパイルするので、どちらのツールが何を反映したのかが結果からわからなくなります。
8. ダイアログ：Edit Mode で `uloop execute-dynamic-code --code 'UnityEditor.EditorApplication.delayCall += () => UnityEditor.EditorUtility.DisplayDialog("Probe dialog", "A dialog opened by the comparison probe.", "OK", "Cancel"); return "scheduled";'` を実行し、ダイアログが開いている間に上の表のコマンドを実行します。
9. コンパイル：`public static class CompileProbe { public const string Version = "c1"; }` のような、定数を持つスクリプトを足します。`unity recompile` と `uloop compile` を実行するたびに、その前に値を変えます。エラーの行では、存在しない名前を参照するようにします。
10. テスト：下のプローブのテストを足します。Unity が背面のまま、`unity command test run --mode editor` と `uloop run-tests --filter-type class --filter-value ProbeEditModeTests` を実行します。古いコードの行では、`Fails` を 2 を期待するように変えて保存し、公式のコマンドを先に実行します。`uloop run-tests` は編集をコンパイルし、それ以降はどちらのツールも新しいコードを実行するためです。未保存のシーンの行では、開いているシーンを保存せずに変え（たとえば GameObject を動かす）、PlayMode のテストを実行します。
11. 出力量：出力量の表の各コマンドを `wc -c` にパイプします。
12. スキル：`unity skill show` が出す各 SKILL.md と、このリポジトリの `Packages/src/Editor/FirstPartyTools/<Tool>/Skill/SKILL.md` と `Packages/src/Editor/CliOnlyTools~/<Tool>/Skill/SKILL.md` のバイト数を数えます（`internal: true` が付いたスキルはインストールされません）。
13. `unity shell` での往復時間：`unity shell --protocol ndjson` を起動し、`{"id":1,"argv":["command","console","get","--tail","10"]}` のような JSON を 1 行に 1 つずつ送り、同じ `id` の行が返るまでの時間をリクエストごとに測ります。

### プローブのスクリプト

```csharp
using System.Collections;
using Unity.Pipeline.MethodReload;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Builds a uGUI test surface when Play Mode starts and logs, with a [PROBE] prefix, which
// simulated pointer and keyboard input actually reaches it.
public sealed class OfficialCliProbe : MonoBehaviour
{
    private int _clickCount;
    private float _spacePressedAt = -1f;
    private int _spacePressedFrame = -1;
    private float _wPressedAt = -1f;
    private int _wPressedFrame = -1;
    private int _wHeldFrames;
    private bool _spaceLevel;
    private bool _wLevel;
    private bool _mouseLevel;
    private bool _forwardActionLevel;
    private InputAction _jumpAction;
    private InputAction _forwardAction;
    private float _nextReloadLogAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject host = new GameObject("OfficialCliProbe");
        host.AddComponent<OfficialCliProbe>();
    }

    private IEnumerator Start()
    {
        CreateActions();
        EnsureInputModule();
        Canvas canvas = CreateCanvas();
        RectTransform button = CreateButton(canvas.transform);
        RectTransform drag = CreateBox(canvas.transform, "DragBox", new Vector2(0f, 0f), new Color(0.2f, 0.6f, 1f));
        drag.gameObject.AddComponent<OfficialCliDragProbe>();
        RectTransform hold = CreateBox(canvas.transform, "HoldBox", new Vector2(300f, 0f), new Color(1f, 0.6f, 0.2f));
        hold.gameObject.AddComponent<OfficialCliHoldProbe>();

        // Layout settles after the first frame, so read screen positions only then.
        yield return null;
        Debug.Log($"[PROBE] layout screen={Screen.width}x{Screen.height} button={ScreenCenter(button)} drag={ScreenCenter(drag)} hold={ScreenCenter(hold)}");
    }

    private void Update()
    {
        LogReloadVersions();
        // Action-level polling is the other common way games read input, next to the callbacks.
        if (_jumpAction.WasPressedThisFrame())
        {
            Debug.Log($"[PROBE] action jump WasPressedThisFrame frame={Time.frameCount}");
        }

        if (_forwardAction.WasPressedThisFrame())
        {
            Debug.Log($"[PROBE] action forward WasPressedThisFrame frame={Time.frameCount}");
        }

        LogLevel("action forward IsPressed", _forwardAction.IsPressed(), ref _forwardActionLevel);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        LogSpace(keyboard.spaceKey);
        LogW(keyboard.wKey);
        // Edge checks such as wasPressedThisFrame miss a press that was processed outside the player
        // loop, so also log level changes the game would see by polling isPressed.
        LogLevel("space", keyboard.spaceKey.isPressed, ref _spaceLevel);
        LogLevel("w", keyboard.wKey.isPressed, ref _wLevel);
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            LogLevel($"mouseLeft pos={mouse.position.ReadValue()}", mouse.leftButton.isPressed, ref _mouseLevel);
        }
    }

    // Logs once a second which body of each method runs, so a reload shows up as a new version.
    private void LogReloadVersions()
    {
        if (Time.realtimeSinceStartup < _nextReloadLogAt)
        {
            return;
        }

        _nextReloadLogAt = Time.realtimeSinceStartup + 1f;
        Debug.Log($"[PROBE] reload plain={PlainVersion()}");
        TaggedVersion();
    }

    private string PlainVersion()
    {
        return "v1";
    }

    [MethodReload]
    public void TaggedVersion()
    {
        Debug.Log("[PROBE] reload tagged=v1");
    }

    private void CreateActions()
    {
        _jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
        _forwardAction = new InputAction("Forward", InputActionType.Button, "<Keyboard>/w");
        SubscribeCallbacks(_jumpAction, "jump");
        SubscribeCallbacks(_forwardAction, "forward");
        _jumpAction.Enable();
        _forwardAction.Enable();
    }

    private static void SubscribeCallbacks(InputAction action, string name)
    {
        action.started += _ => LogCallback(name, "started");
        action.performed += _ => LogCallback(name, "performed");
        action.canceled += _ => LogCallback(name, "canceled");
    }

    private static void LogCallback(string name, string phase)
    {
        Debug.Log($"[PROBE] callback {name} {phase} frame={Time.frameCount} t={Time.realtimeSinceStartup:F3}");
    }

    private void OnDestroy()
    {
        _jumpAction?.Dispose();
        _forwardAction?.Dispose();
    }

    private static void LogLevel(string name, bool value, ref bool last)
    {
        if (value == last)
        {
            return;
        }

        last = value;
        Debug.Log($"[PROBE] level {name} -> {value} frame={Time.frameCount} t={Time.realtimeSinceStartup:F3}");
    }

    private void LogSpace(KeyControl key)
    {
        if (key.wasPressedThisFrame)
        {
            _spacePressedAt = Time.realtimeSinceStartup;
            _spacePressedFrame = Time.frameCount;
            Debug.Log($"[PROBE] space pressed frame={Time.frameCount} isPressed={key.isPressed} releasedSameFrame={key.wasReleasedThisFrame}");
        }

        if (key.wasReleasedThisFrame && _spacePressedFrame >= 0)
        {
            Debug.Log($"[PROBE] space released frame={Time.frameCount} heldFrames={Time.frameCount - _spacePressedFrame} heldSeconds={Time.realtimeSinceStartup - _spacePressedAt:F3}");
            _spacePressedFrame = -1;
        }
    }

    private void LogW(KeyControl key)
    {
        if (key.wasPressedThisFrame)
        {
            _wPressedAt = Time.realtimeSinceStartup;
            _wPressedFrame = Time.frameCount;
            _wHeldFrames = 0;
            Debug.Log($"[PROBE] w pressed frame={Time.frameCount}");
        }

        if (key.isPressed)
        {
            _wHeldFrames++;
        }

        if (key.wasReleasedThisFrame && _wPressedFrame >= 0)
        {
            Debug.Log($"[PROBE] w released heldFramesWithIsPressed={_wHeldFrames} heldSeconds={Time.realtimeSinceStartup - _wPressedAt:F3}");
            _wPressedFrame = -1;
        }
    }

    private static void EnsureInputModule()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem");
            eventSystem = eventSystemObject.AddComponent<EventSystem>();
        }

        // The sample scene's EventSystem has no input module, and uGUI receives nothing without one.
        if (eventSystem.GetComponent<BaseInputModule>() == null)
        {
            eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    private static Canvas CreateCanvas()
    {
        GameObject canvasObject = new GameObject("ProbeCanvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Draw above the scene's own canvas so raycasts reach the probe elements first.
        canvas.sortingOrder = 100;
        canvasObject.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    private RectTransform CreateButton(Transform parent)
    {
        RectTransform rect = CreateBox(parent, "ClickButton", new Vector2(-300f, 0f), new Color(0.3f, 0.9f, 0.4f));
        Button button = rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener(OnButtonClicked);
        return rect;
    }

    private void OnButtonClicked()
    {
        _clickCount++;
        Debug.Log($"[PROBE] button clicked count={_clickCount}");
    }

    private static RectTransform CreateBox(Transform parent, string name, Vector2 anchoredPosition, Color color)
    {
        GameObject box = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = box.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(150f, 150f);
        rect.anchoredPosition = anchoredPosition;
        box.GetComponent<Image>().color = color;
        return rect;
    }

    private static string ScreenCenter(RectTransform rect)
    {
        Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.position);
        return $"({point.x:F0},{point.y:F0})";
    }
}

// Logs the drag callbacks a box receives and moves the box with the pointer.
public sealed class OfficialCliDragProbe : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private int _dragEvents;

    public void OnPointerDown(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag-box down at={eventData.position}");
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag-box up at={eventData.position} dragging={eventData.dragging}");
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        _dragEvents = 0;
        Debug.Log($"[PROBE] drag begin at={eventData.position}");
    }

    public void OnDrag(PointerEventData eventData)
    {
        _dragEvents++;
        transform.position += (Vector3)eventData.delta;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] drag end at={eventData.position} dragEvents={_dragEvents} boxNow={RectTransformUtility.WorldToScreenPoint(null, transform.position)}");
    }
}

// Logs how long a box was held between pointer down and up.
public sealed class OfficialCliHoldProbe : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private float _downAt;
    private int _downFrame;

    public void OnPointerDown(PointerEventData eventData)
    {
        _downAt = Time.realtimeSinceStartup;
        _downFrame = Time.frameCount;
        Debug.Log($"[PROBE] hold down frame={Time.frameCount}");
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Debug.Log($"[PROBE] hold up heldFrames={Time.frameCount - _downFrame} heldSeconds={Time.realtimeSinceStartup - _downAt:F3}");
    }
}
```

### プローブのテスト

`Assets/OfficialCliProbe/Tests/EditMode/ProbeEditModeTests.asmdef`：

```json
{
    "name": "ProbeEditModeTests",
    "references": ["UnityEngine.TestRunner", "UnityEditor.TestRunner"],
    "includePlatforms": ["Editor"],
    "overrideReferences": true,
    "precompiledReferences": ["nunit.framework.dll"],
    "defineConstraints": ["UNITY_INCLUDE_TESTS"],
    "autoReferenced": false
}
```

`Assets/OfficialCliProbe/Tests/EditMode/ProbeEditModeTests.cs`：

```csharp
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;

// EditMode tests for comparing how each tool runs tests and reports results.
public sealed class ProbeEditModeTests
{
    /// <summary>Always passes.</summary>
    [Test]
    public void Passes()
    {
        Assert.That(1 + 1, Is.EqualTo(2));
    }

    /// <summary>Always fails, so the report shows a failure.</summary>
    [Test]
    public void Fails()
    {
        Assert.That(1 + 1, Is.EqualTo(3));
    }

    /// <summary>Yields Editor frames for about five seconds, so another command can be sent while it runs.</summary>
    [UnityTest]
    public IEnumerator TakesFiveSeconds()
    {
        double end = EditorApplication.timeSinceStartup + 5.0;
        while (EditorApplication.timeSinceStartup < end)
        {
            yield return null;
        }

        Assert.Pass();
    }
}
```

`Assets/OfficialCliProbe/Tests/PlayMode/ProbePlayModeTests.asmdef`：

```json
{
    "name": "ProbePlayModeTests",
    "references": ["UnityEngine.TestRunner"],
    "overrideReferences": true,
    "precompiledReferences": ["nunit.framework.dll"],
    "defineConstraints": ["UNITY_INCLUDE_TESTS"],
    "autoReferenced": false
}
```

`Assets/OfficialCliProbe/Tests/PlayMode/ProbePlayModeTests.cs`：

```csharp
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

// PlayMode tests for comparing how each tool runs tests and reports results.
public sealed class ProbePlayModeTests
{
    /// <summary>Passes after a few frames.</summary>
    [UnityTest]
    public IEnumerator PassesAfterFrames()
    {
        yield return null;
        yield return null;
        Assert.Pass();
    }

    /// <summary>Fails after a frame, so the report shows a failure.</summary>
    [UnityTest]
    public IEnumerator FailsAfterFrame()
    {
        yield return null;
        Assert.That(1 + 1, Is.EqualTo(3));
    }
}
```
