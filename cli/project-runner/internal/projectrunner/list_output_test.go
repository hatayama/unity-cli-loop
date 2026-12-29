package projectrunner

import (
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/tooldocs"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// Tests that list output exposes the actual CLI option names instead of schema property names.
func TestFormatToolListResultUsesCliOptionNames(t *testing.T) {
	result := formatToolListResult([]byte(`{
  "tools": [
    {
      "name": "screenshot",
      "parameterSchema": {
        "properties": {
          "CaptureMode": {
            "type": "string",
            "description": "Capture mode",
            "defaultValue": "window",
            "enum": ["window", "rendering"]
          },
          "AnnotateElements": {
            "type": "boolean",
            "description": "Annotate elements",
            "defaultValue": false
          }
        }
      }
    }
  ]
}`), "")

	catalog := decodeListCatalog(t, result)
	tool := findListTool(t, catalog, "screenshot")

	captureMode := findListOption(t, tool, "--capture-mode")
	if captureMode.Type != "string" {
		t.Fatalf("capture mode type mismatch: %#v", captureMode)
	}
	if captureMode.Default != "window" {
		t.Fatalf("capture mode default mismatch: %#v", captureMode)
	}
	if len(captureMode.Values) != 2 || captureMode.Values[0] != "window" || captureMode.Values[1] != "rendering" {
		t.Fatalf("capture mode values mismatch: %#v", captureMode)
	}
	findListOption(t, tool, "--annotate-elements")
	assertListOptionMissing(t, tool, "CaptureMode")
}

// Tests that list output uses command-specific option aliases.
func TestNewListCatalogUsesSpecialOptionAliases(t *testing.T) {
	cache := clicore.ToolsCache{
		Tools: []clicore.ToolDefinition{
			{
				Name: clicore.RunTestsCommandName,
				InputSchema: clicore.InputSchema{
					Properties: map[string]clicore.ToolProperty{
						"UnsavedChanges": {
							Type:    "string",
							Default: "save",
							Enum:    []string{"save", "fail", "discard"},
						},
					},
				},
			},
			{
				Name: clicore.CompileCommandName,
				InputSchema: clicore.InputSchema{
					Properties: map[string]clicore.ToolProperty{
						tooldocs.ReloadExternalSceneChangesPropertyName: {Type: "boolean", Default: true},
					},
				},
			},
		},
	}

	catalog := newListCatalog(cache)

	runTestsTool := findListTool(t, catalog, clicore.RunTestsCommandName)
	unsavedChanges := findListOption(t, runTestsTool, "--unsaved-changes")
	if unsavedChanges.Default != "save" {
		t.Fatalf("unsaved-changes default mismatch: %#v", unsavedChanges)
	}
	if len(unsavedChanges.Values) != 3 ||
		unsavedChanges.Values[0] != "save" ||
		unsavedChanges.Values[1] != "fail" ||
		unsavedChanges.Values[2] != "discard" {
		t.Fatalf("unsaved-changes values mismatch: %#v", unsavedChanges)
	}
	skipCompile := findListOption(t, runTestsTool, tooldocs.RunTestsSkipCompileOptionName)
	if skipCompile.Type != "boolean" {
		t.Fatalf("skip-compile type mismatch: %#v", skipCompile)
	}
	if skipCompile.Description != "Skip the automatic compile before running tests; use only while validating active hot-reload patches." {
		t.Fatalf("skip-compile description mismatch: %#v", skipCompile)
	}

	if affected := findListOption(t, runTestsTool, "--affected"); affected.Type != "boolean" || affected.Description == "" {
		t.Fatalf("affected mismatch: %#v", affected)
	}

	compileTool := findListTool(t, catalog, clicore.CompileCommandName)
	stopOnExternalSceneChanges := findListOption(t, compileTool, "--stop-on-external-scene-changes")
	if stopOnExternalSceneChanges.Default != false {
		t.Fatalf("stop-on-external-scene-changes default mismatch: %#v", stopOnExternalSceneChanges)
	}
	assertListOptionMissing(t, compileTool, "--no-reload-external-scene-changes")
}

// Tests that list output renders numeric enum defaults as their public value names.
func TestNewListCatalogUsesEnumNameForNumericDefault(t *testing.T) {
	cache := clicore.ToolsCache{
		Tools: []clicore.ToolDefinition{
			{
				Name: "screenshot",
				InputSchema: clicore.InputSchema{
					Properties: map[string]clicore.ToolProperty{
						"CaptureMode": {
							Type:    "string",
							Default: float64(0),
							Enum:    []string{"window", "rendering"},
						},
					},
				},
			},
		},
	}

	catalog := newListCatalog(cache)

	tool := findListTool(t, catalog, "screenshot")
	captureMode := findListOption(t, tool, "--capture-mode")
	if captureMode.Default != "window" {
		t.Fatalf("capture mode default mismatch: %#v", captureMode)
	}
}

// Tests that list output includes CLI-side options that are not Unity schema properties.
func TestNewListCatalogIncludesExecuteDynamicCodeCodeFile(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), clicore.ExecuteDynamicCodeCommandName)
	if !ok {
		t.Fatal("execute-dynamic-code was not found in default tools")
	}

	catalog := newListCatalog(clicore.ToolsCache{Tools: []clicore.ToolDefinition{tool}})
	executeDynamicCode := findListTool(t, catalog, clicore.ExecuteDynamicCodeCommandName)

	findListOption(t, executeDynamicCode, tooldocs.DynamicCodeFileOptionName)
}

