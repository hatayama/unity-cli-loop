# カスタムツール開発ガイド

[English](custom-tools.md) | 日本語

Unity CLI Loopはコアパッケージへの変更を必要とせず、プロジェクト固有のツールを効率的に開発できます。
型安全な設計により、信頼性の高いカスタムツールを短時間で実装可能です。
(AIに依頼すればすぐに作ってくれるはずです✨)

開発した拡張ツールはGitHubで公開し、他のプロジェクトでも再利用できます。

## staticメソッド1つでツールを書く

`Editor` フォルダに置いたstaticメソッドに `[UnityCliLoopTool]` を付けます。

```csharp
using System.ComponentModel;
using io.github.hatayama.UnityCliLoop.ToolContracts;

public static class MyCommands
{
    [UnityCliLoopTool, Description("Place enemies in a row.")]
    public static string PlaceEnemies([Description("How many enemies")] int count = 5)
    {
        return count + " enemies placed";
    }
}
```

次のコンパイルが終わると、コマンドとして使えます。

```bash
uloop place-enemies --count 10
# {"Result":"10 enemies placed","Success":true}
```

- **名前**: メソッド名をkebab-caseにしたものです。別の名前にするには `[UnityCliLoopTool(Name = "spawn")]` と書きます。
- **オプション**: 引数1つがオプション1つになり、`maxCount` は `--max-count` になります。既定値のない引数は必須で、指定がなければメソッドを実行する前にエラーになります。`bool` はフラグです。`loud = false` は `--loud`、`polite = true` は `--no-polite` になります。
- **引数の型**: `string`、`bool`、`int`、`long`、`float`、`double`、`decimal`、enumと、それらの配列、`List`、`Dictionary` が使えます。
- **説明**: メソッドと引数に付けた `[Description]` が、`uloop list` と `--help` に表示されます。何かをオフにするフラグだけは別で、`--no-polite` には `Disable polite` と表示されます。
- **結果**: 戻り値はなし、値、`Task`、`Task<T>` のどれでも構いません。値はJSONで `Result` に入ります。10階層または10000個を超える分は切り捨てられ、何を省いたかが `ResultOmitted` に入ります。例外が起きるとコマンドは失敗し、そのメッセージを返します。スタックトレースはConsoleに出ます。
- **キャンセル**: `CancellationToken` の引数はオプションになりません。`uloop cancel` でキャンセルされます。
- **メインスレッド**: メソッドはメインスレッドで呼ばれます。

`Vector3` の引数を持つなど、コマンドにできないメソッドは登録されません。どのメソッドの何を直せばよいかが、Consoleに警告として表示されます。

独自のAssembly Definitionに置く場合は、`UnityCLILoop.ToolContracts` への参照が必要です。

## クラスでツールを書く

応答を `Result` 1つではなく独自のフィールドで返したい場合は、クラスを書きます。クラスとスキーマのプロパティに付けた `[Description]` が、`uloop list` と `--help` に表示されます。

**ステップ1: スキーマクラスの作成**（パラメータを定義）：
```csharp
using io.github.hatayama.UnityCliLoop.ToolContracts;

public class MyCustomSchema : UnityCliLoopToolSchema
{
    public string MyParameter { get; set; } = "default_value";

    public MyEnum EnumParameter { get; set; } = MyEnum.Option1;
}

public enum MyEnum
{
    Option1 = 0,
    Option2 = 1,
    Option3 = 2
}
```

**ステップ2: レスポンスクラスの作成**（返却データを定義）：
```csharp
using io.github.hatayama.UnityCliLoop.ToolContracts;

public class MyCustomResponse : UnityCliLoopToolResponse
{
    public string Result { get; set; }
    public bool Success { get; set; }

    public MyCustomResponse(string result, bool success)
    {
        Result = result;
        Success = success;
    }

    // 必須のパラメータなしコンストラクタ
    public MyCustomResponse() { }
}
```

**ステップ3: ツールクラスの作成**：
```csharp
using System.Threading;
using System.Threading.Tasks;
using io.github.hatayama.UnityCliLoop.ToolContracts;

[UnityCliLoopTool]
public class MyCustomTool : UnityCliLoopTool<MyCustomSchema, MyCustomResponse>
{
    public override string ToolName => "my-custom-tool";

    // メインスレッドで実行されます
    protected override Task<MyCustomResponse> ExecuteAsync(MyCustomSchema parameters, CancellationToken ct)
    {
        // 型安全なパラメータアクセス
        string param = parameters.MyParameter;
        MyEnum enumValue = parameters.EnumParameter;

        // 長時間実行される処理の前にキャンセレーションをチェック
        ct.ThrowIfCancellationRequested();

        // カスタムロジックをここに実装
        string result = ProcessCustomLogic(param, enumValue);
        bool success = !string.IsNullOrEmpty(result);

        // 長時間実行される処理では定期的にキャンセレーションをチェック
        // ct.ThrowIfCancellationRequested();

        return Task.FromResult(new MyCustomResponse(result, success));
    }

    private string ProcessCustomLogic(string input, MyEnum enumValue)
    {
        // カスタムロジックを実装
        return $"Processed '{input}' with enum '{enumValue}'";
    }
}
```

[カスタムツールのサンプル](../../../Assets/Editor/CustomCommandSamples)も参考にして下さい。

## カスタムツール用 Skills

カスタムツールを作成した際、ツールフォルダ内に `Skill/` サブフォルダを作成し、`SKILL.md` ファイルを配置することで、LLMツールがSkillsシステムを通じて自動的にカスタムツールを認識・使用できるようになります。

**仕組み:**
1. カスタムツールのフォルダ内に `Skill/` サブフォルダを作成
2. `Skill/` フォルダ内に `SKILL.md` ファイルを配置
3. `uloop skills install --claude` を実行（バンドル + プロジェクトのSkillsをまとめてインストール）
4. LLMツールがカスタムSkillを自動認識

**ディレクトリ構造:**
```text
Assets/Editor/CustomTools/MyTool/
├── MyTool.cs           # ツール実装
└── Skill/
    ├── SKILL.md        # スキル定義（必須）
    └── references/     # 追加ファイル（オプション）
        └── usage.md
```

**SKILL.md のフォーマット:**
```markdown
---
name: uloop-my-custom-tool
description: "ツールの説明と使用タイミング"
---

# uloop my-custom-tool

ツールの詳細ドキュメント...
```

**スキャン対象**（`Skill/SKILL.md` ファイルを検索）:
- `Assets/**/Editor/<ToolFolder>/Skill/SKILL.md`
- `Packages/*/Editor/<ToolFolder>/Skill/SKILL.md`
- `Library/PackageCache/*/Editor/<ToolFolder>/Skill/SKILL.md`

> [!TIP]
> - フロントマターに `internal: true` を追加すると、インストール対象から除外されます（内部ツールやデバッグ用ツールに便利）
> - `Skill/` フォルダ内の追加ファイル（`references/`、`scripts/`、`assets/` など）もインストール時に一緒にコピーされます

完全な例は [HelloWorld サンプル](../../../Assets/Editor/CustomCommandSamples/HelloWorld/Skill/SKILL.md) を参照してください。

> [!IMPORTANT]
> **V2でカスタムツールやカスタムスキルを作っていた場合**、V3に上げると拡張APIの名前空間と型名が変わるため、**必ずコンパイルエラーが発生します**。これは想定内の挙動で、内蔵の移行ウィザードが該当ファイルを自動で書き換えます。手作業で直し始める前に、[カスタムツール／スキルのV3移行ガイド](migration-v2-to-v3_ja.md) を参照してください。
