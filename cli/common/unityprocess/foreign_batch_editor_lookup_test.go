//go:build darwin || linux

package unityprocess

import (
	"context"
	"errors"
	"testing"
)

// Verifies the lookups that only talk to an Editor find a batch Editor of another tool, while the ones whose caller may
// stop the Editor name it in an error instead of returning it or reporting that none runs. This holds for one whose
// command line gives a relative project path too, as long as the project is open.
func TestFindRunningUnityProcessRefusesABatchEditorAnotherToolStarted(t *testing.T) {
	t.Run("absolute project path", func(t *testing.T) {
		projectRoot := t.TempDir()
		editor, _ := startEditorWithForkedCopy(t, projectRoot, "-batchmode")
		assertRefusedForeignBatchEditor(t, projectRoot, editor.Process.Pid)
	})
	t.Run("relative project path", func(t *testing.T) {
		projectRoot := t.TempDir()
		editor, _ := startEditorWithForkedCopy(t, ".", "-batchmode")
		writeProjectLockfile(t, projectRoot, true)
		assertRefusedForeignBatchEditor(t, projectRoot, editor.Process.Pid)
	})
}

func assertRefusedForeignBatchEditor(t *testing.T, projectRoot string, pid int) {
	t.Helper()
	ctx := context.Background()

	for name, find := range map[string]func(context.Context, string) (*UnityProcess, error){
		"FindAnyRunningUnityProcess":             FindAnyRunningUnityProcess,
		"FindAnyRunningUnityProcessDefinitively": FindAnyRunningUnityProcessDefinitively,
	} {
		process, err := find(ctx, projectRoot)
		if err != nil || process == nil || process.Pid != pid {
			t.Fatalf("%s = %+v, %v; want the Editor %d", name, process, err, pid)
		}
	}
	for name, find := range map[string]func(context.Context, string) (*UnityProcess, error){
		"FindRunningUnityProcess":             FindRunningUnityProcess,
		"FindRunningUnityProcessDefinitively": FindRunningUnityProcessDefinitively,
	} {
		process, err := find(ctx, projectRoot)
		var foreign ForeignBatchEditorError
		if process != nil || !errors.As(err, &foreign) || foreign.Pid != pid {
			t.Fatalf("%s = %+v, %v; want ForeignBatchEditorError for %d", name, process, err, pid)
		}
	}
}

// Verifies the copies a batch Editor of another tool forked are not listed for stopping, while those of a batch Editor
// uloop started are.
func TestFindForkedEditorCopiesLeavesOutAForeignBatchEditor(t *testing.T) {
	for _, testCase := range []struct {
		name       string
		flags      []string
		wantCopies int
	}{
		{name: "started by another tool", flags: []string{"-batchmode"}},
		{name: "started by uloop", flags: []string{"-batchmode", LaunchMarkerArg}, wantCopies: 1},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			projectRoot := t.TempDir()
			startEditorWithForkedCopy(t, projectRoot, testCase.flags...)

			copies, err := FindForkedEditorCopies(context.Background(), projectRoot)

			if err != nil || len(copies) != testCase.wantCopies {
				t.Fatalf("copies = %v, %v; want %d", copies, err, testCase.wantCopies)
			}
		})
	}
}