// Tests that list output includes the CLI-side --await orchestration flags for
// enable-pause-point, which are not part of the Unity-side EnablePausePointSchema.
func TestNewListCatalogIncludesEnablePausePointAwaitOptions(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), pausePointEnableCommandName)
	if !ok {
		t.Fatal("enable-pause-point was not found in default tools")
	}

	catalog := newListCatalog(clicore.ToolsCache{Tools: []clicore.ToolDefinition{tool}})
	enablePausePoint := findListTool(t, catalog, pausePointEnableCommandName)

	findListOption(t, enablePausePoint, "--"+tooldocs.PausePointEnableAwaitFlagName)
	findListOption(t, enablePausePoint, "--"+tooldocs.PausePointCapturedVariablesFlagName)
	findListOption(t, enablePausePoint, "--"+tooldocs.PausePointCapturedVariableNamesFlagName)
	findListOption(t, enablePausePoint, "--"+tooldocs.PausePointExpectFlagName)
	findListOption(t, enablePausePoint, "--"+tooldocs.PausePointTriggerFlagName)
	findListOption(t, enablePausePoint, "--"+tooldocs.PausePointResumePlayFlagName)
}

// Tests that list output includes clear-pause-point's CLI-only --file/--line flags, which are
// not part of the Unity-side ClearPausePointSchema.
func TestNewListCatalogIncludesClearPausePointFileLineOptions(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), pausePointClearCommandName)
	if !ok {
		t.Fatal("clear-pause-point was not found in default tools")
	}

	catalog := newListCatalog(clicore.ToolsCache{Tools: []clicore.ToolDefinition{tool}})
	clearPausePoint := findListTool(t, catalog, pausePointClearCommandName)

	findListOption(t, clearPausePoint, "--"+tooldocs.PausePointFileFlagName)
	findListOption(t, clearPausePoint, "--"+tooldocs.PausePointLineFlagName)
}

// Tests that list output includes record-video's CLI-only one-shot flags, which are not part of the
// Unity-side RecordVideoSchema.
func TestNewListCatalogIncludesRecordVideoOneShotOptions(t *testing.T) {
	tool, ok := clicore.FindTool(clicore.LoadDefaultTools(), tooldocs.RecordVideoCommandName)
	if !ok {
		t.Fatal("record-video was not found in default tools")
	}

	catalog := newListCatalog(clicore.ToolsCache{Tools: []clicore.ToolDefinition{tool}})
	recordVideo := findListTool(t, catalog, tooldocs.RecordVideoCommandName)

	findListOption(t, recordVideo, "--"+tooldocs.RecordVideoSecondsFlagName)
	findListOption(t, recordVideo, "--"+tooldocs.RecordVideoTriggerFlagName)
}

