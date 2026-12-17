# 公式 Unity CLI との比較（実測）

[English](unity-cli-comparison.md) | 日本語

この文書は、[README](../README_ja.md) の比較表の裏付けです。環境、コマンド、生の結果を記録しているので、どちらかのツールが新しい版を出したときに同じ計測をやり直せます。最初の計測は 2026-12-05 に Pipeline 1.0.1 で行い、2026-12-16 に Pipeline 1.1.0 で、ウィンドウのある Editor と batch mode の Editor の両方で測り直しました。

## 版と環境

- macOS、Unity 6000.5.8f1、Input System 1.20.0（Active Input Handling: Input System only）、uGUI 2.5.0。EventSystem は `InputSystemUIInputModule` を使う。
- 公式：Unity CLI 1.3.0、`com.unity.pipeline` 1.1.0（2026-12-05 は 1.0.1）。
- uloop：Unity パッケージ 3.39.14、dispatcher 3.21.3、project runner 3.17.4（2026-12-05 はパッケージ 3.37.0、dispatcher 3.18.4、project runner 3.15.0）。
- macOS の Editor で計測した。入力とコードの変更は Play Mode、ダイアログは Edit Mode（ビルドしたプレイヤーではない）。ウィンドウのある Editor では Game ビューは 2361x826 だった。batch mode での計測は別の節に書いた。
- テスト用の画面：Play Mode に入ると、下のプローブのスクリプトが Screen Space - Overlay の Canvas を作り、uGUI の Button（クリック回数をログに出す）、ドラッグ用の箱（`IBeginDragHandler` / `IDragHandler` / `IEndDragHandler`。ドラッグすると箱が動く）、長押し用の箱（`IPointerDownHandler` / `IPointerUpHandler`。押されていた秒数をログに出す）を置く。キーは 3 つの読み方で同時にログに出す：(a) デバイスを直接読む `Keyboard.current.spaceKey.wasPressedThisFrame` / `isPressed`、(b) InputAction のポーリング `action.WasPressedThisFrame()` / `action.IsPressed()`、(c) InputAction のコールバック `started` / `performed` / `canceled`。
- 2026-12-05 は、コンパイル、テスト、出力量、スキルを、同じ日に同じ版で、2 回目の計測として測った。行に書いていない限り Edit Mode。2026-12-16 は、入力、コードの変更、ダイアログ、コンパイル、テスト（失敗したテストだけの再実行を除く）、出力量を測り直し、batch mode の計測を加えた。Unity はずっと背面（ほかのアプリケーションが前面）だった。テストはこの文書の最後にあるプローブのテスト。

## 結果：公式 Unity CLI

使ったコマンドは `unity command runtime simulate_pointer` と `unity command runtime simulate_key` で、Pipeline は 1.1.0 です。Unity はずっと背面で、Game ビューにフォーカスする操作はしていません。コマンドはそれぞれ 0.72〜1.1 秒かかりました。

| 操作 | 結果 |
|---|---|
| ボタンをクリック（`--action click`） | ゲームに届く（onClick が 1 回発火） |
| ドラッグ（`down`、`move` で +200px、`up`） | ドラッグになる：`BeginDrag`、1 回の `Drag`、`EndDrag`。箱は目標の位置まで動く。コマンドはそれぞれ 1.05〜1.1 秒かかる |
| 1.5 秒の長押し（`down`、シェルで 1.5 秒待ってから `up`） | ゲームに届く。箱が押されていた時間は 2.335 秒だった |
| `simulate_key --key Space`（press = 押して離す） | (a) `wasPressedThisFrame` が true。キーは 1 フレーム（0.002 秒）押されていた。(b) `WasPressedThisFrame()` が true。(c) `started` と `performed`、その 1 フレーム後に `canceled` |
| W を `--action down`、1 秒後に `--action up` | (a)、(b)、(c) のすべてが受け取る。1.781 秒押されていた |
| 実行後 | ほかのアプリケーションは前面のまま。公式 CLI は Unity を前面に出さなかった |

