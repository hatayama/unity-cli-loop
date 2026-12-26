package projectrunner

import (
	"fmt"
	"math"
	"strconv"
	"strings"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
)

const (
	recordVideoOneShotMinSeconds     = 1
	recordVideoOneShotMaxSeconds     = 600
	recordVideoTriggerDefaultSeconds = 3
	// recordVideoDefaultLeadSeconds is a few frames at 30 fps: enough for the video to hold the frames before
	// a trigger whose change shows on the very next frame.
	recordVideoDefaultLeadSeconds        = 0.2
	recordVideoMaxLeadSeconds            = 5
	recordVideoDefaultMaxDurationSeconds = 60
	recordVideoActionFlagName            = "action"
	recordVideoMaxDurationFlagName       = "max-duration-seconds"
	recordVideoStartAction               = "start"
	pausePointModeFlagName               = "mode"
	pausePointTraceMode                  = "trace"
	pausePointEnableAwaitFlag            = "--" + tooldocs.PausePointEnableAwaitFlagName
)

// recordVideoOneShotOptions is what the one-shot needs from the CLI-only flags. oneShot is false
// when neither --seconds nor --trigger was given, and the command then passes through untouched.
type recordVideoOneShotOptions struct {
	oneShot        bool
	seconds        int
	hasTrigger     bool
	triggerCommand string
	triggerArgs    []string
	// leadSeconds is how long to record before the trigger runs; zero without a trigger.
	leadSeconds float64
}

// parseRecordVideoOneShotOptions pulls --seconds and --trigger out of record-video's arguments and
// returns the rest for Unity. Without either flag it checks nothing, so a plain record-video call
// keeps reporting its own argument errors exactly as before.
func parseRecordVideoOneShotOptions(args []string) (recordVideoOneShotOptions, []string, error) {
	rest, values, err := extractRecordVideoOneShotFlags(args)
	if err != nil {
		return recordVideoOneShotOptions{}, nil, err
	}
	secondsValue := values[tooldocs.RecordVideoSecondsFlagName]
	triggerValue := values[tooldocs.RecordVideoTriggerFlagName]
	if secondsValue == "" && triggerValue == "" {
		return recordVideoOneShotOptions{}, args, nil
	}

	options := recordVideoOneShotOptions{oneShot: true, seconds: recordVideoTriggerDefaultSeconds}
	if secondsValue != "" {
		seconds, err := parseRecordVideoOneShotSeconds(secondsValue)
		if err != nil {
			return recordVideoOneShotOptions{}, nil, err
		}
		options.seconds = seconds
	}
	if triggerValue != "" {
		triggerCommand, triggerArgs, err := parseRecordVideoTriggerCommand(triggerValue)
		if err != nil {
			return recordVideoOneShotOptions{}, nil, err
		}
		options.hasTrigger = true
		options.triggerCommand = triggerCommand
		options.triggerArgs = triggerArgs
	}
	leadSeconds, err := parseRecordVideoLeadSeconds(values[tooldocs.RecordVideoLeadFlagName], options.hasTrigger)
	if err != nil {
		return recordVideoOneShotOptions{}, nil, err
	}
	options.leadSeconds = leadSeconds
	if err := validateRecordVideoOneShotAgainstRest(options.seconds, rest); err != nil {
		return recordVideoOneShotOptions{}, nil, err
	}
	return options, rest, nil
}

// extractRecordVideoOneShotFlags takes the one-shot flags out of args and returns the rest for Unity with
// the value of each flag found, keyed by flag name.
func extractRecordVideoOneShotFlags(args []string) ([]string, map[string]string, error) {
	rest := make([]string, 0, len(args))
	values := map[string]string{}
	for index := 0; index < len(args); index++ {
		arg := args[index]
		if !isPausePointFlag(arg, tooldocs.RecordVideoSecondsFlagName) &&
			!isPausePointFlag(arg, tooldocs.RecordVideoTriggerFlagName) &&
			!isPausePointFlag(arg, tooldocs.RecordVideoLeadFlagName) {
			rest = append(rest, arg)
			continue
		}
		name, value, consumedNext, err := clicore.ParseFlagValue(arg, args, index)
		if err != nil {
			return nil, nil, err
		}
		// An empty value usually comes from an unset shell variable. Reading it as an absent flag
		// would silently drop the trigger or pass the flag on to Unity as an unknown option.
		if value == "" {
			return nil, nil, clierrors.MissingValueArgumentError("--" + name)
		}
		values[name] = value
		if consumedNext {
			index++
		}
	}
	return rest, values, nil
}

// parseRecordVideoLeadSeconds reads --lead-seconds, which only a triggered one-shot uses, and returns the
// default lead for a trigger without it.
func parseRecordVideoLeadSeconds(value string, hasTrigger bool) (float64, error) {
	flag := "--" + tooldocs.RecordVideoLeadFlagName
	if !hasTrigger {
		if value != "" {
			return 0, recordVideoArgumentError(flag, "--lead-seconds applies only with --trigger.",
				"Add --trigger, or drop --lead-seconds.")
		}
		return 0, nil
	}
	if value == "" {
		return recordVideoDefaultLeadSeconds, nil
	}
	seconds, err := strconv.ParseFloat(value, 64)
	if err != nil || math.IsNaN(seconds) || seconds < 0 || seconds > recordVideoMaxLeadSeconds {
		return 0, recordVideoArgumentError(flag,
			fmt.Sprintf("--lead-seconds must be a number from 0 to %g, got %q.", float64(recordVideoMaxLeadSeconds), value),
			"Pass seconds, for example --lead-seconds 0.5.")
	}
	return seconds, nil
}

