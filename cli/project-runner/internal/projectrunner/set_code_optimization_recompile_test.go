package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"io"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	debugSwitchFromRelease  = `{"Success":true,"Previous":"Release","Current":"Debug"}`
	debugSwitchAlreadyDebug = `{"Success":true,"Previous":"Debug","Current":"Debug"}`
)

// fakeDebugSwitch answers the three calls of set-code-optimization and records them in order.
type fakeDebugSwitch struct {
	switchAnswers    []string
	status           editorStatusResponse
	statusErr        error
	recompileCode    int
	recompileOutput  string
	recompileMessage string
	calls            []string
}

func (fake *fakeDebugSwitch) dependencies() setCodeOptimizationCommandDependencies {
	return setCodeOptimizationCommandDependencies{
		send: func(_ context.Context, _ unityipc.Connection, bridgeCommand string) (json.RawMessage, error) {
			fake.calls = append(fake.calls, bridgeCommand)
			if len(fake.switchAnswers) == 0 {
				return nil, io.ErrUnexpectedEOF
			}
			answer := fake.switchAnswers[0]
			fake.switchAnswers = fake.switchAnswers[1:]
			return json.RawMessage(answer), nil
		},
		probeStatus: func(context.Context, unityipc.Connection) (editorStatusResponse, error) {
			fake.calls = append(fake.calls, "status")
			return fake.status, fake.statusErr
		},
		recompile: func(_ context.Context, _ unityipc.Connection, _ map[string]any, stdout io.Writer, stderr io.Writer) int {
			fake.calls = append(fake.calls, "recompile")
			_, _ = io.WriteString(stdout, fake.recompileOutput)
			_, _ = io.WriteString(stderr, fake.recompileMessage)
			return fake.recompileCode
		},
	}
}

func (fake *fakeDebugSwitch) run(t *testing.T, args ...string) (int, map[string]any, string) {
	t.Helper()
	var stdout, stderr bytes.Buffer
	code := runSetCodeOptimizationCommandWithDependencies(
		context.Background(), unityipc.Connection{ProjectRoot: t.TempDir()}, args, &stdout, &stderr, fake.dependencies())
	if stdout.Len() == 0 {
		return code, nil, stderr.String()
	}
	response := map[string]any{}
	if err := json.Unmarshal(stdout.Bytes(), &response); err != nil {
		t.Fatalf("stdout is not one JSON object: %v\n%s", err, stdout.String())
	}
	return code, response, stderr.String()
}

func assertDebugSwitchCalls(t *testing.T, fake *fakeDebugSwitch, want ...string) {
	t.Helper()
	if strings.Join(fake.calls, " ") != strings.Join(want, " ") {
		t.Fatalf("calls = %v, want %v", fake.calls, want)
	}
}

func assertResponseText(t *testing.T, response map[string]any, field string, want string) {
	t.Helper()
	encoded, err := json.Marshal(response[field])
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(encoded), want) {
		t.Fatalf("%s = %s, want it to contain %q", field, encoded, want)
	}
}

func assertResponseMessage(t *testing.T, response map[string]any, want string) {
	t.Helper()
	if response["Message"] != want {
		t.Fatalf("Message = %q, want %q", response["Message"], want)
	}
}

// assertNoNextActions fails when an answer that asks for nothing still carries the field.
func assertNoNextActions(t *testing.T, response map[string]any) {
	t.Helper()
	if nextActions, ok := response["NextActions"]; ok {
		t.Fatalf("NextActions = %v, want no such field", nextActions)
	}
}

// Verifies a switch out of Release answers only after the recompile, once a second switch finds Debug still set.
func TestSetCodeOptimizationWaitsForTheRecompileAndConfirmsDebug(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{debugSwitchFromRelease, debugSwitchAlreadyDebug}}

	code, response, stderr := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugCommandName, "recompile", setCodeOptimizationDebugCommandName)
	if code != 0 || response["Success"] != true || response["Previous"] != "Release" || response["Current"] != "Debug" {
		t.Fatalf("code=%d response=%v", code, response)
	}
	assertResponseMessage(t, response, setCodeOptimizationRecompiledMessage)
	assertNoNextActions(t, response)
	if !strings.Contains(stderr, setCodeOptimizationWaitingLine) {
		t.Fatalf("stderr must say what the command waits for:\n%s", stderr)
	}
}

