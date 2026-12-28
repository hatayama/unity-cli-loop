package dispatcher

import (
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// withEndedEditorLog names the log of editor, which ended while launch waited for it, in ended and shows how that log
// ends. Without a log that is certainly editor's, ended names none.
// Why the path ended came with is dropped: the wait finds a log only by the project it names, which can be the one an
// earlier session left, and it does not know --log-file.
func withEndedEditorLog(
	ended clierrors.UnityNotRunningError, projectRoot string, editor launchWatchedEditor,
) clierrors.UnityNotRunningError {
	ended.EditorLogPath = ""
	path := launchEditorLogPath(projectRoot, editor)
	lines, ok := unityprocess.ReadEditorLogEnd(path, editor.startedAt)
	if !ok {
		return ended
	}
	ended.EditorLogPath = path
	ended.EditorLogLastLines = lines
	return ended
}

// runningEditorStartedAt returns when the Editor that launch found running for projectRoot started, as its lockfile
// tells, or now when it has not taken the lockfile yet.
func runningEditorStartedAt(projectRoot string, now time.Time) time.Time {
	if startedAt, ok := unityprocess.SessionStartedAt(projectRoot); ok {
		return startedAt
	}
	return now
}
