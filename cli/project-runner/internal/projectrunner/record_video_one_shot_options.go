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
	recordVideoMaxDurationFlagName       = "max-duration-seconds"
)

var validateRecordVideoTrigger = oneShotTriggerValidator(
	"a one-shot recording", "the recording keeps showing the same frame")

// recordVideoOneShotOptions is what the one-shot needs from the CLI-only flags. oneShot is false
// when neither --seconds nor --trigger was given, and the command then passes through untouched.
type recordVideoOneShotOptions struct {
	oneShot    bool
	seconds    int
	hasTrigger bool
	trigger    oneShotTrigger
	// leadSeconds is how long to record before the trigger runs; zero without a trigger.
	leadSeconds float64
}

// parseRecordVideoOneShotOptions pulls --seconds and --trigger out of record-video's arguments and
// returns the rest for Unity. Without either flag it checks nothing, so a plain record-video call
// keeps reporting its own argument errors exactly as before.
func parseRecordVideoOneShotOptions(args []string) (recordVideoOneShotOptions, []string, error) {
	rest, values, err := extractOneShotFlags(args,
		tooldocs.RecordVideoSecondsFlagName, tooldocs.RecordVideoTriggerFlagName, tooldocs.RecordVideoLeadFlagName)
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
		seconds, err := parseOneShotSeconds(tooldocs.RecordVideoCommandName, tooldocs.RecordVideoSecondsFlagName, secondsValue,
			[2]int{recordVideoOneShotMinSeconds, recordVideoOneShotMaxSeconds})
		if err != nil {
			return recordVideoOneShotOptions{}, nil, err
		}
		options.seconds = seconds
	}
	if triggerValue != "" {
		triggerCommand, triggerArgs, err := parseTriggerCommandValue(
			tooldocs.RecordVideoCommandName, triggerValue, validateRecordVideoTrigger)
		if err != nil {
			return recordVideoOneShotOptions{}, nil, err
		}
		options.hasTrigger = true
		options.trigger = oneShotTrigger{command: triggerCommand, args: triggerArgs}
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

// validateRecordVideoOneShotAgainstRest checks the one-shot against the options Unity will see:
// only a start can be a one-shot, and the recording's own safety limit must outlast the wait.
func validateRecordVideoOneShotAgainstRest(seconds int, rest []string) error {
	action, maxDurationValue, err := findRecordVideoActionAndMaxDuration(rest)
	if err != nil {
		return err
	}
	if action != "" && !strings.EqualFold(action, oneShotStartAction) {
		return recordVideoArgumentError(
			"--"+oneShotActionFlagName,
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
		if !isPausePointFlag(arg, oneShotActionFlagName) && !isPausePointFlag(arg, recordVideoMaxDurationFlagName) {
			continue
		}
		name, value, consumedNext, err := clicore.ParseFlagValue(arg, rest, index)
		if err != nil {
			return "", "", err
		}
		if name == oneShotActionFlagName {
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

func recordVideoArgumentError(option string, message string, nextAction string) *clierrors.ArgumentError {
	return oneShotArgumentError(tooldocs.RecordVideoCommandName, option, message, nextAction)
}