Pipeline 1.0.1（2026-12-05）では、Unity が背面のあいだは何もゲームに届きませんでした。原因は Input System の既定値 `editorInputBehaviorInPlayMode = PointersAndKeyboardsRespectGameViewFocus` です。Game ビューにフォーカスしても (a) と (b) は押した瞬間を受け取れず、`move` を送るとボタンが離されるのでドラッグできませんでした。Pipeline 1.1.0 の変更履歴には、その修正が並んでいます。Editor にフォーカスがないときや batch mode でも入力がゲームに届く（UUM-153625）、ゲームのスクリプトが次のフレームで押下とクリックを受け取れる（UUM-153624）、後の `simulate_pointer` や `simulate_key` が、前の呼び出しで押したままのボタンやキーを離さない（UUM-163285）、の 3 つです。

## 結果：uloop

Unity は背面で、ほかのアプリケーションが前面にありました。

| 操作 | 結果 |
|---|---|
| `screenshot --capture-mode rendering --annotate-elements --elements-only` | 3 つの要素すべてについて `SimX` / `SimY` を返す。ボタンと長押し用の箱は `Interaction: Click`、ドラッグ用の箱は `Interaction: Drag` |
| `simulate-mouse-ui --action Click` | ゲームに届く（onClick が 1 回発火） |
| `simulate-mouse-ui --action Drag`（+200px） | 1 つのコマンドでドラッグする：`BeginDrag`、62 回の `Drag` イベント、`EndDrag`。箱は目標の位置まで動く |
| `simulate-mouse-ui --action LongPress --duration 1.5` | 箱が押されていた時間は 1.503 秒だった |
| `simulate-keyboard --action Press --key Space` | (a) `wasPressedThisFrame` が true。キーは 5 フレーム（0.018 秒）押されたまま。(b) `WasPressedThisFrame()` が true。(c) `started` と `performed`、その 5 フレーム後に `canceled` |
| `simulate-keyboard --action Press --key W --duration 1` | 1.006 秒押されていた。(a)、(b)、(c) のすべてが受け取る |
| 実行後 | ほかのアプリケーションは前面のまま。uloop は Unity を前面に出さなかった |

## 結果：Play Mode でのコードの変更

プローブは 1 秒ごとに、属性の無い private メソッド（`PlainVersion`）から `plain=<version>` を、public の `[MethodReload]` メソッド（`TaggedVersion`）から `tagged=<version>` をログに出します。Play Mode の間、Unity は背面でした。

| 手順 | 公式 `script.methodreload reload <file>` | uloop `hot-reload` |
|---|---|---|
| 両方のメソッドのバージョン文字列を変える | `TaggedVersion` だけを反映した（結果には `OfficialCliProbe.TaggedVersion` が並んだ）。`plain` はエラーも出ずに古いバージョンのまま | 両方を反映した（`PatchedTotal=2`） |
| public フィールド `ExtraCounter` を足し、`TaggedVersion` でインクリメントする | コンパイルに失敗した：CS1061、`'OfficialCliProbe' does not contain a definition for 'ExtraCounter'`。何も反映されなかった | 反映した。フィールドの値はログの中で増えていった |

2026-12-16 に Pipeline 1.1.0 で測り直しても、結果は同じでした。公式のコマンドは 2.3 s で `TaggedVersion` だけを反映し、新しいフィールドでは同じ CS1061 で失敗しました。uloop は 2.6 s で両方のメソッドを、0.4 s で新しいフィールドを反映しました。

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

2026-12-16 に Pipeline 1.1.0 で測り直しても、結果は同じでした。`unity status` は 4.9 s で `unreachable` と報告し、`console status` は 1.0 s で応答し、`scene list_open` は 60.8 s でタイムアウトしてモーダルダイアログが開いていると返しました。ダイアログのタイトルは空でした。`uloop get-hierarchy` は 1.3 s で `BLOCKED_BY_DIALOG` で止まり、`uloop press-dialog-button` は 0.8 s でダイアログを閉じました。このときは `EditorApplication.update` からダイアログを開きました。`delayCall` で予約したダイアログは、Unity が背面のあいだは開きませんでした。1.1.0 の変更履歴には、ダイアログが開いていてタイムアウトしたコマンドがダイアログの名前を示す、とあります（UUM-162523）。ただしパッケージの中でダイアログを追う部分は Unity 6000.7 以降でだけコンパイルされる（`EditorDialogStateMirror.cs` 全体が `#if UNITY_6000_7_OR_NEWER` の中にある）ので、6000.5 でタイトルが空だったことと合います。

