package dispatcher

import (
	"encoding/json"
	"fmt"
	"io"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/ui"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/product"
)

const (
	launchReadinessMessage           = "Waiting for " + product.DisplayName + " server readiness..."
	launchReadyMessage               = product.DisplayName + " is ready."
	launchAlreadyRunningReadyMessage = "Unity is already running and ready."
	launchQuitStoppedMessage         = "Unity quit. It saved its window layout and discarded unsaved scene changes."
	launchForceKillStoppedMessage    = "Unity was force-killed. Its window layout was not saved, and unsaved scene changes were lost."
	launchNoProcessMessage           = "No matching Unity process was found; it may have already exited."
	launchSafeModePromptIgnoredNote  = "uloop pressed Ignore on Unity's \"Enter Safe Mode?\" prompt, so the project " +
		"still has compile errors; run uloop compile to list them."
)

const (
	// Said when plain launch reuses a batch Editor: the caller likely expected a window and gets none.
	launchAlreadyRunningBatchReadyMessage = "Unity is already running in batch mode and ready. " +
		"Run uloop launch --restart to replace it with a GUI Editor."
	launchV2Notice                     = "This project uses uloop V2; commands run through the V2 CLI."
	launchAlreadyRunningV2ReadyMessage = "Unity is already running and the V2 uloop server is ready. " + launchV2Notice
)

type launchReadyResponse struct {
	Success           bool   `json:"Success"`
	Ready             bool   `json:"Ready"`
	ServerReady       bool   `json:"ServerReady"`
	ProjectIpcReady   bool   `json:"ProjectIpcReady"`
	AlreadyRunning    bool   `json:"AlreadyRunning"`
	Launched          bool   `json:"Launched"`
	Restarted         bool   `json:"Restarted"`
	Quit              bool   `json:"Quit"`
	PreviousProcessId *int   `json:"PreviousProcessId,omitempty"`
	StopMethod        string `json:"StopMethod,omitempty"`
	CurrentProcessId  *int   `json:"CurrentProcessId,omitempty"`
	// SafeModePromptIgnored is left out unless launch pressed Ignore on Unity's Safe Mode prompt, so
	// a launch that pressed nothing keeps the output it always had.
	SafeModePromptIgnored bool `json:"SafeModePromptIgnored,omitempty"`
	// OlderPackageProtocol is left out unless the package refused this dispatcher's newer IPC
	// protocol, so launch could confirm only that the Editor answers.
	OlderPackageProtocol bool `json:"OlderPackageProtocol,omitempty"`
	// NoGraphics is left out unless launch started a batch Editor with -nographics because there is no X display,
	// so rendering screenshots and recordings cannot work in it.
	NoGraphics bool `json:"NoGraphics,omitempty"`
	// CompileErrorCount is left out unless the ready Editor reported C# compile errors.
	CompileErrorCount *int   `json:"CompileErrorCount,omitempty"`
	ProjectRoot       string `json:"ProjectRoot"`
	Message           string `json:"Message"`
}

func writeLaunchReadinessWait(stdout io.Writer, spinner *ui.TerminalSpinner) {
	spinner.Update(launchReadinessMessage)
	if !spinner.Enabled {
		clicore.WriteLine(stdout, launchReadinessMessage)
	}
}

// writeDetectionFallbackLaunchReadyResponse reports a running Editor that was proven via
// the project IPC after the process scan failed, so no process id or window focus is available.
func writeDetectionFallbackLaunchReadyResponse(
	stdout io.Writer, stderr io.Writer, projectRoot string, detectionErr error, readiness launchReadiness,
) int {
	return writeLaunchResponse(stdout, stderr, launchReadyResponse{
		Success:              true,
		Ready:                true,
		ServerReady:          true,
		ProjectIpcReady:      true,
		AlreadyRunning:       true,
		OlderPackageProtocol: readiness.olderPackageProtocol,
		CompileErrorCount:    readiness.compileErrorCountField(),
		ProjectRoot:          projectRoot,
		Message: launchReadyMessageAfter(fmt.Sprintf(
			"Unity is already running and ready. The process scan failed (%v), so the existing window was not focused.",
			detectionErr), readiness),
	})
}

func writeExistingLaunchReadyResponse(
	stdout io.Writer, stderr io.Writer, projectRoot string, currentPid int, message string, readiness launchReadiness,
	noGraphics bool,
) int {
	return writeLaunchResponse(stdout, stderr, launchReadyResponse{
		Success:               true,
		Ready:                 true,
		ServerReady:           true,
		ProjectIpcReady:       true,
		AlreadyRunning:        true,
		CurrentProcessId:      &currentPid,
		SafeModePromptIgnored: readiness.safeModePromptIgnored,
		OlderPackageProtocol:  readiness.olderPackageProtocol,
		CompileErrorCount:     readiness.compileErrorCountField(),
		NoGraphics:            noGraphics,
		ProjectRoot:           projectRoot,
		Message:               withReusedNoGraphicsNote(message, noGraphics),
	})
}

// withReusedNoGraphicsNote adds to the reuse message that the reused Editor cannot render, when it runs without
// graphics.
func withReusedNoGraphicsNote(message string, noGraphics bool) string {
	if !noGraphics {
		return message
	}
	return message + " " + launchReusedNoGraphicsNote
}

// existingLaunchReadyMessage words the reuse result. Why the batch wording only without --batch: plain launch
// asks for an Editor to work in, and a reused batch Editor starts without a window, so the caller must learn that and how
// to get one; launch --batch asked for exactly what it got.
func existingLaunchReadyMessage(reusedBatch bool, batchRequested bool, readiness launchReadiness) string {
	message := launchAlreadyRunningReadyMessage
	if reusedBatch && !batchRequested {
		message = launchAlreadyRunningBatchReadyMessage
	}
	return launchReadyMessageAfter(message, readiness)
}