func parseRecordVideoOneShotSeconds(value string) (int, error) {
	seconds, err := strconv.Atoi(value)
	if err != nil || seconds < recordVideoOneShotMinSeconds || seconds > recordVideoOneShotMaxSeconds {
		return 0, recordVideoArgumentError(
			"--"+tooldocs.RecordVideoSecondsFlagName,
			fmt.Sprintf("--seconds must be an integer from %d to %d, got %q.",
				recordVideoOneShotMinSeconds, recordVideoOneShotMaxSeconds, value),
			"Pass whole seconds, for example --seconds 3.",
		)
	}
	return seconds, nil
}

// validateRecordVideoOneShotAgainstRest checks the one-shot against the options Unity will see:
// only a start can be a one-shot, and the recording's own safety limit must outlast the wait.
func validateRecordVideoOneShotAgainstRest(seconds int, rest []string) error {
	action, maxDurationValue, err := findRecordVideoActionAndMaxDuration(rest)
	if err != nil {
		return err
	}
	if action != "" && !strings.EqualFold(action, recordVideoStartAction) {
		return recordVideoArgumentError(
			"--"+recordVideoActionFlagName,
			"--seconds/--trigger apply only to --action start.",
			"Drop --action, or run stop/status/mark without --seconds and --trigger.",
		)
	}

	maxDuration := recordVideoDefaultMaxDurationSeconds
	if maxDurationValue != "" {
		maxDuration, err = strconv.Atoi(maxDurationValue)
		if err != nil {
			return clierrors.InvalidValueArgumentError("--"+recordVideoMaxDurationFlagName, maxDurationValue, "integer")
		}
	}
	if maxDuration < seconds {
		return recordVideoArgumentError(
			"--"+tooldocs.RecordVideoSecondsFlagName,
			fmt.Sprintf("--seconds %d is longer than --max-duration-seconds %d; the recording would stop before the one-shot does.",
				seconds, maxDuration),
			"Raise --max-duration-seconds to at least --seconds.",
		)
	}
	return nil
}

func findRecordVideoActionAndMaxDuration(rest []string) (string, string, error) {
	action := ""
	maxDuration := ""
	for index := 0; index < len(rest); index++ {
		arg := rest[index]
		if !isPausePointFlag(arg, recordVideoActionFlagName) && !isPausePointFlag(arg, recordVideoMaxDurationFlagName) {
			continue
		}
		name, value, consumedNext, err := clicore.ParseFlagValue(arg, rest, index)
		if err != nil {
			return "", "", err
		}
		if name == recordVideoActionFlagName {
			action = value
		} else {
			maxDuration = value
		}
		if consumedNext {
			index++
		}
	}
	return action, maxDuration, nil
}

// parseRecordVideoTriggerCommand splits a one-shot --trigger value with the checks every trigger
// shares, then applies record-video's own rules.
func parseRecordVideoTriggerCommand(value string) (string, []string, error) {
	return parseTriggerCommandValue(tooldocs.RecordVideoCommandName, value, validateRecordVideoTrigger)
}

// validateRecordVideoTrigger rejects triggers that cannot produce anything worth recording. Unlike
// pause-point, a pause-point wait is a legitimate trigger here: the recording runs on Editor
// updates, independent of the wait.
func validateRecordVideoTrigger(command string, triggerCommand string, triggerArgs []string) error {
	if triggerCommand == tooldocs.RecordVideoCommandName {
		return recordVideoArgumentError(
			"--"+tooldocs.RecordVideoTriggerFlagName,
			"--trigger cannot run record-video inside a one-shot recording.",
			"Pass a command that performs an action, for example simulate-keyboard.",
		)
	}
	if triggerCommand != pausePointEnableCommandName {
		return nil
	}
	if !containsToken(triggerArgs, pausePointEnableAwaitFlag) {
		return recordVideoArgumentError(
			"--"+tooldocs.RecordVideoTriggerFlagName,
			"--trigger with enable-pause-point must include --await; without it the command returns before anything happens.",
			"Add --await to the enable-pause-point trigger.",
		)
	}
	if !strings.EqualFold(findTokenFlagValue(triggerArgs, pausePointModeFlagName), pausePointTraceMode) {
		return recordVideoArgumentError(
			"--"+tooldocs.RecordVideoTriggerFlagName,
			"--trigger with enable-pause-point --await must use --mode trace; other modes pause Play Mode and the recording keeps showing the same frame. Add --mode trace.",
			"Add --mode trace to the enable-pause-point trigger.",
		)
	}
	return nil
}

func containsToken(tokens []string, want string) bool {
	for _, token := range tokens {
		if token == want {
			return true
		}
	}
	return false
}

// findTokenFlagValue reads `--name value` or `--name=value` from trigger tokens, or "" when absent.
func findTokenFlagValue(tokens []string, name string) string {
	flag := "--" + name
	for index, token := range tokens {
		if strings.HasPrefix(token, flag+"=") {
			return strings.TrimPrefix(token, flag+"=")
		}
		if token == flag && index+1 < len(tokens) {
			return tokens[index+1]
		}
	}
	return ""
}

func recordVideoArgumentError(option string, message string, nextAction string) *clierrors.ArgumentError {
	return &clierrors.ArgumentError{
		Message:     message,
		Option:      option,
		Command:     tooldocs.RecordVideoCommandName,
		NextActions: []string{nextAction},
	}
}
