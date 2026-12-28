package editorinstall

import (
	"os"
	"path/filepath"
	"runtime"
	"testing"
)

func TestHasOfficialCLIOnlyWhenUnityRunsIt(t *testing.T) {
	// Verifies `unity` on PATH counts as the official CLI unless it is an Editor, which answers to that name where file
	// names ignore case, and where someone linked it.
	programName := "unity"
	if runtime.GOOS == "windows" {
		programName = "unity.exe"
	}
	cases := []struct {
		name       string
		folder     string
		linkFolder string
		want       bool
	}{
		{name: "official CLI", folder: filepath.Join(".unity", "bin"), want: true},
		{name: "Editor on macOS", folder: filepath.Join("Unity.app", "Contents", "MacOS")},
		{name: "Editor on Windows", folder: filepath.Join("2022.3.1f1", "Editor")},
		{name: "link to the official CLI", folder: filepath.Join("cli", "1.0.0"), linkFolder: "bin", want: true},
		{name: "link to an Editor", folder: filepath.Join("Unity.app", "Contents", "MacOS"), linkFolder: "bin"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			root := t.TempDir()
			program := filepath.Join(root, testCase.folder, programName)
			writeTestFile(t, program, nil)
			onPath := filepath.Dir(program)
			if testCase.linkFolder != "" {
				onPath = filepath.Join(root, testCase.linkFolder)
				if err := os.MkdirAll(onPath, 0o755); err != nil {
					t.Fatal(err)
				}
				if err := os.Symlink(program, filepath.Join(onPath, programName)); err != nil {
					t.Skipf("this system does not let the test create a link: %v", err)
				}
			}
			t.Setenv("PATH", onPath)

			if got := HasOfficialCLI(); got != testCase.want {
				t.Fatalf("HasOfficialCLI() = %t, want %t", got, testCase.want)
			}
		})
	}
}

func TestHasOfficialCLIWithoutUnityOnPath(t *testing.T) {
	// Verifies a machine on which `unity` runs nothing has no official CLI.
	t.Setenv("PATH", t.TempDir())

	if HasOfficialCLI() {
		t.Fatal("no program named unity is on PATH")
	}
}