// Verifies a session that is already in Debug and idle answers without a recompile.
func TestSetCodeOptimizationDoesNotWaitWhenDebugIsAlreadySet(t *testing.T) {
	fake := &fakeDebugSwitch{
		switchAnswers: []string{debugSwitchAlreadyDebug},
		status:        editorStatusResponse{HasEditorState: true},
	}

	code, response, stderr := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugCommandName, "status")
	if code != 0 || response["Success"] != true || stderr != "" {
		t.Fatalf("code=%d response=%v stderr=%q", code, response, stderr)
	}
	assertResponseMessage(t, response, setCodeOptimizationAlreadyDebugMessage)
	assertNoNextActions(t, response)
}

// Verifies a session that reads Debug while its recompile is still pending is not reported as done.
func TestSetCodeOptimizationWaitsWhenAnEarlierSwitchStillRecompiles(t *testing.T) {
	for name, fake := range map[string]*fakeDebugSwitch{
		"compiling":           {status: editorStatusResponse{HasEditorState: true, IsCompiling: true}},
		"no status answer":    {statusErr: io.ErrUnexpectedEOF},
		"no Editor state yet": {status: editorStatusResponse{}},
	} {
		t.Run(name, func(t *testing.T) {
			fake.switchAnswers = []string{debugSwitchAlreadyDebug, debugSwitchAlreadyDebug}

			code, response, _ := fake.run(t, "debug")

			assertDebugSwitchCalls(t, fake,
				setCodeOptimizationDebugCommandName, "status", "recompile", setCodeOptimizationDebugCommandName)
			if code != 0 {
				t.Fatalf("code=%d response=%v", code, response)
			}
			assertResponseMessage(t, response, setCodeOptimizationRecompiledMessage)
		})
	}
}

// Verifies a switch Unity took back is made once more, because the confirming switch already started it.
func TestSetCodeOptimizationWaitsAgainWhenUnityWentBackToRelease(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{debugSwitchFromRelease, debugSwitchFromRelease, debugSwitchAlreadyDebug}}

	code, response, _ := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake,
		setCodeOptimizationDebugCommandName, "recompile",
		setCodeOptimizationDebugCommandName, "recompile",
		setCodeOptimizationDebugCommandName)
	if code != 0 || response["Success"] != true {
		t.Fatalf("code=%d response=%v", code, response)
	}
}

// Verifies a switch Unity takes back every time ends as a failure, and only after the recompile that the
// last confirming switch started, so the answer never leaves Unity busy.
func TestSetCodeOptimizationFailsWhenUnityKeepsGoingBackToRelease(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{debugSwitchFromRelease, debugSwitchFromRelease, debugSwitchFromRelease}}

	code, response, _ := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake,
		setCodeOptimizationDebugCommandName, "recompile",
		setCodeOptimizationDebugCommandName, "recompile",
		setCodeOptimizationDebugCommandName, "recompile")
	if code != 1 || response["Success"] != false {
		t.Fatalf("code=%d response=%v", code, response)
	}
	if _, ok := response["Current"]; ok {
		t.Fatalf("a failed switch must not report Debug as the current mode: %v", response)
	}
	assertResponseMessage(t, response, setCodeOptimizationRevertedMessage)
	assertResponseText(t, response, "NextActions", "uloop compile")
}

// Verifies a compile held until Play Mode ends is reported at once, with the command that ends Play Mode.
func TestSetCodeOptimizationReportsARecompileHeldByPlayMode(t *testing.T) {
	fake := &fakeDebugSwitch{
		switchAnswers:   []string{debugSwitchFromRelease},
		recompileCode:   1,
		recompileOutput: `{"Success":false,"ErrorCode":"COMPILE_BLOCKED_BY_PLAY_MODE","NextActions":["rerun 'uloop compile'"]}` + "\n",
	}

	code, response, _ := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugCommandName, "recompile")
	if code != 0 || response["Success"] != true || response["Current"] != "Debug" {
		t.Fatalf("code=%d response=%v", code, response)
	}
	assertResponseMessage(t, response, setCodeOptimizationHeldMessage)
	assertResponseText(t, response, "NextActions", "uloop control-play-mode --action Stop")
	if strings.Contains(toJSON(t, response["NextActions"]), "rerun 'uloop compile'") {
		t.Fatalf("the compile command's own next action must not be passed on: %v", response["NextActions"])
	}
}

