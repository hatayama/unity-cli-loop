package heldfile

import (
	"errors"
	"os"
	"path/filepath"
	"testing"
	"time"
)

var (
	errHeld  = errors.New("held")
	errOther = errors.New("other")
)

func TestRetryWaitsOnlyForAFileThatIsHeld(t *testing.T) {
	// Verifies that a refusal because of another program is tried again until it works or the patience ends, and that any
	// other failure is returned at once.
	cases := map[string]struct {
		refusals []error
		patience time.Duration
		want     error
		wantRuns int
	}{
		"works at once":            {nil, time.Minute, nil, 1},
		"held for a moment":        {[]error{errHeld, errHeld}, time.Minute, nil, 3},
		"other failure":            {[]error{errOther}, time.Minute, errOther, 1},
		"held, then other failure": {[]error{errHeld, errOther}, time.Minute, errOther, 2},
		"held for too long":        {[]error{errHeld, errHeld}, -time.Second, errHeld, 1},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			runs := 0
			operation := func() error {
				runs++
				if runs <= len(testCase.refusals) {
					return testCase.refusals[runs-1]
				}
				return nil
			}

			err := retry(operation, func(err error) bool { return errors.Is(err, errHeld) }, testCase.patience, time.Millisecond)

			if !errors.Is(err, testCase.want) || runs != testCase.wantRuns {
				t.Fatalf("got %v after %d runs, want %v after %d", err, runs, testCase.want, testCase.wantRuns)
			}
		})
	}
}

func TestRetryOutlastsAnotherProgramWithTheFile(t *testing.T) {
	// Verifies with real files that a folder can be renamed and a file deleted although something has the file open for a
	// moment. Only Windows refuses that.
	parent := t.TempDir()
	folder := filepath.Join(parent, "new")
	path := filepath.Join(folder, "file")
	if err := os.Mkdir(folder, 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte("content"), 0o644); err != nil {
		t.Fatal(err)
	}
	holdForAMoment(t, path)
	renamed := filepath.Join(parent, "renamed")

	if err := Retry(func() error { return os.Rename(folder, renamed) }); err != nil {
		t.Fatalf("rename: %v", err)
	}

	holdForAMoment(t, filepath.Join(renamed, "file"))
	if err := Retry(func() error { return os.Remove(filepath.Join(renamed, "file")) }); err != nil {
		t.Fatalf("remove: %v", err)
	}
}

func holdForAMoment(t *testing.T, path string) {
	t.Helper()
	file, err := os.Open(path)
	if err != nil {
		t.Fatal(err)
	}
	time.AfterFunc(200*time.Millisecond, func() { _ = file.Close() })
}
