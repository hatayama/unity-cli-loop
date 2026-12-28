package unityprocess

import (
	"bytes"
	"context"
	"encoding/base64"
	"encoding/binary"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path"
	"path/filepath"
	"regexp"
	"runtime"
	"strconv"
	"strings"
	"time"
)

const windowsPowerShellCommand = "powershell"

var (
	// macUnityExecutablePattern leaves the name of the application open: Unity Hub also takes an Editor whose
	// application was renamed, and only the executable in it is always called Unity.
	macUnityExecutablePattern     = regexp.MustCompile(`(?i)\.app/Contents/MacOS/Unity$`)
	windowsUnityExecutablePattern = regexp.MustCompile(`(?i)Unity\.exe`)
)

type UnityProcess struct {
	Pid int
	// Batch is true for an Editor started with -batchmode, by uloop launch or by another tool. Such an Editor has no
	// window, so nothing focuses it.
	Batch bool
	// ForeignBatch is true for a batch Editor that uloop launch did not start. It may be a build or a test run, so
	// uloop must not stop it.
	ForeignBatch bool
	// NoGraphics is true for an Editor started with -nographics. It has no graphics device, so no camera renders in
	// it, and launch must say so when it reuses one.
	NoGraphics bool
	// LogFile is the Editor log path its command line names with -logFile, empty when it names none or
	// writes the log to stdout.
	LogFile string
	// projectPath is empty for an Editor whose command line does not name its project, and for a Unity
	// process whose command line could not be read.
	projectPath string
	// isForkedCopy is true for a copy an Editor forked that has not become another program. It carries the
	// Editor's command line without being one.
	isForkedCopy bool
}

// ErrUnidentifiedUnityEditor reports that no Editor is listed for the project while an Editor whose
// command line does not name its project is running, so that Editor may be the project's.
var ErrUnidentifiedUnityEditor = errors.New(
	"a Unity Editor whose command line does not name its project is running, so it may be this project's Editor")

type RestoreFocusFunc func(context.Context) error

// FindRunningUnityProcess returns the running Editor listed for projectRoot that uloop may reuse, restart or quit, or nil
// when no Editor is listed. When only a batch Editor of another tool has the project open, it returns
// ForeignBatchEditorError, so a caller that never asks who started the Editor cannot stop a build or a test run.
func FindRunningUnityProcess(ctx context.Context, projectRoot string) (*UnityProcess, error) {
	return refuseForeignBatchEditor(FindAnyRunningUnityProcess(ctx, projectRoot))
}

// FindRunningUnityProcessDefinitively is FindRunningUnityProcess for callers that conclude from a nil
// result that no Editor is running for the project: it returns nil only when no running Editor can be
// the project's, and ErrUnidentifiedUnityEditor when an Editor whose project is unknown may be.
func FindRunningUnityProcessDefinitively(ctx context.Context, projectRoot string) (*UnityProcess, error) {
	return refuseForeignBatchEditor(FindAnyRunningUnityProcessDefinitively(ctx, projectRoot))
}

func selectProjectProcessDefinitively(processes []UnityProcess, projectRoot string) (*UnityProcess, error) {
	process, unidentifiedRunning, err := selectProjectProcess(processes, projectRoot)
	if err == nil && process == nil && unidentifiedRunning {
		return nil, ErrUnidentifiedUnityEditor
	}
	return process, err
}

// selectProjectProcess picks projectRoot's Editor from the listed Editors, and reports whether an Editor
// whose project is unknown was listed. An Editor uloop may stop wins over a batch Editor another tool started: a batch
// run that finds the project already open exits on its own, and must not hide the Editor that has it open.
// A batch Editor of another tool whose project is unknown is not reported as such: the lockfile settles whether it is the
// project's.
func selectProjectProcess(processes []UnityProcess, projectRoot string) (*UnityProcess, bool, error) {
	if _, err := normalizeComparablePath(projectRoot); err != nil {
		return nil, false, err
	}

	unidentifiedRunning := false
	var foreignBatchEditor, unidentifiedForeignBatchEditor *UnityProcess
	for _, candidate := range processes {
		process := candidate
		if !namesItsProject(process) {
			if !process.ForeignBatch {
				unidentifiedRunning = true
			} else if unidentifiedForeignBatchEditor == nil {
				unidentifiedForeignBatchEditor = &process
			}
			continue
		}
		if !isProjectPath(process.projectPath, projectRoot) {
			continue
		}
		if !process.ForeignBatch {
			return &process, unidentifiedRunning, nil
		}
		if foreignBatchEditor == nil {
			foreignBatchEditor = &process
		}
	}
	if foreignBatchEditor != nil || unidentifiedForeignBatchEditor == nil {
		return foreignBatchEditor, unidentifiedRunning, nil
	}
	projectOpen, err := isProjectOpen(projectRoot)
	if err != nil || !projectOpen {
		return nil, unidentifiedRunning, err
	}
	return unidentifiedForeignBatchEditor, unidentifiedRunning, nil
}

