package projectrunner

import (
	"encoding/json"
	"errors"
	"reflect"
	"strings"
	"testing"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// Verifies that an unknown option error guides users to `<tool> --help` and never to the non-existent `--list-options`.
func TestBuildToolParamsUnknownOptionNextActionsGuideToHelp(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Enabled": {Type: "boolean"},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--unknown-flag"}, tool)
	if err == nil {
		t.Fatal("expected an error for an unknown option")
	}

	var argumentError *clierrors.ArgumentError
	if !errors.As(err, &argumentError) {
		t.Fatalf("expected an *ArgumentError, got %T: %v", err, err)
	}
	if len(argumentError.NextActions) != 1 {
		t.Fatalf("expected exactly one NextAction, got %#v", argumentError.NextActions)
	}
	want := "Run `uloop sample-tool --help` to inspect supported options."
	if argumentError.NextActions[0] != want {
		t.Fatalf("NextActions mismatch:\nwant: %q\ngot:  %q", want, argumentError.NextActions[0])
	}
	if strings.Contains(argumentError.NextActions[0], "--list-options") {
		t.Fatalf("NextActions must not mention --list-options: %#v", argumentError.NextActions)
	}
}

// Verifies that a string property with an enum accepts an exact-case valid value.
func TestConvertValueAcceptsExactCaseEnumValue(t *testing.T) {
	property := clicore.ToolProperty{Type: "string", Enum: []string{"Play", "Stop", "Pause"}}

	converted, err := convertValue("Stop", property, "--action")
	if err != nil {
		t.Fatalf("expected no error, got: %v", err)
	}
	if converted != "Stop" {
		t.Fatalf("expected converted value %q, got %q", "Stop", converted)
	}
}

// Verifies that enum matching ignores case, mirroring the C# CaseInsensitiveStringEnumConverter.
func TestConvertValueAcceptsCaseInsensitiveEnumValue(t *testing.T) {
	property := clicore.ToolProperty{Type: "string", Enum: []string{"Play", "Stop", "Pause"}}

	converted, err := convertValue("stop", property, "--action")
	if err != nil {
		t.Fatalf("expected no error, got: %v", err)
	}
	if converted != "stop" {
		t.Fatalf("expected the original value to be passed through unchanged, got %q", converted)
	}
}

// Verifies that a value outside the enum is rejected with the valid value list included.
func TestConvertValueRejectsInvalidEnumValue(t *testing.T) {
	property := clicore.ToolProperty{Type: "string", Enum: []string{"Play", "Stop", "Pause"}}

	_, err := convertValue("bogus", property, "--action")

	if err == nil {
		t.Fatal("expected an error for a value outside the enum")
	}
	var argumentError *clierrors.ArgumentError
	if !errors.As(err, &argumentError) {
		t.Fatalf("expected an *ArgumentError, got %T: %v", err, err)
	}
	if argumentError.Received != "bogus" {
		t.Fatalf("expected Received to be %q, got %q", "bogus", argumentError.Received)
	}
	for _, want := range property.Enum {
		if !strings.Contains(argumentError.ExpectedType, want) {
			t.Fatalf("expected error to list valid value %q, got: %s", want, argumentError.ExpectedType)
		}
	}
}

// Verifies that a string property without an enum passes any value through unchanged.
func TestConvertValuePassesThroughStringWithoutEnum(t *testing.T) {
	property := clicore.ToolProperty{Type: "string"}

	converted, err := convertValue("anything", property, "--label")
	if err != nil {
		t.Fatalf("expected no error, got: %v", err)
	}
	if converted != "anything" {
		t.Fatalf("expected converted value %q, got %q", "anything", converted)
	}
}

func toolParamsSuggestionTool() clicore.ToolDefinition {
	return clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Action": {
					Type: "string",
					Enum: []string{"Play", "Stop", "Pause", "Status"},
				},
				"OutputDirectory": {
					Type: "string",
				},
			},
		},
	}
}