// Tests that list replaces Unity's generated placeholder descriptions with the embedded catalog's
// real text. list formats the raw get-tool-details response, so it does not inherit the fallback the
// project-cache loader applies for `--help`.
func TestFormatToolListResultFillsPlaceholderDescriptions(t *testing.T) {
	content := formatToolListResult([]byte(`{
  "tools": [
    {
      "name": "simulate-keyboard",
      "parameterSchema": {
        "Properties": {
          "Duration": {"Type": "number", "Description": "Parameter: Duration"}
        }
      }
    }
  ]
}`), "")

	catalog := decodeListCatalog(t, content)
	simulateKeyboard := findListTool(t, catalog, "simulate-keyboard")

	if simulateKeyboard.Description == "" {
		t.Error("tool description was not filled from the embedded catalog")
	}
	option := findListOption(t, simulateKeyboard, "--duration")
	if option.Description == "Parameter: Duration" || option.Description == "" {
		t.Errorf("option placeholder description was not replaced: %q", option.Description)
	}
}

// Tests that an unset string parameter reports no default at all, matching --help. Unity reports an
// empty string for these, which would otherwise claim the option defaults to "".
func TestNewListCatalogOmitsEmptyStringDefaults(t *testing.T) {
	catalog := newListCatalog(clicore.ToolsCache{Tools: []clicore.ToolDefinition{{
		Name: "screenshot",
		ParameterSchema: clicore.InputSchema{Properties: map[string]clicore.ToolProperty{
			"OutputPath": {Type: "string", Description: "Where to write the file", DefaultValue: ""},
		}},
	}}})

	option := findListOption(t, findListTool(t, catalog, "screenshot"), "--output-path")
	if option.Default != nil {
		t.Errorf("empty-string default was reported: %#v", option.Default)
	}
}

// Tests that list reports the description written in the installed package's SKILL.md table, so the
// table an agent reads and the list an agent queries cannot disagree.
func TestFormatToolListResultReadsDescriptionsFromTheInstalledSkill(t *testing.T) {
	projectRoot := writeSkillFixtureProject(t, "Parsed straight out of the skill table.")

	content := formatToolListResult([]byte(`{
  "tools": [
    {
      "name": "simulate-keyboard",
      "parameterSchema": {
        "Properties": {
          "Duration": {"Type": "number", "Description": "Parameter: Duration"}
        }
      }
    }
  ]
}`), projectRoot)

	simulateKeyboard := findListTool(t, decodeListCatalog(t, content), "simulate-keyboard")
	if simulateKeyboard.Description != "Simulate keyboard input from the fixture skill." {
		t.Errorf("tool description was not read from the skill: %q", simulateKeyboard.Description)
	}
	option := findListOption(t, simulateKeyboard, "--duration")
	if option.Description != "Parsed straight out of the skill table." {
		t.Errorf("option description was not read from the skill: %q", option.Description)
	}
}

// Tests that a project with no installed package keeps the previous output, since a missing skill
// must only cost freshness and never the command itself.
func TestFormatToolListResultKeepsEmbeddedTextWithoutASkill(t *testing.T) {
	content := formatToolListResult([]byte(`{
  "tools": [
    {
      "name": "simulate-keyboard",
      "parameterSchema": {
        "Properties": {
          "Duration": {"Type": "number", "Description": "Parameter: Duration"}
        }
      }
    }
  ]
}`), t.TempDir())

	option := findListOption(t, findListTool(t, decodeListCatalog(t, content), "simulate-keyboard"), "--duration")
	if option.Description == "" || option.Description == "Parameter: Duration" {
		t.Errorf("the embedded description was lost: %q", option.Description)
	}
}

