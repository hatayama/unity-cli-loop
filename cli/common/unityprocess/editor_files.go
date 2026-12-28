package unityprocess

import (
	"errors"
	"io"
	"os"
	"path/filepath"
	"runtime"
	"strings"
)

const (
	// TempDirectoryName is the project directory Unity keeps its per-session files in.
	TempDirectoryName = "Temp"
	// LockfileName is the file Unity holds while it has the project open and removes on a normal
	// shutdown.
	LockfileName = "UnityLockfile"
)

// LockfilePath returns where Unity keeps the lockfile for the project at projectRoot.
func LockfilePath(projectRoot string) string {
	return filepath.Join(projectRoot, TempDirectoryName, LockfileName)
}

// DefaultEditorLogPath returns where Unity writes its Editor log when it was not started with -logFile,
// or an empty string when the platform's base directory cannot be resolved.
func DefaultEditorLogPath() string {
	homeDir, err := os.UserHomeDir()
	if err != nil {
		homeDir = ""
	}
	return editorLogPathFor(runtime.GOOS, homeDir, os.Getenv("LOCALAPPDATA"))
}

const (
	editorLogName         = "Editor.log"
	previousEditorLogName = "Editor-prev.log"
	// editorLogProjectPathMarker starts the line an Editor writes near the top of its log once it has
	// opened a project.
	editorLogProjectPathMarker = "Successfully changed project path to: "
	// editorLogHeadBytes bounds how much of a log is read to find its project. The marker line follows the
	// command line arguments within the first few kilobytes, and a log can grow to many megabytes.
	editorLogHeadBytes = 64 * 1024
)

// EditorLogPathFor returns the log of the Editor that has the project at projectRoot open, or that ended without
// removing its lockfile, or an empty string when no log is known to be that Editor's. It does not know -logFile.
func EditorLogPathFor(projectRoot string) string {
	startedAt, ok := SessionStartedAt(projectRoot)
	if !ok {
		return projectEditorLogPath(DefaultEditorLogPath(), projectRoot)
	}
	return EditorLogPathSince(projectRoot, startedAt)
}

// projectEditorLogPath returns the log at the default location, or the one renamed from there, that names the project.
// Why either log can miss: every Editor start renames Editor.log to Editor-prev.log, so the log moves once
// any other Editor starts and is gone after a second start, and -logFile writes it elsewhere.
func projectEditorLogPath(editorLogPath string, projectRoot string) string {
	if editorLogPath == "" {
		return ""
	}
	for _, candidate := range []string{editorLogPath, previousEditorLogPath(editorLogPath)} {
		if editorLogOwnerOf(candidate, projectRoot) == editorLogOfProject {
			return candidate
		}
	}
	return ""
}

// previousEditorLogPath returns where the log at editorLogPath goes when the next Editor starts.
func previousEditorLogPath(editorLogPath string) string {
	return filepath.Join(filepath.Dir(editorLogPath), previousEditorLogName)
}

// editorLogHead returns the beginning of the log, where Unity writes the Editor's command line and its project, or an
// empty string when it cannot be read.
func editorLogHead(file io.ReaderAt) string {
	head := make([]byte, editorLogHeadBytes)
	readBytes, err := file.ReadAt(head, 0)
	if err != nil && !errors.Is(err, io.EOF) {
		return ""
	}
	return string(head[:readBytes])
}

// loggedEditorProjectPath returns the project path a log head records, or an empty string when it records
// none.
func loggedEditorProjectPath(head string) string {
	markerIndex := strings.Index(head, editorLogProjectPathMarker)
	if markerIndex < 0 {
		return ""
	}
	line := head[markerIndex+len(editorLogProjectPathMarker):]
	if lineEnd := strings.IndexByte(line, '\n'); lineEnd >= 0 {
		line = line[:lineEnd]
	}
	// Why TrimSpace: a log written on Windows ends the line with "\r\n".
	return strings.TrimSpace(line)
}

// editorLogPathFor takes the platform and its base directories as parameters so every platform's
// layout can be checked on any host.
func editorLogPathFor(goos string, homeDir string, localAppData string) string {
	switch goos {
	case "darwin":
		return joinUnderBase(homeDir, "Library", "Logs", "Unity", editorLogName)
	case "windows":
		return joinUnderBase(localAppData, "Unity", "Editor", editorLogName)
	case "linux":
		return joinUnderBase(homeDir, ".config", "unity3d", editorLogName)
	default:
		return ""
	}
}

// Why refuse an empty base: filepath.Join would turn it into a path relative to the working directory,
// which points at a file that does not exist.
func joinUnderBase(base string, elements ...string) string {
	if base == "" {
		return ""
	}
	return filepath.Join(append([]string{base}, elements...)...)
}
