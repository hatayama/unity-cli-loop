package unityprocess

import (
	"errors"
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

// Verifies which Editor the lookup picks beside a batch Editor of another tool, and that such a process counts as one
// of unknown project when its command line gives no absolute project path, since a relative one belongs to the directory
// its script ran in.
func TestSelectProjectProcessWithAForeignBatchEditor(t *testing.T) {
	projectRoot := t.TempDir()
	t.Chdir(projectRoot)
	foreign := UnityProcess{Pid: 1, Batch: true, ForeignBatch: true, projectPath: projectRoot}
	cases := []struct {
		name      string
		processes []UnityProcess
		wantPid   int
		wantErr   error
	}{
		{name: "alone", processes: []UnityProcess{foreign}, wantPid: 1},
		{name: "before the project's own Editor", processes: []UnityProcess{foreign, {Pid: 2, projectPath: projectRoot}}, wantPid: 2},
		{name: "for another project", processes: []UnityProcess{{Pid: 1, Batch: true, ForeignBatch: true, projectPath: filepath.Join(projectRoot, "other")}}},
		{name: "without a project path", processes: []UnityProcess{{Pid: 1, Batch: true, ForeignBatch: true}}, wantErr: ErrUnidentifiedUnityEditor},
		{name: "with a relative project path", processes: []UnityProcess{{Pid: 1, Batch: true, ForeignBatch: true, projectPath: "."}}, wantErr: ErrUnidentifiedUnityEditor},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			process, err := selectProjectProcessDefinitively(testCase.processes, projectRoot)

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