// launchReadyMessageAfter adds to message what the wait did or saw on the way that the caller must know.
// Why the Safe Mode note: Ignore lets the Editor open with the compile errors still there, and the
// caller must fix them before the project behaves. Why the protocol note: launch could confirm only
// that the Editor answers, not that it finished starting up.
func launchReadyMessageAfter(message string, readiness launchReadiness) string {
	if readiness.compileErrorCount > 0 {
		// This note also covers a pressed Safe Mode prompt, whose note names the same next step.
		message += " " + clicore.CompileErrorsNote(readiness.compileErrorCount)
	} else if readiness.safeModePromptIgnored {
		message += " " + launchSafeModePromptIgnoredNote
	}
	if readiness.olderPackageProtocol {
		message += " " + launchOlderPackageProtocolNote
	}
	return message
}

func writeExistingV2LaunchReadyResponse(
	stdout io.Writer, stderr io.Writer, projectRoot string, currentPid int, message string, noGraphics bool,
) int {
	return writeLaunchResponse(stdout, stderr, launchReadyResponse{
		Success:          true,
		Ready:            true,
		ServerReady:      true,
		ProjectIpcReady:  false,
		AlreadyRunning:   true,
		CurrentProcessId: &currentPid,
		NoGraphics:       noGraphics,
		ProjectRoot:      projectRoot,
		Message:          withReusedNoGraphicsNote(message, noGraphics),
	})
}

// existingV2LaunchReadyMessage words the V2 reuse result the same way as existingLaunchReadyMessage, and keeps
// the V2 notice in both cases because commands still have to go through the V2 CLI.
func existingV2LaunchReadyMessage(reusedBatch bool, batchRequested bool) string {
	if reusedBatch && !batchRequested {
		return launchAlreadyRunningBatchReadyMessage + " " + launchV2Notice
	}
	return launchAlreadyRunningV2ReadyMessage
}

func writeLaunchedReadyResponse(
	stdout io.Writer,
	stderr io.Writer,
	projectRoot string,
	previousPid *int,
	previousStop launchStopMethod,
	currentPid int,
	readiness launchReadiness,
	noGraphics bool,
) int {
	message := launchReadyMessageAfter(launchReadyMessage, readiness)
	if noGraphics {
		message += " " + launchNoGraphicsNote
	}
	return writeLaunchResponse(stdout, stderr, launchReadyResponse{
		Success:               true,
		Ready:                 true,
		ServerReady:           true,
		ProjectIpcReady:       true,
		Launched:              true,
		Restarted:             previousPid != nil,
		PreviousProcessId:     previousPid,
		StopMethod:            string(previousStop),
		CurrentProcessId:      &currentPid,
		SafeModePromptIgnored: readiness.safeModePromptIgnored,
		OlderPackageProtocol:  readiness.olderPackageProtocol,
		CompileErrorCount:     readiness.compileErrorCountField(),
		NoGraphics:            noGraphics,
		ProjectRoot:           projectRoot,
		Message:               message,
	})
}

func writeLaunchedV2ReadyResponse(
	stdout io.Writer,
	stderr io.Writer,
	projectRoot string,
	previousPid *int,
	previousStop launchStopMethod,
	currentPid int,
	noGraphics bool,
) int {
	message := "Unity started and the V2 uloop server is ready. This project uses uloop V2; commands run through the V2 CLI."
	if noGraphics {
		message += " " + launchNoGraphicsNote
	}
	return writeLaunchResponse(stdout, stderr, launchReadyResponse{
		Success:           true,
		Ready:             true,
		ServerReady:       true,
		ProjectIpcReady:   false,
		Launched:          true,
		Restarted:         previousPid != nil,
		PreviousProcessId: previousPid,
		StopMethod:        string(previousStop),
		CurrentProcessId:  &currentPid,
		NoGraphics:        noGraphics,
		ProjectRoot:       projectRoot,
		Message:           message,
	})
}

func writeLaunchQuitResponse(
	stdout io.Writer,
	stderr io.Writer,
	projectRoot string,
	previousPid *int,
	stopMethod launchStopMethod,
) int {
	return writeLaunchResponse(stdout, stderr, launchReadyResponse{
		Success:           true,
		Quit:              true,
		PreviousProcessId: previousPid,
		StopMethod:        string(stopMethod),
		ProjectRoot:       projectRoot,
		Message:           launchQuitMessage(stopMethod),
	})
}

// launchQuitMessage words the --quit result for how the Editor stopped, or for no Editor to stop.
func launchQuitMessage(stopMethod launchStopMethod) string {
	switch stopMethod {
	case launchStopMethodQuit:
		return launchQuitStoppedMessage
	case launchStopMethodForceKill:
		return launchForceKillStoppedMessage
	default:
		return launchNoProcessMessage
	}
}

func writeLaunchResponse(stdout io.Writer, stderr io.Writer, response launchReadyResponse) int {
	payload, err := json.Marshal(response)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: response.ProjectRoot, Command: clicore.LaunchCommandName})
		return 1
	}
	clicore.WriteJSON(stdout, payload)
	return 0
}

// compileErrorCountField is the CompileErrorCount the ready response prints: nil when the project compiled.
func (readiness launchReadiness) compileErrorCountField() *int {
	if readiness.compileErrorCount <= 0 {
		return nil
	}
	count := readiness.compileErrorCount
	return &count
}
