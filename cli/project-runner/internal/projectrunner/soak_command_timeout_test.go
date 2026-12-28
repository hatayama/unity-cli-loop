package projectrunner

import (
	"os"
	"path/filepath"
	"regexp"
	"strconv"
	"testing"
	"time"
)

// Verifies the soak scripts do not kill a command before its wait for the running one ends, which would
// hide the busy answer they report and retry.
func TestSoakScriptsKillACommandOnlyAfterTheBusyWait(t *testing.T) {
	defaults := map[string]*regexp.Regexp{
		"soak-loop.ps1": regexp.MustCompile(`(?m)^\s*\[int\]\$CommandTimeoutSeconds = (\d+)`),
		"soak-loop.sh":  regexp.MustCompile(`(?m)^CMD_TIMEOUT_SECONDS=(\d+)`),
	}
	for name, pattern := range defaults {
		content, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "scripts", name))
		if err != nil {
			t.Fatal(err)
		}
		match := pattern.FindSubmatch(content)
		if match == nil {
			t.Fatalf("%s: no default kill bound found", name)
		}
		seconds, err := strconv.Atoi(string(match[1]))
		if err != nil {
			t.Fatal(err)
		}
		if bound := time.Duration(seconds) * time.Second; bound <= busyWaitDefaults.budget {
			t.Errorf("%s kills a command after %v, want more than the wait of %v", name, bound, busyWaitDefaults.budget)
		}
	}
}
