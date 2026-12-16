package projectrunner

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"runtime"
	"slices"
	"strconv"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

const editorStatusBridgeCommandName = "get-editor-status"

// The same threshold the busy guidance uses to call the Editor main thread stalled, so status
// and a BUSY error agree on it.
const editorStatusMainThreadStallThresholdSeconds = 5.0

const (
	statusStateBlockedByDialog   = "BlockedByDialog"
	statusStateReady             = "Ready"
	statusStateBusy              = "Busy"
	statusStateStarting          = "Starting"
	statusStateMainThreadBlocked = "MainThreadBlocked"
	statusStateCompiling         = "Compiling"
	statusStateImportingAssets   = "ImportingAssets"
	statusStateNotResponding     = "NotResponding"
	statusStateServerUnavailable = "ServerUnavailable"
	statusStateNotRunning        = "NotRunning"
	statusStateUnreachable       = "Unreachable"
)

// Dependencies that tests replace. A struct instead of package variables, so tests that run in
// parallel cannot see each other's fakes.
type statusCommandDeps struct {
	// The operating system status runs on, a runtime.GOOS value; it decides when status looks at
	// Unity's windows.
	goos         string
	probeTimeout time.Duration
	// How long to wait before asking again when the first answer reads as a blocked main thread.
	reprobeDelay          time.Duration
	isUnityProcessRunning func(ctx context.Context, projectRoot string) (bool, error)
	// Looks for modal dialogs in Unity's windows. editorProcessID is the process ID the Editor
	// reported, or zero when it did not, in which case the look finds the process itself.
	inspectDialogs func(ctx context.Context, projectRoot string, editorProcessID int) ([]statusDialog, error)
	// The hint added to NextActions when that look fails; it differs by operating system.
	dialogCheckNextAction string
	// Whether uloop press-dialog-button can press a button on this operating system.
	canAnswerDialogs bool
	// returnUnreachableAsError hands a failed round trip back as its error instead of reading the
	// process list and Unity's windows to describe it. The check before a command is sent sets it.
	returnUnreachableAsError bool
	// How long the main thread must be still while a command runs before status looks at Unity's
	// windows for a dialog behind it.
	busyDialogLookStallSeconds float64
}

func defaultStatusCommandDeps() statusCommandDeps {
	inspector := defaultDialogInspector()
	return statusCommandDeps{
		goos:         runtime.GOOS,
		probeTimeout: 5 * time.Second,
		reprobeDelay: 1 * time.Second,
		isUnityProcessRunning: func(ctx context.Context, projectRoot string) (bool, error) {
			process, err := unityProcessLookup(ctx, projectRoot)
			return process != nil, err
		},
		inspectDialogs:             inspector.InspectEditor,
		dialogCheckNextAction:      dialogCheckFailedNextActionFor(runtime.GOOS),
		canAnswerDialogs:           inspector.CanPress(),
		busyDialogLookStallSeconds: editorStatusMainThreadStallThresholdSeconds,
	}
}

// editorStatusResponse is the get-editor-status answer. The tags are the Editor's PascalCase
// property names.
type editorStatusResponse struct {
	IsBusy                         bool    `json:"IsBusy"`
	RunningToolName                string  `json:"RunningToolName"`
	RunningToolElapsedSeconds      *int    `json:"RunningToolElapsedSeconds"`
	RunningToolPhase               string  `json:"RunningToolPhase"`
	HasEditorState                 bool    `json:"HasEditorState"`
	IsPlaying                      bool    `json:"IsPlaying"`
	IsPaused                       bool    `json:"IsPaused"`
	IsCompiling                    bool    `json:"IsCompiling"`
	IsCompileHeldUntilPlayModeEnds bool    `json:"IsCompileHeldUntilPlayModeEnds"`
	IsUpdating                     bool    `json:"IsUpdating"`
	SecondsSinceLastMainThreadTick float64 `json:"SecondsSinceLastMainThreadTick"`
	// Only Unity 6000.7 and later report dialogs; a package that predates the field leaves it nil.
	OpenDialogs []statusDialog `json:"OpenDialogs"`
	// The Editor's own process ID; a package that predates the field leaves it zero.
	ProcessId int `json:"ProcessId"`
}

