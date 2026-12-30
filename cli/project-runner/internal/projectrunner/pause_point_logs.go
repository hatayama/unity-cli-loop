package projectrunner

import (
	"context"
	"encoding/json"
	"strings"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const (
	pausePointDefaultLogsMaxCount = 10
	pausePointGetLogsCommandName  = "get-logs"
)

// Injectable so tests can simulate Unity log responses without an Editor.
var fetchMatchingLogs = fetchMatchingLogsFromUnity

type pausePointMatchingLog struct {
	Type    string `json:"Type"`
	Message string `json:"Message"`
	// Count is how many times in a row the log came. Unity leaves it out for a log that came once.
	Count      int    `json:"Count,omitempty"`
	StackTrace string `json:"StackTrace"`
}

type pausePointMatchingLogsResult struct {
	SearchText        string                  `json:"SearchText"`
	TotalCount        int                     `json:"TotalCount"`
	DisplayedCount    int                     `json:"DisplayedCount"`
	LogType           string                  `json:"LogType"`
	MaxCount          int                     `json:"MaxCount"`
	IncludeStackTrace bool                    `json:"IncludeStackTrace"`
	Logs              []pausePointMatchingLog `json:"Logs"`
}

// pausePointWaitResult extends the hit response with marker-matching logs so agents do not need a
// separate get-logs call while Unity is paused. Warning and Warnings come from the embedded status
// response: buildPausePointHitPayload folds every CLI-side and enable-time warning into that one
// aggregate, so this type deliberately adds no warning channel of its own.
type pausePointWaitResult struct {
	pausePointStatusResponse
	MatchingLogs []pausePointMatchingLog `json:"MatchingLogs"`

	// Expectations and AllExpectationsPassed are populated only when --expect was passed, so a
	// caller that never used --expect sees neither field rather than a vacuous
	// "AllExpectationsPassed":true with no Expectations behind it. AllExpectationsPassed is a
	// pointer so omitempty can distinguish "no --expect given" (nil, omitted) from "the given
	// expectations failed" (non-nil false, still emitted).
	Expectations          []pausePointExpectationResult `json:"Expectations,omitempty"`
	AllExpectationsPassed *bool                         `json:"AllExpectationsPassed,omitempty"`
}

// pausePointHitPayloadInputs gathers everything a hit payload is built from. Both hit paths
// (await-pause-point and enable-pause-point --await) share one builder because they had drifted
// apart before: a field added to one silently stayed missing from the other.
type pausePointHitPayloadInputs struct {
	response pausePointStatusResponse

	// logs / logsErr come straight from fetchMatchingLogs. A failed fetch omits MatchingLogs
	// entirely rather than emitting an empty array, so "empty array" keeps meaning "the fetch
	// succeeded and nothing matched".
	logs    pausePointMatchingLogsResult
	logsErr error

	// enableTimeWarnings carries the enable-pause-point patch diagnostics, already prefixed for
	// reading next to hit-time warnings. Empty on plain await.
	enableTimeWarnings []string

	triggerResult       *pausePointTriggerResult
	awaitedPausePointID string
	expectations        []pausePointExpectationResult
}

// buildPausePointHitPayload assembles the JSON payload for a hit, folding the CLI-side diagnosis
// (trigger outcome, warnings, --expect verdicts) into the Unity response.
func buildPausePointHitPayload(inputs pausePointHitPayloadInputs) any {
	response := inputs.response
	response.TriggerFailed = pausePointTriggerFailedPointer(inputs.triggerResult)
	response = applyPausePointWarnings(response, buildPausePointHitWarnings(inputs, response.HitCount)...)
	response = applyPausePointMessagePointers(response)

	if inputs.logsErr != nil {
		// Best-effort: a failed log fetch must not also drop the CLI-side evidence — the warnings
		// or the --expect results, which are the only evidence left in this branch. MatchingLogs is
		// omitted entirely rather than emitted empty, so "empty array" keeps meaning "the fetch
		// succeeded and nothing matched".
		return struct {
			pausePointStatusResponse
			Expectations          []pausePointExpectationResult `json:"Expectations,omitempty"`
			AllExpectationsPassed *bool                         `json:"AllExpectationsPassed,omitempty"`
		}{
			pausePointStatusResponse: response,
			Expectations:             inputs.expectations,
			AllExpectationsPassed:    pausePointAllExpectationsPassedPointer(inputs.expectations),
		}
	}

	return pausePointWaitResult{
		pausePointStatusResponse: response,
		MatchingLogs:             inputs.logs.Logs,
		Expectations:             inputs.expectations,
		AllExpectationsPassed:    pausePointAllExpectationsPassedPointer(inputs.expectations),
	}
}

// buildPausePointHitWarnings lists the CLI-side warnings for a hit in reading order: what the logs
// say about this hit, then what the trigger and --expect did, then the enable-time diagnostics.
func buildPausePointHitWarnings(inputs pausePointHitPayloadInputs, hitCount int) []string {
	warnings := []string{}
	if inputs.logsErr == nil {
		warnings = append(warnings, buildPausePointLogWarnings(inputs.logs, hitCount)...)
	}

	warnings = append(
		warnings,
		pausePointTriggerRefusalWarning(inputs.triggerResult, inputs.awaitedPausePointID),
		buildPausePointExpectNotFoundWarning(inputs.expectations),
	)
	return append(warnings, inputs.enableTimeWarnings...)
}

// pausePointAllExpectationsPassedPointer returns nil when no --expect was given, and otherwise
// a pointer to whether every expectation passed.
func pausePointAllExpectationsPassedPointer(results []pausePointExpectationResult) *bool {
	if results == nil {
		return nil
	}
	passed := allPausePointExpectationsPassed(results)
	return &passed
}

type pausePointGetLogsResponse struct {
	Success           bool                    `json:"Success"`
	Message           string                  `json:"Message,omitempty"`
	TotalCount        int                     `json:"TotalCount"`
	DisplayedCount    int                     `json:"DisplayedCount"`
	Next              string                  `json:"Next"`
	LogType           string                  `json:"LogType"`
	MaxCount          int                     `json:"MaxCount"`
	SearchText        string                  `json:"SearchText"`
	IncludeStackTrace bool                    `json:"IncludeStackTrace"`
	Logs              []pausePointMatchingLog `json:"Logs"`
}

func fetchMatchingLogsFromUnity(
	ctx context.Context,
	connection unityipc.Connection,
	searchText string,
	maxCount int,
) (pausePointMatchingLogsResult, error) {
	probeContext, cancel := context.WithTimeout(ctx, pausePointStatusProbeTimeout)
	defer cancel()

	result, err := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(
		probeContext,
		pausePointGetLogsCommandName,
		map[string]any{
			"SearchText": searchText,
			"MaxCount":   maxCount,
		},
	)
	if err != nil {
		return pausePointMatchingLogsResult{}, err
	}

	noteSavedEdits(ctx, result)
	response := pausePointGetLogsResponse{}
	if err := json.Unmarshal(result, &response); err != nil {
		return pausePointMatchingLogsResult{}, err
	}
	if response.Logs == nil {
		response.Logs = []pausePointMatchingLog{}
	}
	if response.SearchText == "" {
		response.SearchText = searchText
	}
	if response.MaxCount == 0 {
		response.MaxCount = maxCount
	}
	returnedLogCount := countMatchingLogs(response.Logs)
	if response.DisplayedCount == 0 {
		response.DisplayedCount = returnedLogCount
	}
	response.TotalCount = max(response.TotalCount, returnedLogCount)

	return pausePointMatchingLogsResult{
		SearchText:        response.SearchText,
		TotalCount:        response.TotalCount,
		DisplayedCount:    response.DisplayedCount,
		LogType:           response.LogType,
		MaxCount:          response.MaxCount,
		IncludeStackTrace: response.IncludeStackTrace,
		Logs:              response.Logs,
	}, nil
}

// countMatchingLogs counts the logs behind the entries, because Unity joins a log that came several times in a row.
func countMatchingLogs(entries []pausePointMatchingLog) int {
	count := 0
	for _, entry := range entries {
		count += max(entry.Count, 1)
	}
	return count
}

// buildPausePointLogWarnings lists what the matching logs say about this hit, one topic per entry.
// Why separate entries rather than one sentence-joined string: Warnings is counted, and a caller
// told "1 warning" while three independent doubts apply reads the evidence as narrower than it is.
func buildPausePointLogWarnings(logs pausePointMatchingLogsResult, hitCount int) []string {
	returnedLogCount := countMatchingLogs(logs.Logs)
	matchingLogCount := max(logs.TotalCount, returnedLogCount)

	warnings := []string{}
	if matchingLogCount > returnedLogCount {
		warnings = append(
			warnings,
			"Matching logs may be truncated by --matching-logs-max-count; increase the limit before treating this as complete evidence.")
	}
	if matchingLogCount > 1 {
		warnings = append(
			warnings,
			"Multiple matching logs were observed for this pause point id; inspect MatchingLogs before treating the scenario as single-fire evidence.")
	}
	if hitCount > 1 {
		warnings = append(
			warnings,
			"The pause point reports multiple hits; inspect the paused state before treating the scenario as single-fire evidence.")
	}
	return warnings
}

// buildPausePointWarning is the joined form for the timeout error envelope, whose Details.Warning
// is a single string rather than a counted list.
func buildPausePointWarning(logs pausePointMatchingLogsResult, hitCount int) string {
	return strings.Join(buildPausePointLogWarnings(logs, hitCount), " ")
}