## 結果：コンパイル

公式は、コンパイルの完了を待つ `unity recompile`、uloop は `uloop compile` です。毎回の実行の前に、プローブのスクリプトにある定数の値を変えました。

| 手順 | 公式 `unity recompile` | uloop `compile` |
|---|---|---|
| コンパイルが通る変更、3 回 | 6.4 s、5.1 s、3.0 s。その次のコマンドは 0.8 s、1.4 s、3.1 s かかった | 6.2 s、6.5 s、5.2 s で、そのうちドメインリロードが約 3 s。その次のコマンドは 0.2〜0.8 s かかった |
| コンパイルエラーになる変更 | 3.2 s で exit 6。エラーごとのファイル、行、列、エラー番号、メッセージを持つ `errors` | 1.7 s で exit 1。エラーごとのメッセージ（行と列を含む）、ファイル、行を持つ `Errors` |
| エラーが残ったまま何も変えずに、同じコマンドをもう一度 | exit 6："Scripts still have compile errors; nothing was recompiled. Read them with the console get command." エラーは一覧されなかった | 1 回目と同じエラー |
| コンパイルが始まって 1 秒後に送った別のコマンド | `unity command scene list_open` は、コンパイルが終わる前に 1.9 s で応答した | `uloop get-hierarchy` は、コンパイルを待って 12.6 s で応答した |

`unity command script recompile` は非同期の形です。コンパイルを始めてすぐに戻り、結果は `script recompile_status` を繰り返し呼んで受け取ります。

2026-12-16 に Pipeline 1.1.0 で測り直しても、結果は同じでした。3 回のコンパイルは、公式が 7.4 s、5.6 s、5.1 s、uloop が 5.7 s、5.7 s、6.3 s（そのうちドメインリロードが 2.6〜3.0 s）で、その次のコマンドは 1.2〜1.8 s と 0.2〜0.5 s でした。エラーになる変更は 2.1 s と 1.4 s でした。エラーを残したまま同じコマンドをもう一度実行すると、公式はエラーを一覧せず（0.8 s）、uloop は同じエラーを返しました（1.5 s）。コンパイルが始まって 1 秒後に送った別のコマンドは、公式が 0.9 s で応答し、uloop はコンパイルを待って 5.5 s で応答しました。

## 結果：テストの実行

プローブのテストはこの文書の最後にあります。EditMode の `Passes`、`Fails`（3 を期待し、2 を得る）、`TakesFiveSeconds`、PlayMode の `PassesAfterFrames` と `FailsAfterFrame` です。

| 手順 | 公式 `unity command test run` | uloop `run-tests` |
|---|---|---|
| EditMode、失敗するテストが 1 つ | `--mode editor`：15.0 s で exit 6。スタックトレース付きの、全テストの表 | 14.5 s で exit 1。メッセージ、ファイル、行を持つ `FailedTests` |
| `Fails` を 2 を期待するように変えて保存し、コンパイルせずにもう一度実行 | 古いコードで走った："Expected: 3 But was: 2" で失敗したままで、12.0 s で exit 6。警告はなかった | 先にコンパイルし（結果に `CompileNote`）、そのあと通った：20.3 s で exit 0 |
| PlayMode、結果を待つ | `--async-tests` なしの `--mode playmode`：1.2 s で exit 2、"PlayMode tests cannot run synchronously over HTTP ... Re-run asynchronously (--async-tests) and poll the test status command" | `--test-mode PlayMode`：1 つのコマンドで結果まで、9.6 s |
| PlayMode、非同期 | `--async-tests` のあと `test status` を 5 回呼び、合計約 15 s | — |
| PlayMode、開いているシーンに未保存の変更がある | Pipeline 1.1.0：すぐに exit 2 で断った。"Cannot run tests: there are unsaved changes (Assets/Scenes/SampleScene.unity). The Test Framework would stop on a save prompt. Run 'test run --save' to save the changes — no tests were run." 1.0.1 では、Unity が「Scene(s) Have Been Modified」（Save / Don't Save / Cancel）を出し、実行はそこで止まった。`test status` は実行中と報告し続け、Cancel を押してから 8 s 以上たっても同じで、`test cancel` で取り消せた | `--unsaved-changes fail`：0.4 s で、未保存のシーンの名前を返して止まった。`--unsaved-changes discard`：変更を破棄し、確認なしで 8.7 s で実行した。既定の `save` は計測していない |
| 失敗したテストだけを再実行 | `test run` にはない。トップレベルの `unity test --rerun-failed` は、プロジェクトがすでに Editor で開かれているため拒否した（1.3 s で exit 6） | `--rerun-failed`：前回の EditMode の実行で失敗した 1 つのテストだけを、8.7 s で実行した |

