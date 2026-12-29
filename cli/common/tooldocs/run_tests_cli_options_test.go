package tooldocs

import (
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/tools"
)

// Verifies the help of run-tests lists the flags only the CLI knows beside those of the Unity schema, and that
// --affected names the options it cannot go with by the names they have.
func TestVisibleOptionHelpEntriesIncludeRunTestsCLIOnlyOptions(t *testing.T) {
	tool, ok := tools.Find(tools.LoadDefault(), runTestsCommandName)
	if !ok {
		t.Fatalf("embedded catalog has no %q tool", runTestsCommandName)
	}
	entries := map[string]OptionHelpEntry{}
	for _, entry := range VisibleOptionHelpEntriesForTool(tool) {
		entries[entry.Name] = entry
	}
	for name, usage := range map[string]string{
		"--affected": "--affected", "--since": "--since <value>", "--skip-compile": "--skip-compile",
	} {
		if entry := entries[name]; entry.Usage != usage || entry.Description == "" {
			t.Fatalf("%s = %+v, want the usage %q and a description", name, entry, usage)
		}
	}
	for _, name := range []string{"--filter-type", "--filter-value", "--rerun-failed"} {
		if entries[name].Usage == "" || !strings.Contains(entries["--affected"].Description, name) {
			t.Fatalf("--affected must rule out %s, which must exist: %+v", name, entries["--affected"])
		}
	}
}