func requireArgumentError(t *testing.T, err error) *clierrors.ArgumentError {
	t.Helper()
	if err == nil {
		t.Fatal("expected an error")
	}
	var argumentError *clierrors.ArgumentError
	if !errors.As(err, &argumentError) {
		t.Fatalf("expected an *ArgumentError, got %T: %v", err, err)
	}
	return argumentError
}

func requireNextActions(t *testing.T, err error, want []string) {
	t.Helper()
	argumentError := requireArgumentError(t, err)
	if len(argumentError.NextActions) != len(want) {
		t.Fatalf("NextActions length mismatch:\nwant: %#v\ngot:  %#v", want, argumentError.NextActions)
	}
	for index := range want {
		if argumentError.NextActions[index] != want[index] {
			t.Fatalf("NextActions mismatch at %d:\nwant: %#v\ngot:  %#v", index, want, argumentError.NextActions)
		}
	}
}

// Verifies a positional token that matches an option enum value suggests the --option Value form.
func TestBuildToolParamsUnexpectedArgumentSuggestsMatchingEnumOption(t *testing.T) {
	_, _, err := buildToolParams([]string{"status"}, toolParamsSuggestionTool())
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --action Status",
		"Pass tool inputs as `--option value` pairs.",
	})
}

// Verifies a positional token that matches no enum keeps only the original NextAction.
func TestBuildToolParamsUnexpectedArgumentWithoutEnumMatchKeepsOriginalNextAction(t *testing.T) {
	_, _, err := buildToolParams([]string{"not-an-enum"}, toolParamsSuggestionTool())
	requireNextActions(t, err, []string{
		"Pass tool inputs as `--option value` pairs.",
	})
}

// Verifies a leftover token after an array option suggests a comma-separated list for that option.
func TestBuildToolParamsUnexpectedArgumentAfterArraySuggestsCommaSeparatedList(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Tags": {Type: "array"},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--tags", "alpha", "beta"}, tool)
	requireNextActions(t, err, []string{
		"Pass multiple values as one comma-separated list: --tags value1,value2",
		"Pass tool inputs as `--option value` pairs.",
	})
}

// Verifies a leftover token after a non-array option does not suggest a comma-separated list.
func TestBuildToolParamsUnexpectedArgumentAfterStringOmitsCommaSeparatedList(t *testing.T) {
	_, _, err := buildToolParams([]string{"--output-directory", "out", "extra"}, toolParamsSuggestionTool())
	requireNextActions(t, err, []string{
		"Pass tool inputs as `--option value` pairs.",
	})
}

func arrayResetContractTool() clicore.ToolDefinition {
	return clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Tags":            {Type: "array"},
				"OutputDirectory": {Type: "string"},
				"Enabled":         {Type: "boolean"},
			},
		},
	}
}

// Verifies an array option's comma-list NextAction is cleared by each later non-array
// consumption path (valued option, boolean, --project-path). Why a later option is
// required: tests that start from a blank lastConsumedArrayOption cannot catch a
// mutation that skips the overwrite and keeps a previous array option.
func TestBuildToolParamsUnexpectedArgumentAfterArrayThenLaterOptionOmitsCommaSeparatedList(t *testing.T) {
	tool := arrayResetContractTool()
	cases := []struct {
		name string
		args []string
	}{
		{
			name: "non-array value",
			args: []string{"--tags", "alpha", "--output-directory", "out", "extra"},
		},
		{
			// Why -extra: a bare positional after a boolean is rejected as a boolean
			// value before the reset assignment runs, so that error cannot observe it.
			name: "boolean",
			args: []string{"--tags", "alpha", "--enabled", "-extra"},
		},
		{
			name: "project-path",
			args: []string{"--tags", "alpha", "--project-path", "/tmp/project", "extra"},
		},
	}

	want := []string{
		"Pass tool inputs as `--option value` pairs.",
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			_, _, err := buildToolParams(testCase.args, tool)
			requireNextActions(t, err, want)
		})
	}
}