// statusReport is what uloop status prints. Fields that do not apply to the state are left out.
type statusReport struct {
	State                          string         `json:"State"`
	Ready                          bool           `json:"Ready"`
	Message                        string         `json:"Message"`
	UnityProcessRunning            *bool          `json:"UnityProcessRunning,omitempty"`
	ConnectionError                string         `json:"ConnectionError,omitempty"`
	RunningToolName                string         `json:"RunningToolName,omitempty"`
	RunningToolElapsedSeconds      *int           `json:"RunningToolElapsedSeconds,omitempty"`
	RunningToolPhase               string         `json:"RunningToolPhase,omitempty"`
	IsPlaying                      *bool          `json:"IsPlaying,omitempty"`
	IsPaused                       *bool          `json:"IsPaused,omitempty"`
	IsCompiling                    *bool          `json:"IsCompiling,omitempty"`
	IsCompileHeldUntilPlayModeEnds *bool          `json:"IsCompileHeldUntilPlayModeEnds,omitempty"`
	IsUpdating                     *bool          `json:"IsUpdating,omitempty"`
	SecondsSinceLastMainThreadTick *float64       `json:"SecondsSinceLastMainThreadTick,omitempty"`
	Dialogs                        []statusDialog `json:"Dialogs,omitempty"`
	DialogCheckError               string         `json:"DialogCheckError,omitempty"`
	NextActions                    []string       `json:"NextActions"`
}

func runStatusCommand(
	ctx context.Context,
	connection unityipc.Connection,
	args []string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	return runStatusCommandWithDeps(ctx, connection, args, stdout, stderr, defaultStatusCommandDeps())
}

// runStatusCommandWithDeps prints the Editor's state as JSON and exits 0 only for Ready. It never
// retries the connection, focuses Unity, or takes the execution slot, so it is safe to poll.
func runStatusCommandWithDeps(
	ctx context.Context,
	connection unityipc.Connection,
	args []string,
	stdout io.Writer,
	stderr io.Writer,
	deps statusCommandDeps,
) int {
	errorContext := clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: clicore.StatusCommandName}
	if len(args) > 0 {
		clierrors.WriteClassifiedError(stderr, &clierrors.ArgumentError{
			Message:     "status takes no options: " + args[0],
			Option:      args[0],
			NextActions: []string{"Run `uloop status` with no options other than --project-path."},
		}, errorContext)
		return 1
	}

	report, err := probeEditorStatus(ctx, connection, deps)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, errorContext)
		return 1
	}
	report = withDialogAnswerGuidance(report, deps.canAnswerDialogs)
	payload, err := json.Marshal(report)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, errorContext)
		return 1
	}
	clicore.WriteJSON(stdout, payload)
	if report.Ready {
		return 0
	}
	return 1
}

// probeEditorStatus asks the Editor once, and asks once more when the first answer reads as a
// blocked main thread or as a main thread that has been still for a short while. A main thread
// that stayed still across both answers then gets a look at Unity's windows for a dialog. On
// Windows an answer that would let the reader send a command gets that look at once instead, once
// the main thread has been still for a brief moment.
func probeEditorStatus(
	ctx context.Context,
	connection unityipc.Connection,
	deps statusCommandDeps,
) (statusReport, error) {
	response, report, err := readEditorStatus(ctx, connection, deps)
	if response == nil {
		return report, err
	}
	return probeEditorStatusFromResponse(ctx, connection, *response, deps)
}

