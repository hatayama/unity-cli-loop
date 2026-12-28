package unityprocess

import (
	"errors"
	"os"
	"path/filepath"
	"testing"
)

// Verifies the batch Editor of another tool is listed with its project and the marks that tell it apart, in the command
// line forms of macOS, Linux and Windows, while the import worker it started stays out of the list.
func TestListedProcessesKeepABatchEditorAnotherToolStarted(t *testing.T) {
	matchAll := func(match func(int, []string) (UnityProcess, bool), commands ...[]string) []UnityProcess {
		processes := []UnityProcess{}
		for index, args := range commands {
			if process, matched := match(index+1, args); matched {
				processes = append(processes, process)
			}
		}
		return processes
	}
	const linuxEditor = "/opt/Unity/Editor/Unity"
	const linuxHubEditor = "/opt/Unity/Editor/unityhub-unity-editor-2022.3.62f3"
	cases := []struct {
		name            string
		processes       []UnityProcess
		wantProjectPath string
		wantLogFile     string
	}{
		{
			name: "macOS",
			processes: matchAll(matchMacUnityProcess,
				[]string{macEditorForTest, "-batchmode", "-projectPath", "/work/my game", "-logFile", "/tmp/editor.log"},
				[]string{macEditorForTest, "-adb2", "-batchMode", "-noUpm", "-name", "AssetImportWorker0", "-projectPath", "/work/my game"}),
			wantProjectPath: "/work/my game",
			wantLogFile:     "/tmp/editor.log",
		},
		{
			name: "macOS in another case and the equals form",
			processes: matchAll(matchMacUnityProcess,
				[]string{macEditorForTest, "-projectpath=/work/game", "-batchMode"}),
			wantProjectPath: "/work/game",
		},
		{
			name: "Linux",
			processes: matchAll(matchLinuxUnityProcess,
				[]string{linuxEditor, "-batchmode", "-projectpath", "/work/game"},
				[]string{linuxEditor, "-batchMode", "-name", "AssetImportWorker0", "-projectPath", "/work/game"}),
			wantProjectPath: "/work/game",
		},
		{
			name: "Linux through the Hub's hardlink",
			processes: matchAll(matchLinuxUnityProcess,
				[]string{linuxHubEditor, "-projectpath", "/work/game", "-batchmode"},
				[]string{"unityhub-unity-editor-2022.3.62f3", "-batchMode", "-name", "AssetImportWorker0", "-projectPath", "/work/game"}),
			wantProjectPath: "/work/game",
		},
		{
			name: "Windows",
			processes: parseWindowsUnityProcesses(
				windowsProcessListLine("1", windowsEditorForTest+` -batchmode -projectPath "C:\work\my game"`) +
					windowsProcessListLine("2", windowsEditorForTest+` -adb2 -batchMode -noUpm -name AssetImportWorker0 -projectPath "C:\work\my game"`)),
			wantProjectPath: `C:\work\my game`,
		},
		{
			name: "Windows with a quoted flag after a path ending in a backslash",
			processes: parseWindowsUnityProcesses(
				windowsProcessListLine("1", windowsEditorForTest+` -projectPath "C:\my game\\" "-batchmode"`)),
			wantProjectPath: `C:\my game\`,
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			want := UnityProcess{
				Pid: 1, Batch: true, ForeignBatch: true, projectPath: testCase.wantProjectPath, LogFile: testCase.wantLogFile,
			}
			if len(testCase.processes) != 1 || testCase.processes[0] != want {
				t.Fatalf("processes = %#v, want only %#v", testCase.processes, want)
			}
		})
	}
}

// Verifies only a batch Editor without the uloop launch marker is marked as another tool's, in each platform's form.
func TestListedProcessesDoNotMarkOtherEditorsAsForeignBatch(t *testing.T) {
	cases := []struct {
		name  string
		flags []string
		batch bool
	}{
		{name: "batch Editor uloop started", flags: []string{"-batchmode", "-launchedByUloop"}, batch: true},
		{name: "GUI Editor uloop started", flags: []string{"-launchedByUloop"}},
		{name: "GUI Editor another tool started", flags: []string{"-useHub"}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			macProcess, macMatched := matchMacUnityProcess(1, append([]string{macEditorForTest, "-projectPath", "/work/game"}, testCase.flags...))
			linuxProcess, linuxMatched := matchLinuxUnityProcess(1, append([]string{"/opt/Unity/Editor/Unity", "-projectpath", "/work/game"}, testCase.flags...))
			commandLine := windowsEditorForTest + ` -projectPath C:\work\game`
			for _, flag := range testCase.flags {
				commandLine += " " + flag
			}
			windowsProcesses := parseWindowsCommandLineForTest(commandLine)
			if !macMatched || !linuxMatched || len(windowsProcesses) != 1 {
				t.Fatalf("not listed: macOS %v, Linux %v, Windows %#v", macMatched, linuxMatched, windowsProcesses)
			}
			for _, process := range []UnityProcess{macProcess, linuxProcess, windowsProcesses[0]} {
				if process.ForeignBatch || process.Batch != testCase.batch {
					t.Fatalf("process = %#v, want Batch %v and no ForeignBatch", process, testCase.batch)
				}
			}
		})
	}
}

// Verifies which Editor the lookup picks beside a batch Editor of another tool. One whose command line gives no absolute
// project path is the project's while the project's lockfile is held, and does not count at all while it is not, since it
// then works on another project. A relative path belongs to the directory its script ran in, not to the one read here.
func TestSelectProjectProcessWithAForeignBatchEditor(t *testing.T) {
	foreignBatch := func(pid int, projectPath string) UnityProcess {
		return UnityProcess{Pid: pid, Batch: true, ForeignBatch: true, projectPath: projectPath}
	}
	cases := []struct {
		name string
		// processes gets the project's root and returns what is listed.
		processes    func(string) []UnityProcess
		lockfileHeld bool
		wantPid      int
		wantErr      error
	}{
		{name: "alone", processes: func(root string) []UnityProcess { return []UnityProcess{foreignBatch(1, root)} }, wantPid: 1},
		{
			name: "before the project's own Editor",
			processes: func(root string) []UnityProcess {
				return []UnityProcess{foreignBatch(1, root), {Pid: 2, projectPath: root}}
			},
			lockfileHeld: true, wantPid: 2,
		},
		{
			name:         "for another project",
			processes:    func(root string) []UnityProcess { return []UnityProcess{foreignBatch(1, filepath.Join(root, "other"))} },
			lockfileHeld: true,
		},
		{
			name:         "without a project path while the project is open",
			processes:    func(string) []UnityProcess { return []UnityProcess{foreignBatch(1, "")} },
			lockfileHeld: true, wantPid: 1,
		},
		{
			name:         "with a relative project path while the project is open",
			processes:    func(string) []UnityProcess { return []UnityProcess{foreignBatch(1, "client")} },
			lockfileHeld: true, wantPid: 1,
		},
		{name: "without a project path while the project is not open", processes: func(string) []UnityProcess { return []UnityProcess{foreignBatch(1, "")} }},
		{name: "with a relative project path while the project is not open", processes: func(string) []UnityProcess { return []UnityProcess{foreignBatch(1, ".")} }},
		{
			name: "of unknown project before the one that names the project",
			processes: func(root string) []UnityProcess {
				return []UnityProcess{foreignBatch(1, "."), foreignBatch(2, root)}
			},
			lockfileHeld: true, wantPid: 2,
		},
		{
			name: "of unknown project before the project's own Editor",
			processes: func(root string) []UnityProcess {
				return []UnityProcess{foreignBatch(1, "."), {Pid: 2, projectPath: root}}
			},
			lockfileHeld: true, wantPid: 2,
		},
		{
			name:      "beside a GUI Editor of unknown project while the project is not open",
			processes: func(string) []UnityProcess { return []UnityProcess{foreignBatch(1, "."), {Pid: 2}} },
			wantErr:   ErrUnidentifiedUnityEditor,
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			projectRoot := t.TempDir()
			t.Chdir(projectRoot)
			writeProjectLockfile(t, projectRoot, testCase.lockfileHeld)

			process, err := selectProjectProcessDefinitively(testCase.processes(projectRoot), projectRoot)

			if !errors.Is(err, testCase.wantErr) {
				t.Fatalf("err = %v, want %v", err, testCase.wantErr)
			}
			gotPid := 0
			if process != nil {
				gotPid = process.Pid
			}
			if gotPid != testCase.wantPid {
				t.Fatalf("pid = %d, want %d", gotPid, testCase.wantPid)
			}
		})
	}
}

// Verifies a batch Editor of unknown project does not count for a project without a lockfile, which no Editor has open,
// and that a lockfile that cannot be checked is an error instead of an answer that no Editor runs.
func TestSelectProjectProcessWithAForeignBatchEditorAndNoReadableLockfile(t *testing.T) {
	processes := []UnityProcess{{Pid: 1, Batch: true, ForeignBatch: true, projectPath: "."}}

	projectRoot := t.TempDir()
	process, err := selectProjectProcessDefinitively(processes, projectRoot)
	if process != nil || err != nil {
		t.Fatalf("without a lockfile: %+v, %v; want no Editor", process, err)
	}

	// A name with a NUL byte is refused by every operating system, whoever runs the test.
	process, err = selectProjectProcessDefinitively(processes, projectRoot+"\x00")
	if process != nil || err == nil {
		t.Fatalf("with a lockfile that cannot be checked: %+v, %v; want an error", process, err)
	}
}

// writeProjectLockfile leaves a lockfile in the project, held as by a running Editor or left over from one that is gone.
func writeProjectLockfile(t *testing.T, projectRoot string, held bool) {
	t.Helper()
	lockfilePath := LockfilePath(projectRoot)
	if err := os.MkdirAll(filepath.Dir(lockfilePath), 0o755); err != nil {
		t.Fatalf("failed to create the Temp directory: %v", err)
	}
	if held {
		holdLockfile(t, lockfilePath)
		return
	}
	if err := os.WriteFile(lockfilePath, []byte{}, 0o644); err != nil {
		t.Fatalf("failed to create the lockfile: %v", err)
	}
}