// Verifies compile errors fail the switch, keep the compile's errors, and do not claim Debug is set.
func TestSetCodeOptimizationFailsWithTheCompileErrors(t *testing.T) {
	fake := &fakeDebugSwitch{
		switchAnswers:   []string{debugSwitchFromRelease},
		recompileCode:   1,
		recompileOutput: `{"Success":false,"ErrorCount":1,"Errors":[{"Message":"CS1002","File":"Assets/A.cs","Line":3}],"Message":null,"NextActions":null}` + "\n",
	}

	code, response, _ := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugCommandName, "recompile")
	if code != 1 || response["Success"] != false || response["Previous"] != "Release" {
		t.Fatalf("code=%d response=%v", code, response)
	}
	if _, ok := response["Current"]; ok {
		t.Fatalf("a failed switch must not report Debug as the current mode: %v", response)
	}
	assertResponseText(t, response, "Errors", "CS1002")
	assertResponseMessage(t, response, setCodeOptimizationRecompileFailedMessage)
	assertResponseText(t, response, "NextActions", "uloop set-code-optimization debug")
}

// Verifies the message and next actions a failed compile brought along stay in the answer.
func TestSetCodeOptimizationKeepsTheFailedCompilesOwnGuidance(t *testing.T) {
	fake := &fakeDebugSwitch{
		switchAnswers:   []string{debugSwitchFromRelease},
		recompileCode:   1,
		recompileOutput: `{"Success":false,"ErrorCode":"OTHER","Message":"Unity said no.","NextActions":["Do this first."]}` + "\n",
	}

	_, response, _ := fake.run(t, "debug")

	assertResponseMessage(t, response, setCodeOptimizationRecompileFailedMessage+" Unity said no.")
	assertResponseText(t, response, "NextActions", `["Do this first.","`)
}

// Verifies a wait that ended with an error on stderr, such as a dialog, adds nothing to stdout.
func TestSetCodeOptimizationLeavesAnErrorTheCompileReportedOnStderr(t *testing.T) {
	fake := &fakeDebugSwitch{
		switchAnswers:    []string{debugSwitchFromRelease},
		recompileCode:    1,
		recompileMessage: `{"Success":false,"Error":{"ErrorCode":"UNITY_BLOCKED_BY_DIALOG"}}`,
	}

	code, response, stderr := fake.run(t, "debug")

	if code != 1 || response != nil || !strings.Contains(stderr, "UNITY_BLOCKED_BY_DIALOG") {
		t.Fatalf("code=%d response=%v stderr=%q", code, response, stderr)
	}
}

// Verifies output that is not a JSON object reaches stdout unchanged with the compile's exit code.
func TestSetCodeOptimizationPassesUnreadableCompileOutputThrough(t *testing.T) {
	for _, output := range []string{"not json", "null"} {
		t.Run(output, func(t *testing.T) {
			fake := &fakeDebugSwitch{switchAnswers: []string{debugSwitchFromRelease}, recompileCode: 3, recompileOutput: output}
			var stdout, stderr bytes.Buffer

			code := runSetCodeOptimizationCommandWithDependencies(
				context.Background(), unityipc.Connection{ProjectRoot: t.TempDir()}, []string{"debug"}, &stdout, &stderr, fake.dependencies())

			if code != 3 || strings.TrimSpace(stdout.String()) != output {
				t.Fatalf("code=%d stdout=%q", code, stdout.String())
			}
		})
	}
}