// probeEditorStatusFromResponse finishes probeEditorStatus from its first answer: it asks again or
// looks at Unity's windows when that answer leaves room for a dialog.
func probeEditorStatusFromResponse(
	ctx context.Context,
	connection unityipc.Connection,
	response editorStatusResponse,
	deps statusCommandDeps,
) (statusReport, error) {
	state := classifyEditorState(response)
	// Why no second question here: the look itself tells whether a dialog holds the main thread.
	if looksAfterBriefStall(deps.goos) && needsQuickDialogInspection(state, response) {
		return reportAfterQuietDialogLook(ctx, connection.ProjectRoot, response, deps)
	}
	if needsEarlyDialogInspection(state, response) {
		return probeAfterShortStall(ctx, connection, response, deps)
	}
	if state == statusStateMainThreadBlocked {
		second, report, err := reprobeEditorStatus(ctx, connection, deps)
		if second == nil {
			return report, err
		}
		response = *second
	}
	return withDialogInspection(ctx, connection.ProjectRoot, response, reportFromEditorResponse(response), deps), nil
}

// reprobeEditorStatus waits reprobeDelay and reads the Editor's status again.
// Why wait: the first probe woke the Editor loop (SignalTick). A loop that was only sleeping runs
// within the delay, so the second reading tells sleeping from blocked.
func reprobeEditorStatus(
	ctx context.Context,
	connection unityipc.Connection,
	deps statusCommandDeps,
) (*editorStatusResponse, statusReport, error) {
	select {
	case <-ctx.Done():
		return nil, statusReport{}, ctx.Err()
	case <-time.After(deps.reprobeDelay):
	}
	return readEditorStatus(ctx, connection, deps)
}

// readEditorStatus makes one get-editor-status round trip with its own timeout. A nil response
// means the answer did not arrive or could not be read; report and err then hold what status
// prints instead.
func readEditorStatus(
	ctx context.Context,
	connection unityipc.Connection,
	deps statusCommandDeps,
) (*editorStatusResponse, statusReport, error) {
	probeCtx, cancel := context.WithTimeout(ctx, deps.probeTimeout)
	defer cancel()

	raw, err := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(
		probeCtx,
		editorStatusBridgeCommandName,
		map[string]any{},
	)
	if err != nil {
		if deps.returnUnreachableAsError {
			return nil, statusReport{}, err
		}
		// The process lookup gets the caller's ctx because probeCtx may already have run out.
		report, reportErr := reportFromProbeError(ctx, connection.ProjectRoot, err, deps)
		return nil, report, reportErr
	}

	// Why not through reportFromProbeError: its disconnect check also matches message text, so an
	// unreadable answer could be mistaken for a dropped connection.
	response, err := decodeEditorStatusResponse(raw)
	if err != nil {
		return nil, statusReport{}, fmt.Errorf("unexpected %s response: %w", editorStatusBridgeCommandName, err)
	}
	// The Busy message reads the elapsed seconds, and the Editor always sends them while a
	// command holds the slot, so an answer without them is not one status can describe.
	if response.IsBusy && response.RunningToolElapsedSeconds == nil {
		return nil, statusReport{}, fmt.Errorf(
			"unexpected %s response: busy without RunningToolElapsedSeconds",
			editorStatusBridgeCommandName)
	}
	return &response, statusReport{}, nil
}

// reportFromProbeError turns a failed round trip into a state, or returns the error when the
// failure says nothing about whether Unity can take a command.
func reportFromProbeError(
	ctx context.Context,
	projectRoot string,
	err error,
	deps statusCommandDeps,
) (statusReport, error) {
	// Why first: a sandbox denial also arrives as a ConnectionAttemptError, and reporting it as
	// NotRunning would tell a sandboxed agent that Unity is closed.
	if clierrors.IsPermanentConnectError(err) {
		return statusReport{}, err
	}
	// Why before the disconnect check: that check also matches message text such as "EOF", which
	// an Editor error message can contain.
	var rpcErr *unityipc.RPCError
	if errors.As(err, &rpcErr) {
		return statusReport{}, err
	}
	var connectionErr *unityipc.ConnectionAttemptError
	if errors.As(err, &connectionErr) || clierrors.IsTransportDisconnectError(err) {
		return reportFromUnreachableServer(ctx, projectRoot, err, deps), nil
	}
	// Covers both the deadline before "accepted" (os.ErrDeadlineExceeded) and after it
	// (context.DeadlineExceeded), since both report Timeout().
	if clierrors.IsFinalResponseTimeoutError(err) {
		report := newStatusReport(statusStateNotResponding, fmt.Sprintf(
			"Connected to Unity, but it did not answer within %ss.",
			strconv.FormatFloat(deps.probeTimeout.Seconds(), 'f', -1, 64)))
		report.ConnectionError = err.Error()
		return report, nil
	}
	return statusReport{}, err
}