// namesItsProject reports whether the Editor's command line says which project it has open. An empty path does not:
// filepath.Abs resolves it to the working directory, so it would match a project the command runs from.
// Why a relative path of a foreign batch Editor counts as unknown too: a build script often passes "-projectPath .",
// which is relative to the script's directory. Read from this command's directory it would name another project, and
// launch would refuse to open that one.
func namesItsProject(process UnityProcess) bool {
	if process.projectPath == "" {
		return false
	}
	return !process.ForeignBatch || filepath.IsAbs(process.projectPath)
}

// isProjectPath reports whether path, as an Editor's command line or log records it, names the project at
// projectRoot.
func isProjectPath(path string, projectRoot string) bool {
	normalizedPath, err := normalizeComparablePath(path)
	if err != nil {
		return false
	}
	normalizedRoot, err := normalizeComparablePath(projectRoot)
	if err != nil {
		return false
	}
	return normalizedPath == normalizedRoot || isSameDirectory(path, projectRoot)
}

// isSameDirectory reports whether both paths name one existing directory. Why on top of the string
// comparison: a command's project root has its symlinks evaluated, while an Editor's command line keeps
// the path it was started with, and a case-insensitive file system accepts either spelling.
func isSameDirectory(first string, second string) bool {
	firstInfo, err := os.Stat(first)
	if err != nil {
		return false
	}
	secondInfo, err := os.Stat(second)
	if err != nil {
		return false
	}
	return os.SameFile(firstInfo, secondInfo)
}

func listUnityProcessesAndForkedCopies(ctx context.Context) ([]UnityProcess, error) {
	switch runtime.GOOS {
	case "darwin":
		return listUnityProcessesMac(ctx)
	case "windows":
		return listUnityProcessesWindows(ctx)
	case "linux":
		return listUnityProcessesLinux(ctx)
	default:
		return []UnityProcess{}, nil
	}
}

func listUnityProcessesWindows(ctx context.Context) ([]UnityProcess, error) {
	output, err := runProcessListCommandWithin(
		ctx,
		ProcessListCommandTimeout,
		windowsPowerShellCommand,
		"-NoProfile",
		"-Command",
		windowsUnityProcessListScript(),
	)
	if err != nil {
		return nil, err
	}
	return parseWindowsUnityProcesses(string(output)), nil
}

// runProcessListCommandWithin takes the timeout as a parameter so a test can reach the
// timeout path without waiting for ProcessListCommandTimeout.
// why the timeout is spelled out: the kill leaves Windows reporting only exit status 1,
// so a PowerShell or WMI that is slow to start and a failing script look the same. It is
// claimed only while ctx is alive: a caller whose own deadline or cancellation came
// first reports that itself, and this limit was not what stopped the command.
func runProcessListCommandWithin(ctx context.Context, timeout time.Duration, name string, args ...string) ([]byte, error) {
	commandContext, cancel := withCommandTimeout(ctx, timeout)
	defer cancel()
	output, err := exec.CommandContext(commandContext, name, args...).Output()
	if err == nil {
		return output, nil
	}
	if ctx.Err() == nil && errors.Is(commandContext.Err(), context.DeadlineExceeded) {
		return nil, fmt.Errorf(
			"listing Unity processes on Windows timed out after %s; PowerShell or WMI did not respond, retry the command: %w",
			timeout,
			err,
		)
	}
	return nil, fmt.Errorf("failed to retrieve Unity process list on Windows: %w", commandErrorWithStderr(err, exitErrorStderr(err)))
}

// windowsUnityProcessListScript builds the PowerShell script that lists Unity
// processes as "pid|base64(UTF-8 command line)" lines.
// why: Windows PowerShell 5.1 encodes redirected stdout with the OEM code page
// (e.g. CP932 on Japanese Windows), so non-ASCII project paths in the command
// line get corrupted when Go reads the output as UTF-8. Base64 over UTF-8
// bytes keeps the stream ASCII-only regardless of the console code page.
// Why a process with a null command line is still written (as "pid|"): an
// unelevated shell reads an elevated Editor's command line as null, and
// dropping it would conclude that no Editor runs even when it is the project's.
func windowsUnityProcessListScript() string {
	scriptLines := []string{
		"$ErrorActionPreference = 'Stop'",
		"$processes = Get-CimInstance Win32_Process -Filter \"Name = 'Unity.exe'\"",
		"foreach ($process in $processes) {",
		"  $commandLine = ''",
		"  if ($null -ne $process.CommandLine) {",
		"    $commandLine = $process.CommandLine -replace \"`r\", ' ' -replace \"`n\", ' '",
		"  }",
		"  $encodedCommandLine = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($commandLine))",
		"  Write-Output (\"{0}|{1}\" -f $process.ProcessId, $encodedCommandLine)",
		"}",
	}
	return strings.Join(scriptLines, "\n")
}

