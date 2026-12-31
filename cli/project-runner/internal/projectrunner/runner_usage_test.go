package projectrunner

import (
	"bytes"
	"context"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
)

// Verifies the project runner refuses dispatcher-owned bootstrap
// commands and points the caller at the global uloop dispatcher.
func TestRunProjectLocalRejectsDispatcherOwnedCommands(t *testing.T) {
	t.Chdir(t.TempDir())

	for _, command := range []string{
		"launch",
		"create-project",
		"install",
		"update",
		"uninstall",
		"version",
		"skills",
	} {
		var stdout bytes.Buffer
		var stderr bytes.Buffer
		code := RunProjectLocal(context.Background(), []string{command}, &stdout, &stderr)

		if code != 1 {
			t.Fatalf("%s: expected rejection exit code, got %d stdout=%s", command, code, stdout.String())
		}
		if !strings.Contains(stderr.String(), "global uloop dispatcher") {
			t.Fatalf("%s: rejection must point at the global uloop dispatcher: %s", command, stderr.String())
		}
		if !strings.Contains(stderr.String(), command) {
			t.Fatalf("%s: rejection must name the rejected command: %s", command, stderr.String())
		}
	}
}

// Verifies the project runner keeps its direct help output minimal and defers
// the full help UX to the global uloop dispatcher.
func TestRunProjectLocalHelpPrintsRunnerUsage(t *testing.T) {
	t.Chdir(t.TempDir())

	for _, args := range [][]string{
		{},
		{"--help"},
		{"-h"},
	} {
		var stdout bytes.Buffer
		var stderr bytes.Buffer
		code := RunProjectLocal(context.Background(), args, &stdout, &stderr)

		if code != 0 {
			t.Fatalf("%v: runner usage failed: code=%d stderr=%s", args, code, stderr.String())
		}
		if !strings.Contains(stdout.String(), "uloop-project-runner") {
			t.Fatalf("%v: runner usage must name the runner binary: %s", args, stdout.String())
		}
		if !strings.Contains(stdout.String(), "uloop --help") {
			t.Fatalf("%v: runner usage must defer to the dispatcher help: %s", args, stdout.String())
		}
	}
}

// Verifies command-level help requests on the runner print the minimal usage
// instead of executing the command or duplicating the dispatcher help UX.
func TestRunProjectLocalCommandHelpPrintsRunnerUsage(t *testing.T) {
	t.Chdir(t.TempDir())

	var stdout bytes.Buffer
	var stderr bytes.Buffer
	code := RunProjectLocal(context.Background(), []string{"compile", "--help"}, &stdout, &stderr)

	if code != 0 {
		t.Fatalf("compile --help failed: code=%d stderr=%s", code, stderr.String())
	}
	if !strings.Contains(stdout.String(), "uloop --help") {
		t.Fatalf("command help must defer to the dispatcher help: %s", stdout.String())
	}
	if strings.Contains(stdout.String(), "--force-recompile") {
		t.Fatalf("command help must not duplicate the full tool help: %s", stdout.String())
	}
}

// Verifies a bare --version request prints only the project runner version and is handled.
func TestTryHandleRunnerInfoRequestPrintsVersion(t *testing.T) {
	var stdout bytes.Buffer

	handled, code := tryHandleRunnerInfoRequest([]string{"--version"}, &stdout)

	if !handled || code != 0 {
		t.Fatalf("handled=%v code=%d", handled, code)
	}
	if got := strings.TrimSpace(stdout.String()); got != clicontract.ProjectRunnerVersion() {
		t.Fatalf("stdout = %q, want %q", got, clicontract.ProjectRunnerVersion())
	}
}