// reportFromUnreachableServer reports a server that refused or dropped the connection. Whether
// this project's Unity process runs decides between a server that is coming back and a closed
// Editor; the connection error is shown as is because every refusal reaches here alike.
func reportFromUnreachableServer(
	ctx context.Context,
	projectRoot string,
	probeErr error,
	deps statusCommandDeps,
) statusReport {
	var report statusReport
	running, lookupErr := deps.isUnityProcessRunning(ctx, projectRoot)
	switch {
	case errors.Is(lookupErr, unityprocess.ErrUnidentifiedUnityEditor):
		report = newStatusReport(statusStateUnreachable,
			"The uloop server is not accepting connections, and a running Unity Editor's command line "+
				"does not name its project, so uloop cannot tell whether Unity is running for this project.")
	case lookupErr != nil:
		report = newStatusReport(statusStateUnreachable, fmt.Sprintf(
			"The uloop server is not accepting connections, and the Unity process list could not be read: %s.",
			lookupErr.Error()))
	case running:
		report = newStatusReport(statusStateServerUnavailable,
			"Unity is running for this project, but its uloop server is not accepting connections. "+
				"Unity is starting, reloading scripts, or was started in Safe Mode because of compile errors "+
				"(uloop cannot run in Safe Mode).")
		report.UnityProcessRunning = &running
		report = withDialogInspectionBeforeServer(ctx, projectRoot, report, deps)
	default:
		report = notRunningStatusReport(projectRoot, probeErr)
		report.UnityProcessRunning = &running
	}
	report.ConnectionError = probeErr.Error()
	return report
}

// notRunningStatusReport words NotRunning as uloop's not-running error does, so status and a failed
// command agree on whether the Editor shut down normally.
func notRunningStatusReport(projectRoot string, probeErr error) statusReport {
	notRunning := clicore.NewUnityNotRunningError(projectRoot, "", probeErr, false)
	report := newStatusReport(statusStateNotRunning, notRunning.ToCLIError(clierrors.ErrorContext{}).Message)
	report.NextActions = append(notRunning.EditorLogNextActions(), report.NextActions...)
	return report
}

// decodeEditorStatusResponse reads a get-editor-status answer, with OpenDialogs frontmost first as
// uloop lists the dialogs it reads from the OS.
// Why reversed: the Editor lists its dialogs in the order they opened, and a nested modal dialog
// opens over the one before it, so the last one is in front.
func decodeEditorStatusResponse(raw []byte) (editorStatusResponse, error) {
	var response editorStatusResponse
	if err := json.Unmarshal(raw, &response); err != nil {
		return editorStatusResponse{}, err
	}
	slices.Reverse(response.OpenDialogs)
	return response, nil
}

func reportFromEditorResponse(response editorStatusResponse) statusReport {
	state := classifyEditorState(response)
	if state == statusStateBlockedByDialog {
		return blockedByDialogReport(response, response.OpenDialogs)
	}
	report := newStatusReport(state, editorStateMessage(state, response))
	addEditorStateFields(&report, response)
	applyHeldCompileGuidance(&report, state, response)
	if state == statusStateBusy {
		report.RunningToolName = response.RunningToolName
		report.RunningToolElapsedSeconds = response.RunningToolElapsedSeconds
		report.RunningToolPhase = response.RunningToolPhase
		report.NextActions = append(report.NextActions, busyCancelNextActions(response)...)
	}
	return report
}

// busyCancelNextActions offers uloop cancel only for a tool it can stop. Why the tool name and
// not the request: status sees only the name, so run-tests and compile, which uloop cancel
// leaves running in some modes, never get a promise that may not hold.
func busyCancelNextActions(response editorStatusResponse) []string {
	if response.RunningToolElapsedSeconds == nil ||
		!clierrors.ClientDisconnectCancelsRunningTool(response.RunningToolName) {
		return nil
	}
	return []string{"If it does not finish, run `uloop cancel` to stop it."}
}