// matchMacUnityProcess checks a single process's argv against the Unity Editor and project path rules.
// It reads the arguments rather than their joined text, which loses where a path ends: a path containing
// " -batchmode" would read as that flag. Only argv[0] counts as the executable, because a shell whose -c string
// names the Editor is not one, and listing it as an Editor of unknown project hides whether the real one is gone.
func matchMacUnityProcess(pid int, args []string) (UnityProcess, bool) {
	if len(args) == 0 || !macUnityExecutablePattern.MatchString(args[0]) || hasImportWorkerArg(args) {
		return UnityProcess{}, false
	}
	return editorProcessFromArgs(pid, args), true
}

// parseMacProcArgs2 decodes the kern.procargs2 sysctl buffer layout: a leading int32
// argc, followed by the exec path (NUL terminated), NUL padding, then argc consecutive
// NUL-terminated argv strings. Darwin's supported architectures (amd64, arm64) are both
// little-endian, so argc is read with binary.LittleEndian. This parser has no
// darwin-specific dependency, only the sysctl call that supplies its input does, so it
// stays in the shared, cross-platform-buildable file for CI coverage.
func parseMacProcArgs2(buf []byte) ([]string, error) {
	if len(buf) < 4 {
		return nil, fmt.Errorf("procargs2 buffer too short: %d bytes", len(buf))
	}

	argc := int(binary.LittleEndian.Uint32(buf[:4]))
	rest := buf[4:]

	execPathEnd := bytes.IndexByte(rest, 0)
	if execPathEnd < 0 {
		return nil, fmt.Errorf("procargs2 missing exec path terminator")
	}
	rest = rest[execPathEnd:]
	for len(rest) > 0 && rest[0] == 0 {
		rest = rest[1:]
	}

	args := make([]string, 0, argc)
	for len(rest) > 0 && len(args) < argc {
		argEnd := bytes.IndexByte(rest, 0)
		if argEnd < 0 {
			break
		}
		args = append(args, string(rest[:argEnd]))
		rest = rest[argEnd+1:]
	}
	return args, nil
}

// parseLinuxProcCmdline splits a /proc/<pid>/cmdline buffer into argv. The kernel
// stores argv as NUL-terminated strings, so splitting on NUL keeps argument
// boundaries (and spaces inside arguments) exactly as the process received them.
// Like parseMacProcArgs2, it has no Linux-specific dependency, so it stays in the
// shared file and runs in every OS's CI.
func parseLinuxProcCmdline(buf []byte) []string {
	trimmed := bytes.TrimRight(buf, "\x00")
	if len(trimmed) == 0 {
		return []string{}
	}
	return strings.Split(string(trimmed), "\x00")
}

// matchLinuxUnityProcess decides from a raw argv slice whether a process is an
// interactive Unity Editor and, if so, which project it opened. Unlike the macOS
// matcher it does not join argv and match substrings or regexes over it: argv
// boundaries are preserved in /proc, so a project path containing spaces is read
// without guessing where it ends. path.Base (not filepath.Base) keeps the result
// identical when the tests run on Windows, since Linux paths always use '/'.
func matchLinuxUnityProcess(pid int, args []string) (UnityProcess, bool) {
	if len(args) == 0 {
		return UnityProcess{}, false
	}
	if !isLinuxUnityEditorExecutable(path.Base(args[0])) {
		return UnityProcess{}, false
	}
	if hasImportWorkerArg(args) {
		return UnityProcess{}, false
	}
	return editorProcessFromArgs(pid, args), true
}

// isLinuxUnityEditorExecutable reports whether argv[0]'s basename is a Unity Editor
// binary. Unity Hub launches the Editor through a hardlink named
// unityhub-unity-editor-<version> that sits beside Editor/Unity, so the basename
// is not always "Unity".
func isLinuxUnityEditorExecutable(executableName string) bool {
	if executableName == "Unity" {
		return true
	}
	return strings.HasPrefix(executableName, "unityhub-unity-editor-")
}

// editorProcessFromArgs describes the Editor whose argv is args. It compares whole arguments rather than substrings of
// the joined command, so a project or log path that merely contains a flag's text does not read as that flag.
func editorProcessFromArgs(pid int, args []string) UnityProcess {
	batch := hasBatchModeArg(args)
	return UnityProcess{
		Pid:          pid,
		Batch:        batch,
		ForeignBatch: batch && !hasArgEqualFold(args, LaunchMarkerArg),
		NoGraphics:   hasArgEqualFold(args, noGraphicsArg),
		LogFile:      logFileFromArgs(args),
		projectPath:  projectPathFromArgs(args),
	}
}

