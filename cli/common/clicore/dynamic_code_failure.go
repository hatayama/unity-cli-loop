package clicore

import (
	"encoding/json"
	"errors"
	"fmt"
	"strings"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

// dynamicCodeFailurePatience is how long Unity may give the same failed answer before a readiness wait takes it for one
// that will not change. Why not at once: an Editor that is starting or reloading its scripts gives such answers too, for
// seconds.
const dynamicCodeFailurePatience = 60 * time.Second

// DynamicCodeUnavailableError reports that a readiness wait stopped because Unity answers, but keeps failing to run C#.
type DynamicCodeUnavailableError struct {
	ProjectRoot string
	// Answer is what Unity answered each time.
	Answer error
}

func (err DynamicCodeUnavailableError) Error() string {
	return fmt.Sprintf("Unity answers, but could not run C# for uloop for %d seconds: %s",
		int(dynamicCodeFailurePatience.Seconds()), err.Answer)
}

func (err DynamicCodeUnavailableError) ToCLIError(context clierrors.ErrorContext) clierrors.CLIError {
	nextActions := []string{}
	if context.Command == ExecuteDynamicCodeCommandName {
		nextActions = append(nextActions, "The snippet was sent before the wait and may have run: check what it changed before you run it again.")
	}
	return clierrors.CLIError{
		ErrorCode: clierrors.ErrorCodeDynamicCodeUnavailable,
		Phase:     clierrors.ErrorPhaseExecution,
		Message: fmt.Sprintf("Unity is running and answers, but for %d seconds it could not run C# for uloop. Details.Cause has its answer.",
			int(dynamicCodeFailurePatience.Seconds())),
		// Why not safe to retry: the command that waited may have been a snippet that has run.
		Retryable:   false,
		SafeToRetry: false,
		ProjectRoot: FirstNonEmpty(context.ProjectRoot, err.ProjectRoot),
		Command:     context.Command,
		NextActions: append(nextActions,
			"Read Details.Cause and remove the cause. In the folder of this project, `uloop execute-dynamic-code --code \"return 1;\"` shows Unity's whole answer.",
			"Until then, execute-dynamic-code and hot-reload may fail. Other commands may work: the Editor keeps running.",
			"Afterwards, run `uloop launch` there to check that Unity is ready.",
		),
		Details: map[string]any{"Cause": err.Answer.Error()},
	}
}

// dynamicCodeFailedAnswer is an answer of Unity which says that it could not run the C# of the readiness probe.
type dynamicCodeFailedAnswer struct {
	// message is the same for failures of the same kind.
	message string
	// reason is the line of the answer that says why, or empty.
	reason string
	// ranBefore is whether Unity ran the C# of an earlier probe of the same sequence, so that it does not always fail.
	ranBefore bool
}

func (answer dynamicCodeFailedAnswer) Error() string {
	text := "execute-dynamic-code readiness probe failed: " + FirstNonEmpty(answer.message, "no reason given")
	if answer.reason == "" || answer.reason == answer.message {
		return text
	}
	return text + ": " + answer.reason
}

// readDynamicCodeAnswer returns nil when raw, Unity's answer to the readiness probe, says that the C# ran, and a
// dynamicCodeFailedAnswer when it says that it did not.
func readDynamicCodeAnswer(raw []byte) error {
	var answer struct {
		Success           bool     `json:"Success"`
		ErrorMessage      string   `json:"ErrorMessage"`
		Logs              []string `json:"Logs"`
		CompilationErrors []struct {
			Message string `json:"Message"`
		} `json:"CompilationErrors"`
	}
	if err := json.Unmarshal(raw, &answer); err != nil {
		return err
	}
	if answer.Success {
		return nil
	}
	failed := dynamicCodeFailedAnswer{message: answer.ErrorMessage}
	// Why the compiler's words first: the log has hints for the author of a snippet in front of them.
	if len(answer.CompilationErrors) > 0 {
		failed.reason = firstLine(answer.CompilationErrors[0].Message)
	} else if len(answer.Logs) > 0 {
		failed.reason = firstLine(answer.Logs[0])
	}
	return failed
}

func firstLine(text string) string {
	line, _, _ := strings.Cut(strings.TrimSpace(text), "\n")
	return strings.TrimSpace(line)
}

// dynamicCodeFailureWatch notices, during one readiness wait, that Unity gives nothing but the same failed answer.
type dynamicCodeFailureWatch struct {
	now     func() time.Time
	message string
	since   time.Time
	failing bool
}

func newDynamicCodeFailureWatch(now func() time.Time) *dynamicCodeFailureWatch {
	if now == nil {
		now = time.Now
	}
	return &dynamicCodeFailureWatch{now: now}
}

// Observe is called after each probe that found the Editor not ready, with that probe's failure. It returns a
// DynamicCodeUnavailableError once answers with the same message have come for dynamicCodeFailurePatience without anything
// else in between, and nil otherwise. Call it as soon as the answer is there: the time until the call counts.
func (watch *dynamicCodeFailureWatch) Observe(projectRoot string, probeErr error) error {
	var answer dynamicCodeFailedAnswer
	if !errors.As(probeErr, &answer) {
		watch.failing = false
		return nil
	}
	if !watch.failing || answer.ranBefore || watch.message != answer.message {
		watch.failing = true
		watch.message = answer.message
		watch.since = watch.now()
		return nil
	}
	if watch.now().Sub(watch.since) < dynamicCodeFailurePatience {
		return nil
	}
	return DynamicCodeUnavailableError{ProjectRoot: projectRoot, Answer: answer}
}
