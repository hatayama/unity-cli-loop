package dispatcher

import (
	"context"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// endedEditorReason is the line of an ended Editor's log that says why it ended.
const endedEditorReason = "com.example.missing: The file [/packages/missing/package.json] cannot be found"

// endedEditorLaunch is a launch whose Editor ends while launch waits for it.
type endedEditorLaunch struct {
	projectRoot string
	// sharedLog is the log every Editor without its own log file writes to.
	sharedLog string
	// logFile is the --log-file launch gets, empty for none.
	logFile string
	// running is the Editor launch finds, nil when launch starts one.
	running *clicore.UnityProcess
	// writesLog is the log the Editor writes to while launch waits, empty for none.
	writesLog string
	// endsEarly is whether the Editor ends before its log names the project.
	endsEarly bool
	// aborts is whether the Editor ends without removing its lockfile.
	aborts bool
}

func newEndedEditorLaunch(t *testing.T) endedEditorLaunch {
	t.Helper()
	home := t.TempDir()
	t.Setenv("HOME", home)
	t.Setenv("LOCALAPPDATA", home)
	sharedLog := unityprocess.DefaultEditorLogPath()
	if sharedLog == "" {
		t.Skip("this platform has no known Editor log location")
	}
	return endedEditorLaunch{projectRoot: createVersionedLaunchTestProject(t), sharedLog: sharedLog}
}

// foundRunning makes launch find an Editor that took the project's lockfile at startedAt and writes its log to logFile,
// or to the shared log when that is empty.
func (launch *endedEditorLaunch) foundRunning(t *testing.T, logFile string, startedAt time.Time) {
	t.Helper()
	launch.running = &clicore.UnityProcess{Pid: 4321, Batch: true, LogFile: logFile}
	lockfile := unityprocess.LockfilePath(launch.projectRoot)
	writeDispatcherTestFile(t, lockfile, "")
	if err := os.Chtimes(lockfile, startedAt, startedAt); err != nil {
		t.Fatal(err)
	}
}

func (launch *endedEditorLaunch) run(t *testing.T) clierrors.CLIError {
	t.Helper()
	deps := isolatedLaunchTestDeps(t)
	deps.findRunningUnityProcess = func(context.Context, string) (*clicore.UnityProcess, error) { return launch.running, nil }
	deps.waitForToolReadiness = func(
		_ context.Context, projectRoot string, _ time.Duration, _ clicore.DialogFinder, _ clicore.DialogLookSchedule, _ clicore.EditorLookup,
	) error {
		if launch.writesLog != "" {
			loggedProject := projectRoot
			if launch.endsEarly {
				loggedProject = ""
			}
			// Why a second later: a file system can stamp a write a little before the clock launch read.
			writeEndedEditorLog(t, launch.writesLog, loggedProject, time.Now().Add(time.Second))
		}
		lockfile := unityprocess.LockfilePath(projectRoot)
		if launch.aborts {
			writeDispatcherTestFile(t, lockfile, "")
		} else if err := os.RemoveAll(filepath.Dir(lockfile)); err != nil {
			t.Fatal(err)
		}
		return clicore.NewUnityNotRunningError(projectRoot, "", errors.New("connect failed"), true)
	}
	options := launchOptions{projectPath: launch.projectRoot, logFile: launch.logFile, batch: true}

	run := runLaunchForTest(t, options, deps)

	cliError := decodeLaunchErrorEnvelope(t, run.code, run.stderr).envelope.Error
	if cliError.ErrorCode != clierrors.ErrorCodeUnityNotRunning {
		t.Fatalf("ErrorCode = %q, want %s\n%s", cliError.ErrorCode, clierrors.ErrorCodeUnityNotRunning, run.stderr)
	}
	return cliError
}

// writeEndedEditorLog writes the log of an Editor of projectRoot that gave up on a package, last written at written. An
// empty projectRoot leaves out the lines that name the project.
func writeEndedEditorLog(t *testing.T, path string, projectRoot string, written time.Time) {
	t.Helper()
	lines := []string{"[Licensing::Module] Licensing is initialized"}
	if projectRoot != "" {
		lines = append(lines, "COMMAND LINE ARGUMENTS:", "Unity", "-projectPath", projectRoot,
			"Successfully changed project path to: "+projectRoot)
	}
	lines = append(lines,
		"An error occurred while resolving packages:",
		"  Project has invalid dependencies:",
		"    "+endedEditorReason,
		"[Package Manager] Server process was shutdown", "")
	writeDispatcherTestFile(t, path, strings.Join(lines, "\r\n"))
	if err := os.Chtimes(path, written, written); err != nil {
		t.Fatal(err)
	}
}

// Verifies launch names the log of the Editor it waited for and shows how that log ends: with --log-file, with the shared
// log and with the one newer Unity versions keep inside the project, for an Editor it started and for one it found
// running, for one that ended before its log named the project, and whether the Editor aborted or shut down in an orderly
// way, which alone is not called a possible crash.
func TestLaunchNamesTheLogOfAnEditorThatEnded(t *testing.T) {
	const own, shared, inProject = "its own log", "the shared log", "the log inside the project"
	for _, testCase := range []struct {
		running   bool
		log       string
		aborts    bool
		endsEarly bool
	}{
		{log: own},
		{log: own, aborts: true},
		{log: shared},
		{log: shared, aborts: true},
		{log: shared, endsEarly: true},
		{log: inProject},
		{running: true, log: own},
		{running: true, log: shared, aborts: true},
		{running: true, log: inProject},
	} {
		t.Run(fmt.Sprintf("%+v", testCase), func(t *testing.T) {
			launch := newEndedEditorLaunch(t)
			launch.aborts, launch.endsEarly = testCase.aborts, testCase.endsEarly
			logPath := map[string]string{
				own:       filepath.Join(t.TempDir(), "own.log"),
				shared:    launch.sharedLog,
				inProject: filepath.Join(launch.projectRoot, "Logs", "Editor.log"),
			}[testCase.log]
			// Why the shared log each time: an earlier session of the project left it, so it names the project and only
			// its age tells that it is not this Editor's.
			writeEndedEditorLog(t, launch.sharedLog, launch.projectRoot, time.Now().Add(-time.Hour))
			logFile := ""
			if testCase.log == own {
				logFile = logPath
			}
			if testCase.running {
				launch.foundRunning(t, logFile, time.Now().Add(-10*time.Minute))
				// Why not written while launch waits: an Editor can be silent from before launch came until it ends.
				writeEndedEditorLog(t, logPath, launch.projectRoot, time.Now().Add(-5*time.Minute))
			} else {
				launch.logFile, launch.writesLog = logFile, logPath
			}

			cliError := launch.run(t)

			if cliError.Details["EditorLog"] != logPath {
				t.Fatalf("EditorLog = %#v, want %q", cliError.Details["EditorLog"], logPath)
			}
			if lines, _ := cliError.Details["EditorLogLastLines"].([]any); !slices.Contains(lines, any(endedEditorReason)) {
				t.Fatalf("EditorLogLastLines = %#v, want the reason among them", cliError.Details["EditorLogLastLines"])
			}
			if len(cliError.NextActions) != 2 || !strings.Contains(cliError.NextActions[0], logPath) ||
				cliError.NextActions[1] != "Run `uloop launch` again." {
				t.Fatalf("NextActions = %#v, want the log before the launch step", cliError.NextActions)
			}
			if crash := strings.Contains(cliError.Message, "crash"); crash != testCase.aborts {
				t.Fatalf("message = %q, aborted = %v", cliError.Message, testCase.aborts)
			}
		})
	}
}

// Verifies launch names no log when it cannot tell that one is of the Editor that ended, even where the shared log names
// the project: that log and a --log-file can be left from an earlier session, the shared one can be another project's,
// and a relative -logFile of an Editor launch did not start counts from a directory launch does not know.
func TestLaunchNamesNoLogItCannotTellIsTheEditors(t *testing.T) {
	hourAgo := time.Now().Add(-time.Hour)
	for name, prepare := range map[string]func(t *testing.T, launch *endedEditorLaunch){
		"--log-file of an earlier session": func(t *testing.T, launch *endedEditorLaunch) {
			launch.logFile = filepath.Join(t.TempDir(), "own.log")
			writeEndedEditorLog(t, launch.logFile, launch.projectRoot, hourAgo)
			writeEndedEditorLog(t, launch.sharedLog, launch.projectRoot, hourAgo)
			writeEndedEditorLog(t, filepath.Join(launch.projectRoot, "Logs", "Editor.log"), launch.projectRoot, hourAgo)
		},
		"--log-file the Editor never wrote": func(t *testing.T, launch *endedEditorLaunch) {
			launch.logFile = filepath.Join(t.TempDir(), "own.log")
		},
		"shared log of an earlier session": func(t *testing.T, launch *endedEditorLaunch) {
			writeEndedEditorLog(t, launch.sharedLog, launch.projectRoot, hourAgo)
		},
		"shared log of another project": func(t *testing.T, launch *endedEditorLaunch) {
			writeEndedEditorLog(t, launch.sharedLog, t.TempDir(), time.Now().Add(time.Second))
		},
		"shared log from before the running Editor": func(t *testing.T, launch *endedEditorLaunch) {
			writeEndedEditorLog(t, launch.sharedLog, launch.projectRoot, hourAgo)
			launch.foundRunning(t, "", hourAgo.Add(time.Minute))
		},
		"shared log from before launch, running Editor without a lockfile yet": func(t *testing.T, launch *endedEditorLaunch) {
			writeEndedEditorLog(t, launch.sharedLog, launch.projectRoot, hourAgo)
			launch.running = &clicore.UnityProcess{Pid: 4321, Batch: true}
		},
		"shared log of an Editor that has not named its project, while another was running": func(t *testing.T, launch *endedEditorLaunch) {
			writeEndedEditorLog(t, launch.sharedLog, "", time.Now())
			launch.foundRunning(t, "", hourAgo)
		},
		"relative -logFile of the running Editor": func(t *testing.T, launch *endedEditorLaunch) {
			t.Chdir(t.TempDir())
			relativeLog := filepath.Join("Logs", "Editor.log")
			writeEndedEditorLog(t, relativeLog, launch.projectRoot, time.Now())
			launch.foundRunning(t, relativeLog, hourAgo)
		},
	} {
		t.Run(name, func(t *testing.T) {
			launch := newEndedEditorLaunch(t)
			launch.aborts = true
			prepare(t, &launch)

			cliError := launch.run(t)

			_, path := cliError.Details["EditorLog"]
			_, lines := cliError.Details["EditorLogLastLines"]
			if path || lines {
				t.Fatalf("Details = %#v, want no log", cliError.Details)
			}
			if !slices.Equal(cliError.NextActions, []string{"Run `uloop launch` again."}) {
				t.Fatalf("NextActions = %#v, want the launch step alone", cliError.NextActions)
			}
		})
	}
}