// LaunchMarkerArg is the argument uloop launch appends to every Editor it starts, so that an Editor
// started by uloop can be told apart from one started by Unity Hub or by hand. The dispatcher uses
// this constant for its launch command line, so the two cannot drift apart.
const LaunchMarkerArg = "-launchedByUloop"

// noGraphicsArg is Unity's switch for starting an Editor without a graphics device.
const noGraphicsArg = "-nographics"

// hasBatchModeArg reports whether argv carries Unity's -batchmode flag, matched case-insensitively.
func hasBatchModeArg(args []string) bool {
	return hasArgEqualFold(args, "-batchmode")
}

// hasImportWorkerArg reports whether argv names an asset import worker with -name, which is never an Editor. It reads the
// name only from -name: leaving out a running Editor whose path contains the word makes launch delete its lockfile and
// Temp and open a second one.
func hasImportWorkerArg(args []string) bool {
	for index, arg := range args {
		if !strings.EqualFold(arg, "-name") || index+1 >= len(args) {
			continue
		}
		if strings.HasPrefix(strings.ToLower(args[index+1]), "assetimportworker") {
			return true
		}
	}
	return false
}

// hasArgEqualFold reports whether one whole argument equals want, ignoring case.
func hasArgEqualFold(args []string, want string) bool {
	for _, arg := range args {
		if strings.EqualFold(arg, want) {
			return true
		}
	}
	return false
}

// projectPathFromArgs returns the value of Unity's -projectPath or -createProject flag, accepting
// both the "-projectPath <path>" and "-projectPath=<path>" forms case-insensitively.
// Why -createProject too: the Editor that creates a project opens it in the same session, and that
// session's command line may name the project only through -createProject.
func projectPathFromArgs(args []string) string {
	for index, arg := range args {
		lowerArg := strings.ToLower(arg)
		for _, flag := range []string{"-projectpath", "-createproject"} {
			if lowerArg == flag {
				if index+1 >= len(args) {
					return ""
				}
				return args[index+1]
			}
			if strings.HasPrefix(lowerArg, flag+"=") {
				return arg[len(flag+"="):]
			}
		}
	}
	return ""
}

// logFileFromArgs returns the value of Unity's -logFile flag in either form, case-insensitively, or an
// empty string when there is none or it is "-" (stdout), since then no file holds the log.
func logFileFromArgs(args []string) string {
	const flag = "-logfile"
	value := ""
	for index, arg := range args {
		lowerArg := strings.ToLower(arg)
		if lowerArg == flag && index+1 < len(args) {
			value = args[index+1]
			break
		}
		if strings.HasPrefix(lowerArg, flag+"=") {
			value = arg[len(flag+"="):]
			break
		}
	}
	if value == "-" {
		return ""
	}
	return value
}

func parseWindowsUnityProcesses(output string) []UnityProcess {
	processes := []UnityProcess{}
	for _, line := range strings.Split(output, "\n") {
		trimmed := strings.TrimSpace(line)
		if trimmed == "" {
			continue
		}

		delimiterIndex := strings.Index(trimmed, "|")
		if delimiterIndex < 0 {
			continue
		}

		pid, err := strconv.Atoi(strings.TrimSpace(trimmed[:delimiterIndex]))
		if err != nil {
			continue
		}

		decodedCommand, err := base64.StdEncoding.DecodeString(strings.TrimSpace(trimmed[delimiterIndex+1:]))
		if err != nil {
			continue
		}

		command := strings.TrimSpace(string(decodedCommand))
		// Why an unreadable command line is listed: an unelevated shell reads an elevated Editor's command
		// line as null (measured on Windows), and dropping it would conclude no Editor runs even when it is
		// the project's. Without the command line an Editor, a batchmode run, and an import worker look the
		// same, so each counts as an Editor whose project is unknown, the less harmful side.
		if command == "" {
			processes = append(processes, UnityProcess{Pid: pid})
			continue
		}
		args := splitWindowsCommandLine(command)
		if isUnityHubCommandLineTool(args) || hasImportWorkerArg(args) || !windowsUnityExecutablePattern.MatchString(command) {
			continue
		}
		processes = append(processes, editorProcessFromArgs(pid, args))
	}
	return processes
}

func normalizeComparablePath(path string) (string, error) {
	absolutePath, err := filepath.Abs(path)
	if err != nil {
		return "", err
	}
	normalizedPath := filepath.ToSlash(filepath.Clean(absolutePath))
	if runtime.GOOS == "windows" {
		return strings.ToLower(normalizedPath), nil
	}
	return normalizedPath, nil
}
