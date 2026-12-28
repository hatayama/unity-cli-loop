package unityprocess

import (
	"os"
	"path/filepath"
	"time"
)

// SessionStartedAt returns when an Editor last took the lockfile of the project at projectRoot, and false when there is
// no lockfile. A log last written before that is left from an earlier session.
func SessionStartedAt(projectRoot string) (time.Time, bool) {
	lockfile, err := os.Stat(LockfilePath(projectRoot))
	if err != nil {
		return time.Time{}, false
	}
	return lockfile.ModTime(), true
}

// EditorLogPathSince is EditorLogPathFor for the Editor that has had the project open since startedAt, which may have
// ended and removed its lockfile by now.
func EditorLogPathSince(projectRoot string, startedAt time.Time) string {
	if path := editorLogInProjectSince(projectRoot, startedAt); path != "" {
		return path
	}
	return projectEditorLogPath(DefaultEditorLogPath(), projectRoot)
}

// StartedEditorLogPath returns the log of the Editor that was started for the project at projectRoot at startedAt
// without -logFile, or an empty string when uloop cannot tell which log is that Editor's.
// Why EditorLogPathSince is not enough: an Editor can end before its log names its project, and then the log of an
// earlier session of the project would be taken for it.
func StartedEditorLogPath(projectRoot string, startedAt time.Time) string {
	return startedEditorLogPath(DefaultEditorLogPath(), projectRoot, startedAt)
}

func startedEditorLogPath(sharedLogPath string, projectRoot string, startedAt time.Time) string {
	if path := editorLogInProjectSince(projectRoot, startedAt); path != "" {
		return path
	}
	if sharedLogPath == "" {
		return ""
	}
	previousLogPath := previousEditorLogPath(sharedLogPath)
	current := editorLogOwnerSince(sharedLogPath, projectRoot, startedAt)
	previous := editorLogOwnerSince(previousLogPath, projectRoot, startedAt)
	switch {
	case current == editorLogOfProject:
		return sharedLogPath
	case current == editorLogOfOtherProject && previous == editorLogOfProject:
		return previousLogPath
	case current != editorLogWithoutProject:
		return ""
	case previous == noEditorLog, previous == editorLogOfOtherProject && isLogOfEarlierEditor(previousLogPath, startedAt):
		return sharedLogPath
	default:
		// Two logs can be the Editor's, or none.
		return ""
	}
}

// isLogOfEarlierEditor reports whether the log at logPath is that of an Editor that had its project open before startedAt
// and still has. The Editor started then has moved that log, so the next one is its own.
// Why the lockfile tells: a log that names another project can also be of an Editor that started later.
func isLogOfEarlierEditor(logPath string, startedAt time.Time) bool {
	projectPath, err := loggedProjectPath(logPath)
	if err != nil || projectPath == "" {
		return false
	}
	openedAt, ok := SessionStartedAt(projectPath)
	return ok && openedAt.Before(startedAt)
}

// editorLogInProjectSince returns the log inside the project, where Unity 6000.5 and newer go on writing once the project
// is open, or an empty string when it was not written since startedAt.
// Why its age counts and not only its presence: an older Unity version, -logFile and the setting for one global log all
// write elsewhere and leave the file of an earlier session in place.
func editorLogInProjectSince(projectRoot string, startedAt time.Time) string {
	path := filepath.Join(projectRoot, "Logs", editorLogName)
	info, err := os.Stat(path)
	if err != nil || info.ModTime().Before(startedAt) {
		return ""
	}
	return path
}

// editorLogOwner is what a log says about whose it is.
type editorLogOwner int

const (
	noEditorLog editorLogOwner = iota
	// editorLogWithoutProject is a log of an Editor that has not opened a project, or ended before it did.
	editorLogWithoutProject
	editorLogOfProject
	editorLogOfOtherProject
)

// editorLogOwnerSince is editorLogOwnerOf for a log written at or after startedAt. An older one counts as no log.
func editorLogOwnerSince(logPath string, projectRoot string, startedAt time.Time) editorLogOwner {
	info, err := os.Stat(logPath)
	if err != nil || info.ModTime().Before(startedAt) {
		return noEditorLog
	}
	return editorLogOwnerOf(logPath, projectRoot)
}

func editorLogOwnerOf(logPath string, projectRoot string) editorLogOwner {
	projectPath, err := loggedProjectPath(logPath)
	switch {
	case err != nil:
		return noEditorLog
	case projectPath == "":
		return editorLogWithoutProject
	case isProjectPath(projectPath, projectRoot):
		return editorLogOfProject
	default:
		return editorLogOfOtherProject
	}
}

// loggedProjectPath returns the project path the log at logPath records, or an empty string when it records none.
func loggedProjectPath(logPath string) (string, error) {
	file, err := os.Open(logPath)
	if err != nil {
		return "", err
	}
	defer func() { _ = file.Close() }()
	return loggedEditorProjectPath(editorLogHead(file)), nil
}