// Verifies an unknown flag whose name matches an option enum value suggests that option and value.
func TestBuildToolParamsUnknownOptionSuggestsMatchingEnumValue(t *testing.T) {
	_, _, err := buildToolParams([]string{"--status"}, toolParamsSuggestionTool())
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --action Status",
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies a close typo of a known option name suggests that option via edit distance.
func TestBuildToolParamsUnknownOptionSuggestsCloseTypo(t *testing.T) {
	_, _, err := buildToolParams([]string{"--output-directry"}, toolParamsSuggestionTool())
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --output-directory",
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies an unknown flag that shares a kebab first token with a known option suggests that option.
func TestBuildToolParamsUnknownOptionSuggestsSharedKebabToken(t *testing.T) {
	_, _, err := buildToolParams([]string{"--output-path"}, toolParamsSuggestionTool())
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --output-directory",
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies execute-dynamic-code suggests its CLI-only code-file option when a supplied flag shares a later kebab token.
func TestBuildToolParamsUnknownOptionSuggestsDynamicCodeFileFromSharedLaterToken(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), clicore.ExecuteDynamicCodeCommandName)
	if !ok {
		t.Fatal("execute-dynamic-code was not found in default tools")
	}

	_, _, err := buildToolParams([]string{"--file"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop execute-dynamic-code --code-file",
		"Run `uloop execute-dynamic-code --help` to inspect supported options.",
	})
}

// Verifies clear-pause-point suggests its CLI-only file option when a supplied flag is a close typo.
func TestBuildToolParamsUnknownOptionSuggestsClearPausePointFile(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), pausePointClearCommandName)
	if !ok {
		t.Fatal("clear-pause-point was not found in default tools")
	}

	_, _, err := buildToolParams([]string{"--fil"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop clear-pause-point --file",
		"Run `uloop clear-pause-point --help` to inspect supported options.",
	})
}

// Verifies clear-pause-point --file without --line is rejected before schema parsing.
func TestExtractPausePointClearFileLineFlagsRequiresLine(t *testing.T) {
	_, _, err := extractPausePointClearFileLineFlags(
		pausePointClearCommandName,
		[]string{"--file", "Assets/Scripts/Marker.cs"},
	)
	if err == nil || err.Error() != "--file requires --line." {
		t.Fatalf("clear file-only error = %v", err)
	}
}

// Verifies run-tests suggests test-mode when a supplied flag shares a later kebab token.
func TestBuildToolParamsUnknownOptionSuggestsTestModeFromSharedLaterToken(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), "run-tests")
	if !ok {
		t.Fatal("run-tests was not found in default tools")
	}

	_, _, err := buildToolParams([]string{"--mode"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop run-tests --test-mode",
		"Run `uloop run-tests --help` to inspect supported options.",
	})
}

// Verifies run-tests suggests its CLI-only compile bypass when a supplied flag is a close typo.
func TestBuildToolParamsUnknownOptionSuggestsRunTestsSkipCompile(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), clicore.RunTestsCommandName)
	if !ok {
		t.Fatal("run-tests was not found in default tools")
	}

	_, _, err := buildToolParams([]string{"--skip-compil"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop run-tests --skip-compile",
		"Run `uloop run-tests --help` to inspect supported options.",
	})
}

