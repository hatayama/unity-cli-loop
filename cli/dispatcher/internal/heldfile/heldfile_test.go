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
	// Verifies that a refusal because of another program is tried again until it works, and that any other failure is
	// returned at once.
	cases := map[string]struct {
		refusals []error
		want     error
		wantRuns int
	}{
		"works at once":            {nil, nil, 1},
		"held for a moment":        {[]error{errHeld, errHeld}, nil, 3},
		"other failure":            {[]error{errOther}, errOther, 1},
		"held, then other failure": {[]error{errHeld, errOther}, errOther, 2},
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

			err := retry(operation, isTestHeld, time.Minute, time.Millisecond)

			if !errors.Is(err, testCase.want) || runs != testCase.wantRuns {
				t.Fatalf("got %v after %d runs, want %v after %d", err, runs, testCase.want, testCase.wantRuns)
			}
		})
	}
}

func isTestHeld(err error) bool {
	return errors.Is(err, errHeld)
}

func TestRetryGivesUpOnAFileThatStaysHeld(t *testing.T) {
	// Verifies that a refusal without an end is returned when the patience is over, because the same answer can stand for
	// missing permissions.
	runs := 0

	err := retry(func() error { runs++; return errHeld }, isTestHeld, 20*time.Millisecond, time.Millisecond)

	if !errors.Is(err, errHeld) || runs < 2 {
		t.Fatalf("got %v after %d runs", err, runs)
	}
}

func TestRenameAndRemoveAllOutlastAnotherProgramWithTheFile(t *testing.T) {
	// Verifies with real files that a folder can be renamed and deleted although something has a file in it open for a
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

	if err := Rename(folder, renamed); err != nil {
		t.Fatalf("rename: %v", err)
	}

	holdForAMoment(t, filepath.Join(renamed, "file"))
	if err := RemoveAll(renamed); err != nil {
		t.Fatalf("remove: %v", err)
	}
	if _, err := os.Stat(renamed); !os.IsNotExist(err) {
		t.Fatalf("the folder is still there: %v", err)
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