2026-12-16 に Pipeline 1.1.0 で測り直した結果です（未保存の変更の行は上の表のとおり変わった）。EditMode は 15 s と 14 s でした。古いコードの行は、公式が今回も古いコードで走り（12 s）、uloop は先にコンパイルしました（20 s）。同期の PlayMode は今回も断られ（0.9 s）、非同期の PlayMode は 4 回の問い合わせで 12 s、uloop は 9 s でした。失敗したテストだけの再実行の行は測り直していません。

Unity が編集されたスクリプトを取り込むのは、Auto Refresh が有効な状態で前面に来たとき、またはコマンドがコンパイルしたときです。`test run` はどちらもしないので、Unity が背面のときは前回のコンパイルのときのコードで走りました。上のコンパイルの結果では、`unity recompile` は Unity が背面のままで編集をコンパイルしました。

## 結果：出力量

サイズは各コマンドが出力したバイト数（stdout と stderr）で、`wc -c` で数えました。トークンには換算していません。2026-12-16 に Pipeline 1.1.0 と uloop パッケージ 3.39.14 で測りました。

| 読んだもの | 公式 | uloop |
|---|---|---|
| Play Mode 中にゲームのコードの `Debug.Log` が出した、直近 20 件のログ | `console get --tail 20 --result-only`：9,796 バイト。どのログにもスタックトレースが付いていて、外すパラメーターはない | `get-logs --max-count 20`：1,524 バイト。`--include-stack-trace` 付きで 6,383 |
| `execute-dynamic-code` で実行したコード（スタックトレースが深い）の `Debug.Log` が出した、直近 20 件のログ | `console get --tail 20`：204,907 バイト（`--result-only` 付きで 206,348） | `get-logs --max-count 20`：1,245 バイト |
| シーンの階層、GameObject 8 個 | `scene get_hierarchy --result-only`：2,430 バイト | `get-hierarchy`：1,269 バイト。階層は結果の中に入る |
| Game ビューのスクリーンショット | `capture game_view --result-only`：42,275 バイト。PNG を base64 で結果に入れる（`--output-path` を付けるとパスだけ） | `screenshot`：394 バイト。PNG はファイルに保存し、結果にはそのパスが入る |
| タイプミスのある C# のコード片 `UnityEngine.GameObject.Fnd("Main Camera")` | `script eval`：147 バイト | `execute-dynamic-code`：499 バイト |
| コマンド名のタイプミス `scene get_hierarchyy` / `get-hierarchyy` | 2,351 バイト | 474 バイト |
| オプションのタイプミス `console get --tial 5` / `get-logs --max-cont 5` | 725 バイト | 411 バイト |

2 行目のスタックトレースの深さは、ログを出した uloop のコード実行器で決まります。そのため、この行の公式の数字は 2026-12-05（パッケージ 3.37.0）の 50,674 バイトから増えました。2026-12-05 には、コマンド名のタイプミスは公式が 90 バイト（候補 1 つ）、uloop が 624 バイト（候補 5 つと `NextActions`）でした。Pipeline 1.1.0 では、知らないコマンド名に対して、意図していそうなコマンドを、それぞれの効果と説明付きで返します（UUM-163269）。`editor dialog` のときは、`editor` グループのコマンドが全部並びました。

## 結果：batch mode

2026-12-16 に macOS で、Pipeline 1.1.0 と uloop パッケージ 3.39.14 で測りました。同じプロジェクトで、次の 3 つのセッションを順に行いました。