// Verifies renamed options emit their new JSON-RPC parameter keys.
func TestBuildToolParamsConvertsRenamedFirstPartyToolOptions(t *testing.T) {
	cases := []struct {
		command   string
		args      []string
		paramName string
		want      int
	}{
		{
			command:   clicore.CompileCommandName,
			args:      []string{"--timeout-seconds", "45"},
			paramName: "TimeoutSeconds",
			want:      45,
		},
		{
			command:   "find-game-objects",
			args:      []string{"--max-count", "5"},
			paramName: "MaxCount",
			want:      5,
		},
	}

	for _, testCase := range cases {
		t.Run(testCase.command, func(t *testing.T) {
			tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), testCase.command)
			if !ok {
				t.Fatalf("%s was not found in default tools", testCase.command)
			}

			params, _, err := buildToolParams(testCase.args, tool)
			if err != nil {
				t.Fatalf("renamed option was rejected: %v", err)
			}
			if params[testCase.paramName] != testCase.want {
				t.Fatalf("%s mismatch: %#v", testCase.paramName, params)
			}
		})
	}
}

// Verifies removed option names are invalid arguments that guide callers to the replacement names.
func TestBuildToolParamsRejectsRemovedFirstPartyToolOptionsWithReplacementSuggestions(t *testing.T) {
	cases := []struct {
		command string
		args    []string
		want    []string
	}{
		{
			command: clicore.CompileCommandName,
			args:    []string{"--compile-wait-timeout-seconds", "45"},
			want: []string{
				"Did you mean: uloop compile --timeout-seconds",
				"Run `uloop compile --help` to inspect supported options.",
			},
		},
		{
			command: "find-game-objects",
			args:    []string{"--max-results", "5"},
			want: []string{
				"Did you mean: uloop find-game-objects --max-count",
				"Run `uloop find-game-objects --help` to inspect supported options.",
			},
		},
	}

	for _, testCase := range cases {
		t.Run(testCase.command, func(t *testing.T) {
			tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), testCase.command)
			if !ok {
				t.Fatalf("%s was not found in default tools", testCase.command)
			}

			_, _, err := buildToolParams(testCase.args, tool)
			argumentError := requireArgumentError(t, err)
			cliError := argumentError.ToCLIError(clierrors.ErrorContext{Command: testCase.command})
			if cliError.ErrorCode != clierrors.ErrorCodeInvalidArgument {
				t.Fatalf("error code mismatch: %#v", cliError)
			}
			requireNextActions(t, err, testCase.want)
		})
	}
}

// Verifies enable-pause-point suggests its CLI-only trigger option when a supplied flag is a close typo.
func TestBuildToolParamsUnknownOptionSuggestsPausePointTrigger(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), pausePointEnableCommandName)
	if !ok {
		t.Fatal("enable-pause-point was not found in default tools")
	}

	_, _, err := buildToolParams([]string{"--triger"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop enable-pause-point --trigger",
		"Run `uloop enable-pause-point --help` to inspect supported options.",
	})
}

