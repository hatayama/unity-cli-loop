package tooldocs

import (
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/tools"
)

// Verifies the help of profile lists the flags only the CLI knows beside those of the Unity schema, and never tells a
// caller to combine them with --action.
func TestVisibleOptionHelpEntriesIncludeProfileCLIOnlyOptions(t *testing.T) {
	tool, ok := tools.Find(tools.LoadDefault(), ProfileCommandName)
	if !ok {
		t.Fatalf("embedded catalog has no %q tool", ProfileCommandName)
	}
	descriptions := map[string]string{}
	for _, entry := range VisibleOptionHelpEntriesForTool(tool) {
		descriptions[entry.Name] = entry.Description
	}
	for _, name := range []string{"--action", "--slow-frame-ms", "--compare", "--allocations", "--lines"} {
		if descriptions[name] == "" {
			t.Fatalf("help has no %s: %v", name, descriptions)
		}
	}
	for _, name := range []string{"--seconds", "--trigger"} {
		if !strings.Contains(descriptions[name], "Not with --action") {
			t.Fatalf("%s = %q", name, descriptions[name])
		}
	}
}
