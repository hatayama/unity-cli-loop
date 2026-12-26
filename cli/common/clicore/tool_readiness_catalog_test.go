package clicore

import (
	"os"
	"path/filepath"
	"testing"
	"time"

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