- A：`unity open --batchmode --until-ready` で起動した Editor。コマンドラインには `-batchmode` があり、`-ignorecompilererrors` と `-nographics` はなかった。
- B：`uloop launch --batch` で起動した Editor。コマンドラインには `-batchmode -ignorecompilererrors` があった。
- C：B の Editor に公式のコマンドを送ったもの。`unity status` はこの Editor を `ready` と表示したので、1 つの Editor でコマンドを比べられた。A の Editor にも uloop のコマンドは応答した。

batch mode の Editor はシーンを開かずに起動したので、先に SampleScene を開きました。起動したときの画面は、どのセッションでも 640x480 でした。Play Mode はフレームレートの上限なし（1 秒に約 5,000 フレーム）で動いたので、下の押していた時間は実時間の秒数で、フレーム数にはあまり意味がありません。

| 操作 | 公式（セッション A と C） | uloop（セッション B） |
|---|---|---|
| 起動。スクリプトはコンパイルが通り、`Library` は取り込み済み | 15 s | 12 s |
| 起動。コンパイルエラーのあるスクリプトがある | 準備が整う前に Editor が終了した：8 s で exit 6。`Editor.log` には "Aborting batchmode due to failure: Scripts have compiler errors." とあった。エラーの中身はプロジェクトの `Logs/Editor.log` にだけあった。`--args "-ignorecompilererrors"` を付けると 25 s で起動した。そのあと `unity recompile` は "Scripts still have compile errors; nothing was recompiled. Read them with the console get command." と返し、`console get --level error` でエラーが読めた | 14 s で起動した。`compile` が 2 s で、ファイルと行付きでエラーを返した |
| クリック | ゲームに届く（A と C） | ゲームに届く |
| ドラッグ | `down`、4 回の `move`、`up`：`BeginDrag`、4 回の `Drag`、`EndDrag`。箱は目標の位置まで動いた（C） | 1 つのコマンドで、`BeginDrag` と `EndDrag` が届いた |
| 1.5 秒の長押し | 2.234 秒押されていた（`down`、1.5 秒待って `up`）（C） | 1.502 秒押されていた |
| Space を押して離す | (a)、(b)、(c) のすべてが受け取る（C）。A でも (a) と (b) が受け取った | (a)、(b)、(c) のすべてが受け取る |
| W を 1 秒 | 1.807 秒押されていた（`down`、1 秒待って `up`）（C） | 1.002 秒押されていた |
| Play Mode で Game ビューを撮る | `capture game_view --source camera`：1280x720。Main Camera とオーバーレイの UI が写った（C。A でも 1280x720）。`capture game_view`（既定の `source=screen`）：1280x720。先に batch mode の Editor の中に `GameView` のウィンドウを作り、`Screen` は 640x480 から 1000x882 に変わった（C） | `screenshot --capture-mode rendering`：640x480。オーバーレイの UI も写った。ウィンドウなしで画面の外で描いた |
| EditMode のテスト、失敗が 1 つ | `test run --mode editor`：6.6 s で exit 6（C） | 8.7 s で exit 1 |
| PlayMode のテスト | 同期の実行は断られた（exit 2）。`--async-tests` と 2 回の `test status` で 6 s（C） | 1 つのコマンドで 4 s |

## 結果：エージェントのスキル

- 公式 Unity CLI 1.3.0（`unity skill show`）：スキルは 37 個。`unity-cli` の SKILL.md は 20,433 バイト、Editor のコマンドを扱う `unity-pipeline` は 18,361 バイト。その references には `playmode-verification-loop.md`（18,993 バイト）と `common-workflows.md`（29,064 バイト）がある。
- uloop（パッケージ 3.37.0）：スキルは 21 個で、ほとんどはコマンドごとに 1 つ。どの SKILL.md も 8,000 バイト以下：`get-logs` 1,496 バイト、`compile` 7,991、`run-tests` 7,501、`screenshot` 7,665、`simulate-keyboard` 7,505。コンパイルし、テストを実行し、ログを読み、スクリーンショットを撮るループでは、4 つのスキル、合計 24,653 バイトを読み込む。
- リリース済みの Codex は、8,000 バイトを超える SKILL.md の本文をプロンプトに入れるときに切り詰める。このリポジトリがスキルをその大きさまでに抑えているのはそのため。公式の 2 つのスキルが切り詰められるかどうかは確かめていない。