// addEditorStateFields copies the Editor's readings that every answered state prints.
func addEditorStateFields(report *statusReport, response editorStatusResponse) {
	report.SecondsSinceLastMainThreadTick = &response.SecondsSinceLastMainThreadTick
	if response.HasEditorState {
		report.IsPlaying = &response.IsPlaying
		report.IsPaused = &response.IsPaused
		report.IsCompiling = &response.IsCompiling
		report.IsUpdating = &response.IsUpdating
	}
}

// classifyEditorState picks the state of an Editor that answered. The order is the contract: a
// dialog the Editor reports comes first because it is what holds the main thread, even under a
// running command; a running command explains a busy main thread; and the compile values are
// refreshed by the main thread, so they are stale while it is blocked.
func classifyEditorState(response editorStatusResponse) string {
	if len(response.OpenDialogs) > 0 {
		return statusStateBlockedByDialog
	}
	if response.IsBusy {
		return statusStateBusy
	}
	if !response.HasEditorState {
		return statusStateStarting
	}
	if response.SecondsSinceLastMainThreadTick >= editorStatusMainThreadStallThresholdSeconds {
		return statusStateMainThreadBlocked
	}
	if response.IsCompiling {
		return statusStateCompiling
	}
	if response.IsUpdating {
		return statusStateImportingAssets
	}
	return statusStateReady
}

func editorStateMessage(state string, response editorStatusResponse) string {
	switch state {
	case statusStateBusy:
		return fmt.Sprintf("uloop %s has been running for %ds (%s).",
			response.RunningToolName, *response.RunningToolElapsedSeconds, response.RunningToolPhase)
	case statusStateStarting:
		return "The uloop server answered, but Unity has not reported its Editor state yet."
	case statusStateMainThreadBlocked:
		return fmt.Sprintf(
			"Unity's main thread has not run for %.1fs; a dialog, a long import, or running code is blocking it.",
			response.SecondsSinceLastMainThreadTick)
	case statusStateCompiling:
		return "Unity is compiling scripts; a domain reload follows."
	case statusStateImportingAssets:
		return "Unity is importing assets."
	default:
		return "Unity is idle and can take a command now."
	}
}

func newStatusReport(state string, message string) statusReport {
	return statusReport{
		State:       state,
		Ready:       state == statusStateReady,
		Message:     message,
		NextActions: statusNextActions(state),
	}
}

// statusNextActions returns an empty, non-nil list for Ready so the output prints [] there.
func statusNextActions(state string) []string {
	const runAgainShortly = "Run uloop status again in a few seconds."
	switch state {
	case statusStateBlockedByDialog:
		// Why the guidance for a dialog uloop cannot press: a report that skipped
		// withDialogAnswerGuidance must not send the reader to a press that cannot work.
		return clicore.DialogAnswerNextActions(nil, false, dialogClosedNextAction)
	case statusStateBusy:
		return []string{
			"Wait for the running command to finish, then run uloop status again.",
			"Another command sent now is rejected as busy.",
		}
	case statusStateStarting, statusStateCompiling, statusStateImportingAssets:
		return []string{runAgainShortly}
	case statusStateMainThreadBlocked:
		return []string{
			"Look at the Unity Editor for a modal dialog.",
			runAgainShortly,
			"If it stays blocked for minutes, restart the Editor with uloop launch -r.",
		}
	case statusStateNotResponding:
		return []string{
			"Run uloop status again.",
			"If this repeats, look at the Unity Editor or restart it with uloop launch -r.",
		}
	case statusStateServerUnavailable:
		return []string{
			"Run uloop status again in 5-10 seconds.",
			"If it stays ServerUnavailable, look at the Unity Editor: a Safe Mode window means the compile errors must be fixed first.",
		}
	case statusStateNotRunning:
		return []string{"Start it with uloop launch."}
	case statusStateUnreachable:
		return []string{
			"Run uloop status again.",
			"Check whether the Unity Editor for this project is open.",
		}
	default:
		return []string{}
	}
}