// Verifies --startup saves the preference once, confirms with the session command, and keeps the startup fields.
func TestSetCodeOptimizationStartupConfirmsWithoutSavingThePreferenceAgain(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{
		`{"Success":true,"Previous":"Release","Current":"Debug","StartupPrevious":false,"StartupCurrent":true,"StartupVerified":true}`,
		debugSwitchAlreadyDebug,
	}}

	code, response, _ := fake.run(t, "debug", "--startup")

	assertDebugSwitchCalls(t, fake,
		setCodeOptimizationDebugStartupCommandName, "recompile", setCodeOptimizationDebugCommandName)
	if code != 0 || response["Previous"] != "Release" || response["StartupVerified"] != true || response["StartupPrevious"] != false {
		t.Fatalf("code=%d response=%v", code, response)
	}
}

// Verifies a startup preference that did not stick still fails after the recompile worked.
func TestSetCodeOptimizationStartupKeepsAFailedPreference(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{
		`{"Success":false,"Previous":"Release","Current":"Debug","StartupPrevious":false,"StartupCurrent":false,"StartupVerified":false}`,
		debugSwitchAlreadyDebug,
	}}

	code, response, _ := fake.run(t, "debug", "--startup")

	if code != 1 || response["Success"] != false || response["StartupVerified"] != false {
		t.Fatalf("code=%d response=%v", code, response)
	}
}

// Verifies a confirming switch that cannot be sent fails on stderr and prints no success.
func TestSetCodeOptimizationFailsWhenDebugCannotBeConfirmed(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{debugSwitchFromRelease}}

	code, response, stderr := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugCommandName, "recompile", setCodeOptimizationDebugCommandName)
	if code != 1 || response != nil || !strings.Contains(stderr, "unexpected EOF") {
		t.Fatalf("code=%d response=%v stderr=%q", code, response, stderr)
	}
}

// Verifies an answer without the two modes fails, because nothing then says whether Unity recompiles.
func TestSetCodeOptimizationFailsOnAnAnswerWithoutModes(t *testing.T) {
	for name, answer := range map[string]string{
		"not an object": `[]`,
		"no Previous":   `{"Success":true,"Current":"Debug"}`,
		"no Current":    `{"Success":true,"Previous":"Release"}`,
	} {
		t.Run(name, func(t *testing.T) {
			fake := &fakeDebugSwitch{switchAnswers: []string{answer}}

			code, response, stderr := fake.run(t, "debug")

			assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugCommandName)
			if code != 1 || response != nil || stderr == "" {
				t.Fatalf("code=%d response=%v stderr=%q", code, response, stderr)
			}
		})
	}
}

func toJSON(t *testing.T, value any) string {
	t.Helper()
	encoded, err := json.Marshal(value)
	if err != nil {
		t.Fatal(err)
	}
	return string(encoded)
}

// Verifies a switch Unity refused in Play Mode fails without waiting for any recompile.
func TestSetCodeOptimizationFailsWhenUnityRefusedTheSwitchInPlayMode(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{
		`{"Success":true,"Previous":"Release","Current":"Release","RefusedInPlayMode":true}`,
	}}

	code, response, _ := fake.run(t, "debug")

	assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugCommandName)
	if code != 1 || response["Success"] != false || response["ErrorCode"] != setCodeOptimizationRefusedInPlayModeErrorCode {
		t.Fatalf("code=%d response=%v", code, response)
	}
	if _, present := response["RefusedInPlayMode"]; present {
		t.Fatalf("the internal refusal flag must not be printed: %v", response)
	}
	assertResponseMessage(t, response, setCodeOptimizationRefusedInPlayModeMessage)
	assertResponseText(t, response, "NextActions", "uloop control-play-mode --action Stop")
}

// Verifies a --startup switch Unity refused in Play Mode fails the same way.
func TestSetCodeOptimizationStartupFailsWhenUnityRefusedTheSwitchInPlayMode(t *testing.T) {
	fake := &fakeDebugSwitch{switchAnswers: []string{
		`{"Success":true,"Previous":"Release","Current":"Release","StartupPrevious":false,"StartupCurrent":false,"StartupVerified":false,"RefusedInPlayMode":true}`,
	}}

	code, response, _ := fake.run(t, "debug", "--startup")

	assertDebugSwitchCalls(t, fake, setCodeOptimizationDebugStartupCommandName)
	if code != 1 || response["ErrorCode"] != setCodeOptimizationRefusedInPlayModeErrorCode {
		t.Fatalf("code=%d response=%v", code, response)
	}
}
