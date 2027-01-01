package clicore

import (
	"os"
	"path/filepath"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clitest"
	"github.com/hatayama/unity-cli-loop/common/tools"
)

func writeToolCatalogForTest(t *testing.T, projectRoot string, content string, modified time.Time) {
	t.Helper()
	directory := filepath.Join(projectRoot, tools.CacheDirectoryName)
	if err := os.MkdirAll(directory, 0o700); err != nil {
		t.Fatal(err)
	}
	path := filepath.Join(directory, tools.CacheFileName)
	if err := os.WriteFile(path, []byte(content), 0o600); err != nil {
		t.Fatal(err)
	}
	if err := os.Chtimes(path, modified, modified); err != nil {
		t.Fatal(err)
	}
}

// Verifies that a tool turned off in the settings is not available although tools.json, which Unity writes only when it
// loads its scripts, still lists it, and that it is available again once it is turned on.
func TestExecuteDynamicCodeIsNotAvailableWhileItIsTurnedOff(t *testing.T) {
	projectRoot := createReadinessUnityProject(t)
	settings := filepath.Join(uloopSettingsDir, toolSettingsFile)
	writeToolCatalogForTest(t, projectRoot, `{"tools":[{"name":"execute-dynamic-code"}]}`, time.Now().Add(-time.Minute))
	availability := newExecuteDynamicCodeAvailability(projectRoot, isExecuteDynamicCodeListed)

	for _, step := range []struct {
		disabled string
		want     bool
	}{
		{disabled: `[]`, want: true},
		{disabled: `["execute-dynamic-code"]`, want: false},
		{disabled: `["compile"]`, want: true},
	} {
		clitest.WriteProjectFile(t, projectRoot, settings, `{"disabledTools":`+step.disabled+`}`)
		if got := availability.get(); got != step.want {
			t.Errorf("turned off %s: a wait says available = %v", step.disabled, got)
		}
		if got := isExecuteDynamicCodeAvailable(projectRoot); got != step.want {
			t.Errorf("turned off %s: a single look says available = %v", step.disabled, got)
		}
	}
}

// Verifies the availability is read once while tools.json stays the same, and read again once it is
// written, appears, or disappears.
func TestExecuteDynamicCodeAvailabilityReadsTheCatalogOnlyWhenItChanges(t *testing.T) {
	projectRoot := t.TempDir()
	reads := 0
	availability := newExecuteDynamicCodeAvailability(projectRoot, func(string) bool {
		reads++
		return reads%2 == 1
	})

	first := availability.get()
	availability.get()
	if reads != 1 || !first {
		t.Fatalf("reads = %d, first = %v; a missing catalog must be read once", reads, first)
	}

	written := time.Now().Add(-time.Minute)
	writeToolCatalogForTest(t, projectRoot, "{}", written)
	if availability.get() || reads != 2 {
		t.Fatalf("reads = %d; a catalog that appeared must be read again", reads)
	}
	availability.get()
	if reads != 2 {
		t.Fatalf("reads = %d; an unchanged catalog must not be read again", reads)
	}

	writeToolCatalogForTest(t, projectRoot, "{\"tools\":[]}", written.Add(time.Second))
	availability.get()
	if reads != 3 {
		t.Fatalf("reads = %d; a rewritten catalog must be read again", reads)
	}

	if err := os.Remove(filepath.Join(projectRoot, tools.CacheDirectoryName, tools.CacheFileName)); err != nil {
		t.Fatal(err)
	}
	availability.get()
	if reads != 4 {
		t.Fatalf("reads = %d; a removed catalog must be read again", reads)
	}
}