// Verifies an unrelated unknown flag keeps only the --help NextAction.
func TestBuildToolParamsUnknownOptionWithoutSuggestionKeepsHelpNextAction(t *testing.T) {
	_, _, err := buildToolParams([]string{"--zzzzzzzz"}, toolParamsSuggestionTool())
	requireNextActions(t, err, []string{
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies a 2-character shared kebab prefix such as "no" does not pair unrelated flags.
func TestBuildToolParamsUnknownOptionIgnoresShortSharedKebabToken(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Cache": {Type: "boolean", Default: true},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--no-foo"}, tool)
	requireNextActions(t, err, []string{
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies an enum-value match beats a close option-name typo so --status suggests --action Status, not --stat.
func TestBuildToolParamsUnknownOptionPrefersEnumMatchOverCloseOptionName(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Action": {Type: "string", Enum: []string{"Status"}},
				"Stat":   {Type: "string"},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--status"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --action Status",
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies a close typo beats a shared kebab token so --time-out suggests --timeout, not --time-scale.
func TestBuildToolParamsUnknownOptionPrefersCloseTypoOverSharedKebabToken(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Timeout":   {Type: "integer"},
				"TimeScale": {Type: "number"},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--time-out"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --timeout",
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies an unknown flag at edit distance 2 still suggests the nearest option (threshold inclusive).
func TestBuildToolParamsUnknownOptionSuggestsAtEditDistanceTwo(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Action": {Type: "string"},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--acxxon"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --action",
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies an unknown flag at edit distance 3 does not suggest an option past the threshold.
func TestBuildToolParamsUnknownOptionDoesNotSuggestAtEditDistanceThree(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Action": {Type: "string"},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--acxxxn"}, tool)
	requireNextActions(t, err, []string{
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

// Verifies equal edit-distance option names suggest the sorted-first property name only.
func TestBuildToolParamsUnknownOptionTieBreaksToSortedFirstOptionName(t *testing.T) {
	tool := clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"OutputPile": {Type: "string"},
				"OutputFile": {Type: "string"},
			},
		},
	}

	_, _, err := buildToolParams([]string{"--output-bile"}, tool)
	requireNextActions(t, err, []string{
		"Did you mean: uloop sample-tool --output-file",
		"Run `uloop sample-tool --help` to inspect supported options.",
	})
}

func toolParamsConversionTool() clicore.ToolDefinition {
	return clicore.ToolDefinition{
		Name: "sample-tool",
		InputSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"Count":    {Type: "integer"},
				"Ratio":    {Type: "number"},
				"Tags":     {Type: "array"},
				"Options":  {Type: "object"},
				"Verbose":  {Type: "boolean"},
				"AutoSave": {Type: "boolean", Default: true},
				"Payload":  {Type: "custom"},
			},
		},
	}
}

// Verifies that each schema type converts its CLI value to the JSON shape Unity expects,
// including --flag=value, negated booleans, and --project-path extraction.
func TestBuildToolParamsConvertsValuesBySchemaType(t *testing.T) {
	params, projectPath, err := buildToolParams([]string{
		"--count", "3",
		"--ratio=0.5",
		"--tags", "a, b ,c",
		"--options", `{"key":"value"}`,
		"--verbose",
		"--no-auto-save",
		"--payload", "raw",
		"--project-path", "nested",
	}, toolParamsConversionTool())
	if err != nil {
		t.Fatalf("buildToolParams failed: %v", err)
	}
	want := map[string]any{
		"Count":    3,
		"Ratio":    0.5,
		"Tags":     []string{"a", "b", "c"},
		"Options":  map[string]json.RawMessage{"key": json.RawMessage(`"value"`)},
		"Verbose":  true,
		"AutoSave": false,
		"Payload":  "raw",
	}
	if !reflect.DeepEqual(params, want) {
		t.Fatalf("params mismatch:\nwant: %#v\ngot:  %#v", want, params)
	}
	if projectPath != "nested" {
		t.Fatalf("projectPath = %q, want %q", projectPath, "nested")
	}
}

// Verifies that a JSON array value is decoded as JSON instead of being split on commas.
func TestBuildToolParamsDecodesJSONArrayValue(t *testing.T) {
	params, _, err := buildToolParams([]string{"--tags", `["x,y", 2]`}, toolParamsConversionTool())
	if err != nil {
		t.Fatalf("buildToolParams failed: %v", err)
	}
	if sent := marshalParam(t, params["Tags"]); sent != `["x,y",2]` {
		t.Fatalf("sent %s", sent)
	}
}

// Verifies that the --project-path=value form is accepted without consuming the next token.
func TestBuildToolParamsAcceptsInlineProjectPath(t *testing.T) {
	params, projectPath, err := buildToolParams([]string{"--project-path=nested", "--verbose"}, toolParamsConversionTool())
	if err != nil {
		t.Fatalf("buildToolParams failed: %v", err)
	}
	if projectPath != "nested" || params["Verbose"] != true {
		t.Fatalf("unexpected result: projectPath=%q params=%#v", projectPath, params)
	}
}

// Verifies that malformed flags and values are rejected with an argument error naming the
// offending option and the branch-specific message. ExpectedType is checked only where the
// branch derives it from the schema; missing-value errors are not judged on it.
func TestBuildToolParamsRejectsMalformedArguments(t *testing.T) {
	cases := []struct {
		name         string
		args         []string
		wantOption   string
		wantMessage  string
		wantExpected string
	}{
		{name: "bare double dash", args: []string{"--"}, wantOption: "--", wantMessage: "Invalid option: --"},
		{name: "empty inline value", args: []string{"--count="}, wantOption: "--count", wantMessage: "--count requires a value"},
		{name: "missing trailing value", args: []string{"--count"}, wantOption: "--count", wantMessage: "--count requires a value"},
		{name: "value is next option", args: []string{"--count", "--verbose"}, wantOption: "--count", wantMessage: "--count requires a value"},
		{name: "missing project path value", args: []string{"--project-path"}, wantOption: "--project-path", wantMessage: "--project-path requires a value"},
		{name: "invalid integer", args: []string{"--count", "three"}, wantOption: "--count", wantMessage: "Invalid integer value", wantExpected: "integer"},
		{name: "invalid number", args: []string{"--ratio", "half"}, wantOption: "--ratio", wantMessage: "Invalid number value", wantExpected: "number"},
		{name: "infinite number", args: []string{"--ratio", "Infinity"}, wantOption: "--ratio", wantMessage: "Invalid number value", wantExpected: "number"},
		{name: "no number", args: []string{"--ratio", "NaN"}, wantOption: "--ratio", wantMessage: "Invalid number value", wantExpected: "number"},
		{name: "invalid json array", args: []string{"--tags", "[1,"}, wantOption: "--tags", wantMessage: "Invalid array value", wantExpected: "array"},
		{name: "invalid json object", args: []string{"--options", "{"}, wantOption: "--options", wantMessage: "Invalid object value", wantExpected: "object"},
		{name: "null json object", args: []string{"--options", "null"}, wantOption: "--options", wantMessage: "Invalid object value", wantExpected: "object"},
		{name: "boolean with inline value", args: []string{"--verbose=true"}, wantOption: "--verbose", wantMessage: "Boolean option does not accept a value: true", wantExpected: "flag"},
		{name: "boolean with trailing value", args: []string{"--verbose", "true"}, wantOption: "--verbose", wantMessage: "Boolean option does not accept a value: true", wantExpected: "flag"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			params, _, err := buildToolParams(testCase.args, toolParamsConversionTool())
			if params != nil {
				t.Fatalf("expected nil params on error, got %#v", params)
			}
			argumentError := requireArgumentError(t, err)
			if argumentError.Option != testCase.wantOption {
				t.Fatalf("Option = %q, want %q (message: %s)", argumentError.Option, testCase.wantOption, argumentError.Message)
			}
			if !strings.Contains(argumentError.Message, testCase.wantMessage) {
				t.Fatalf("Message = %q, want it to contain %q", argumentError.Message, testCase.wantMessage)
			}
			if testCase.wantExpected != "" && argumentError.ExpectedType != testCase.wantExpected {
				t.Fatalf("ExpectedType = %q, want %q", argumentError.ExpectedType, testCase.wantExpected)
			}
		})
	}
}

// Verifies that boolean values parse case-insensitively and reject anything but true/false.
func TestConvertValueBoolean(t *testing.T) {
	property := clicore.ToolProperty{Type: "Boolean"}
	for input, want := range map[string]bool{"TRUE": true, "false": false} {
		converted, err := convertValue(input, property, "--flag")
		if err != nil {
			t.Fatalf("convertValue(%q) failed: %v", input, err)
		}
		if converted != want {
			t.Fatalf("convertValue(%q) = %#v, want %v", input, converted, want)
		}
	}

	_, err := convertValue("yes", property, "--flag")
	argumentError := requireArgumentError(t, err)
	if argumentError.ExpectedType != "boolean" || argumentError.Received != "yes" {
		t.Fatalf("unexpected argument error: %#v", argumentError)
	}
}

func toolParamsRequiredTool() clicore.ToolDefinition {
	return clicore.ToolDefinition{
		Name: "place-enemies",
		ParameterSchema: clicore.InputSchema{
			Properties: map[string]clicore.ToolProperty{
				"maxCount": {Type: "number"},
				"name":     {Type: "string"},
				"scale":    {Type: "number", DefaultValue: float64(1)},
			},
			Required: []string{"maxCount", "name"},
		},
	}
}

// Verifies a call without its required options is refused with all of them named at once, in the order of
// the schema and in the form they are typed.
func TestBuildToolParamsRejectsMissingRequiredOptions(t *testing.T) {
	cases := []struct {
		name        string
		args        []string
		wantOption  string
		wantMessage string
		wantAction  string
	}{
		{
			name:        "one",
			args:        []string{"--max-count", "3"},
			wantOption:  "--name",
			wantMessage: "Missing required option: --name",
			wantAction:  "Pass `--name <value>`.",
		},
		{
			name:        "several",
			args:        []string{"--scale", "2"},
			wantOption:  "--max-count",
			wantMessage: "Missing required options: --max-count, --name",
			wantAction:  "Pass `--max-count <number>` and `--name <value>`.",
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			params, _, err := buildToolParams(testCase.args, toolParamsRequiredTool())

			if params != nil {
				t.Fatalf("expected nil params on error, got %#v", params)
			}
			argumentError := requireArgumentError(t, err)
			if argumentError.Message != testCase.wantMessage || argumentError.Option != testCase.wantOption {
				t.Fatalf("unexpected error: %#v", argumentError)
			}
			requireNextActions(t, err, []string{
				testCase.wantAction,
				"Run `uloop place-enemies --help` to inspect supported options.",
			})
		})
	}
}

// Verifies a call with its required options is accepted without the optional ones.
func TestBuildToolParamsAcceptsRequiredOptionsOnly(t *testing.T) {
	params, _, err := buildToolParams([]string{"--name", "a", "--max-count", "3"}, toolParamsRequiredTool())
	if err != nil {
		t.Fatalf("buildToolParams failed: %v", err)
	}
	want := map[string]any{"name": "a", "maxCount": float64(3)}
	if !reflect.DeepEqual(params, want) {
		t.Fatalf("params mismatch:\nwant: %#v\ngot:  %#v", want, params)
	}
}

// Verifies a number arrives with the digits that were typed, also beyond what a float64 can hold and inside a list or an
// object.
func TestBuildToolParamsKeepsTheDigitsOfNumbers(t *testing.T) {
	cases := []struct{ option, property, value string }{
		{"--ratio", "Ratio", "3"},
		{"--ratio", "Ratio", "0.1"},
		{"--ratio", "Ratio", "-9007199254740993"},
		{"--ratio", "Ratio", "9223372036854775807"},
		{"--ratio", "Ratio", "79228162514264337593543950335"},
		{"--tags", "Tags", "[9007199254740993,0.1234567890123456789]"},
		{"--options", "Options", `{"id":9007199254740993,"more":{"id":9223372036854775807}}`},
	}
	for _, testCase := range cases {
		params, _, err := buildToolParams([]string{testCase.option, testCase.value}, toolParamsConversionTool())
		if err != nil {
			t.Fatalf("buildToolParams failed: %v", err)
		}
		if sent := marshalParam(t, params[testCase.property]); sent != testCase.value {
			t.Errorf("sent %s for %s", sent, testCase.value)
		}
	}
}

// marshalParam is the parameter as it goes to Unity.
func marshalParam(t *testing.T, value any) string {
	t.Helper()
	sent, err := json.Marshal(value)
	if err != nil {
		t.Fatalf("marshal failed: %v", err)
	}
	return string(sent)
}