## 差が見られなかったもの

- コンパイルの時間（上のコンパイルの結果を参照）。
- Play Mode の開始：`editor.playmode start` は 1.2 s で戻り、直後に `isPlaying` は true だった（2026-12-05）。
- EditMode のテストの実行時間：15.0 s と 14.5 s（2026-12-16 は 15 s と 14 s）。
- コマンド名のタイプミス：どちらも正しいコマンドを提案した（2026-12-05）。

## そのほかに見たこと

- Pipeline パッケージを 0.8.0-exp.1 から 1.0.1 に上げると、1.0 で `[CodeReload]` が `[MethodReload]`（名前空間 `Unity.Pipeline.MethodReload`）に改名されたため、既存のスクリプトがコンパイルできなくなり、Editor は「Enter Safe Mode?」の確認で止まった。`unity status --until-ready --timeout 400` は `starting` を報告し続け、ダイアログには触れなかった。`unity pipeline editors` は `serverReachable=false` を示し、`safeMode` の列は空だった。
- Unity 6000.5.8f1 では、`unity command editor dialog` は `No command named 'editor dialog' is available.` を返した。公式 CLI のリリースノート（1.0.0-beta.16、2026-11-03）には "In Unity Editor versions that support it" と "needs an Editor that serves its own endpoint" とある。CLI 1.3.0 のリリースノートには "Only Unity 7.0 Editors answer these commands." とある。
- 公式 CLI 1.3.0 の `unity open` には、Editor がコマンドを受け付けられるようになるまで待つ `--until-ready` がある。
- Pipeline 1.1.0 には動画を録画するコマンドがない（2026-12-17 にパッケージのソースを読んで確かめた）。記録のコマンドは Profiler 用の `diagnostics profiler_record`、`profiler_record_stop`、`profiler_record_status` だけで、ソースには mp4、webm、`MediaEncoder`、Recorder パッケージへの参照がない。
- 公式の `test run`（`filter` は部分一致、`filter-type` は TestName、Assembly、Category のいずれか）、`console get`（`tail` / `level` / `since`）、`scene get_hierarchy`（シーン全体）、`editor.playmode start` / `pause` / `stop`（1 フレームずつ進める手段はない）は、Pipeline 1.0 のコマンドリファレンスでも既存の表の行のとおりだった。Pipeline 1.1.0 の `scene get_hierarchy` は、`root`（GameObject か Prefab アセット）、`depth`、`include-components` も受け付ける。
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
- 公式 CLI の `unity build`。README のこの行は、公式 CLI 1.3.0 の help とリリースノートに書いてあることを書いた
- uloop の batch mode での録画
- batch mode での hot reload とダイアログ
- Built-in Render Pipeline での、公式のカメラのキャプチャに入るオーバーレイの UI（公式の help には、オーバーレイには URP か HDRP が要るとある）
- batch mode で公式の `capture game_view` が開く Game ウィンドウが、画面に見えるかどうか

## 計測のやり直し方