// writeSkillFixtureProject builds a Unity project holding a uloop package whose simulate-keyboard
// skill documents --duration with the given text.
func writeSkillFixtureProject(t *testing.T, durationDescription string) string {
	t.Helper()

	projectRoot := t.TempDir()
	packageRoot := filepath.Join(projectRoot, "Packages", "src")
	skillDirectory := filepath.Join(packageRoot, "Editor", "FirstPartyTools", "SimulateKeyboard", "Skill")
	if err := os.MkdirAll(skillDirectory, 0o755); err != nil {
		t.Fatalf("failed to create the skill directory: %v", err)
	}
	manifest := []byte(`{"name":"io.github.hatayama.uloopmcp"}`)
	if err := os.WriteFile(filepath.Join(packageRoot, "package.json"), manifest, 0o644); err != nil {
		t.Fatalf("failed to write the package manifest: %v", err)
	}

	skill := "---\n" +
		"name: uloop-simulate-keyboard\n" +
		"toolName: simulate-keyboard\n" +
		"description: \"Simulate keyboard input from the fixture skill.\"\n" +
		"---\n\n" +
		"| Parameter | Type | Default | Description |\n" +
		"|-----------|------|---------|-------------|\n" +
		"| `--duration` | number | `0` | " + durationDescription + " |\n"
	if err := os.WriteFile(filepath.Join(skillDirectory, "SKILL.md"), []byte(skill), 0o644); err != nil {
		t.Fatalf("failed to write the fixture skill: %v", err)
	}
	return projectRoot
}

func decodeListCatalog(t *testing.T, content []byte) listCatalog {
	t.Helper()

	var catalog listCatalog
	if err := json.Unmarshal(content, &catalog); err != nil {
		t.Fatalf("failed to decode list catalog: %v\n%s", err, content)
	}
	return catalog
}

func findListTool(t *testing.T, catalog listCatalog, name string) listTool {
	t.Helper()

	for _, tool := range catalog.Tools {
		if tool.Name == name {
			return tool
		}
	}
	t.Fatalf("tool %q was not listed: %#v", name, catalog.Tools)
	return listTool{}
}

func findListOption(t *testing.T, tool listTool, name string) listOption {
	t.Helper()

	for _, option := range tool.Options {
		if option.Name == name {
			return option
		}
	}
	t.Fatalf("option %q was not listed: %#v", name, tool.Options)
	return listOption{}
}

func assertListOptionMissing(t *testing.T, tool listTool, name string) {
	t.Helper()

	for _, option := range tool.Options {
		if option.Name == name {
			t.Fatalf("option %q should not be listed: %#v", name, tool.Options)
		}
	}
}

// Tests that list output gives a default with all its digits.
func TestFormatToolListResultKeepsTheDigitsOfADefault(t *testing.T) {
	result := formatToolListResult([]byte(`{
  "Tools": [
    {
      "name": "place-enemies",
      "parameterSchema": {"Properties": {"seed": {"Type": "number", "DefaultValue": 9223372036854775807}}}
    }
  ]
}`), "")

	if !strings.Contains(string(result), `"Default":9223372036854775807`) {
		t.Fatalf("the default lost digits: %s", result)
	}
}

// Tests that list output says which options a call needs, and says nothing about the others.
func TestFormatToolListResultMarksRequiredOptions(t *testing.T) {
	result := formatToolListResult([]byte(`{
  "Tools": [
    {
      "name": "place-enemies",
      "parameterSchema": {
        "Properties": {
          "count": {"Type": "number"},
          "scale": {"Type": "number", "DefaultValue": 1}
        },
        "Required": ["count"]
      }
    }
  ]
}`), "")

	tool := findListTool(t, decodeListCatalog(t, result), "place-enemies")
	if !findListOption(t, tool, "--count").Required {
		t.Fatalf("--count must be marked as required: %s", result)
	}
	if strings.Count(string(result), `"Required"`) != 1 {
		t.Fatalf("only the required option may carry the mark: %s", result)
	}
}