1. Input System パッケージ（Active Input Handling: Input System）を入れた Unity 6.x のプロジェクトに、両方のツールを入れます：`unity pipeline install --force` と uloop のパッケージ。EventSystem に入力モジュールが無いか、すでに `InputSystemUIInputModule` があるシーンを使います。プローブは、EventSystem に入力モジュールが無いときだけ `InputSystemUIInputModule` を足します。
2. 下のプローブのスクリプトを `Assets/` の下に置き、コンパイルします。
3. Play Mode に入る前に、3 つの要素がすべて画面に入るよう、Game ビューの幅を 800 ピクセル以上にします。計測では 2361x826 を使いました（たとえば `uloop set-game-view-size --width 2361 --height 826`）。Play Mode に入ります。プローブは、ボタン、ドラッグ用の箱、長押し用の箱の画面上の中心（原点は左下）を、`[PROBE] layout ...` としてログに出します。
4. 公式 CLI：Pipeline 1.1.0 以降は、Unity を背面にしたまま、その座標で `unity command runtime simulate_pointer` / `simulate_key` を実行します。1.0.x では、先に Game ビューにフォーカスします（`unity command editor focus`、続けて `unity command editor invoke_menu "Window/General/Game"`）。
5. uloop：ほかのアプリケーション（たとえば Finder）を前面に出して Unity を背面にし、`uloop screenshot --capture-mode rendering --annotate-elements --elements-only`（原点は左上）で座標を取り、`uloop simulate-mouse-ui` / `uloop simulate-keyboard` を実行します。
6. `[PROBE]` の行を、`uloop get-logs --search-text "[PROBE]"` または `unity command console get` で読みます。
7. コードの変更：Play Mode で `PlainVersion` と `TaggedVersion` のバージョン文字列を書き換え、`unity command script.methodreload reload <absolute path of the probe file>` または `uloop hot-reload` を実行して、`[PROBE] reload` の行を読みます。新しいフィールドを確かめるには、`public int ExtraCounter;` を足し、`TaggedVersion` でインクリメントしてログの行に含めてから、`unity command script.methodreload reload` と `uloop hot-reload` をこの順に実行します。ファイルは Unity が背面のときに編集し、両方のコマンドを実行し終えるまで背面のままにします。Auto Refresh が有効な状態で Unity が前面に来ると、Unity が自分で変更をコンパイルするので、どちらのツールが何を反映したのかが結果からわからなくなります。
8. ダイアログ：Edit Mode で `uloop execute-dynamic-code --code 'int n = 0; UnityEditor.EditorApplication.CallbackFunction cb = null; cb = () => { n++; if (n < 3) { return; } UnityEditor.EditorApplication.update -= cb; UnityEditor.EditorUtility.DisplayDialog("Probe dialog", "A dialog opened by the comparison probe.", "OK", "Cancel"); }; UnityEditor.EditorApplication.update += cb; return "scheduled";'` を実行し、ダイアログが開いている間に上の表のコマンドを実行します。`EditorApplication.delayCall` で予約したダイアログは、Unity が背面のあいだは開きませんでした。
9. コンパイル：`public static class CompileProbe { public const string Version = "c1"; }` のような、定数を持つスクリプトを足します。`unity recompile` と `uloop compile` を実行するたびに、その前に値を変えます。エラーの行では、存在しない名前を参照するようにします。
10. テスト：下のプローブのテストを足します。Unity が背面のまま、`unity command test run --mode editor` と `uloop run-tests --filter-type class --filter-value ProbeEditModeTests` を実行します。古いコードの行では、`Fails` を 2 を期待するように変えて保存し、公式のコマンドを先に実行します。`uloop run-tests` は編集をコンパイルし、それ以降はどちらのツールも新しいコードを実行するためです。未保存のシーンの行では、開いているシーンを保存せずに変え（たとえば GameObject を動かす）、PlayMode のテストを実行します。
11. 出力量：出力量の表の各コマンドを `wc -c` にパイプします。
12. スキル：`unity skill show` が出す各 SKILL.md と、このリポジトリの `Packages/src/Editor/FirstPartyTools/<Tool>/Skill/SKILL.md` と `Packages/src/Editor/CliOnlyTools~/<Tool>/Skill/SKILL.md` のバイト数を数えます（`internal: true` が付いたスキルはインストールされません）。
13. `unity shell` での往復時間：`unity shell --protocol ndjson` を起動し、`{"id":1,"argv":["command","console","get","--tail","10"]}` のような JSON を 1 行に 1 つずつ送り、同じ `id` の行が返るまでの時間をリクエストごとに測ります。
14. batch mode：Editor を閉じてから、`unity open --batchmode --until-ready <project>`（公式）または `uloop launch --batch --project-path <project>`（uloop）で起動し、batch mode の結果の表のコマンドを実行します。batch mode の Editor はシーンを開かないので、先にシーンを開きます（`unity command script eval` か `uloop execute-dynamic-code` で `EditorSceneManager.OpenScene`）。もう一方を起動する前に、`unity close <project>` か `uloop launch -q --project-path <project>` で閉じます。コンパイルエラーの行では、起動の前に定数が存在しない名前を参照するようにし、終わったら元に戻します。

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
