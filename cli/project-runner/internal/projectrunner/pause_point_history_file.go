package projectrunner

import (
	"bytes"
	"cmp"
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"regexp"
	"slices"
	"strings"
	"time"
)

const (
	// The same number of files the Editor keeps in each of its own output directories.
	pausePointHistoryMaxFiles = 20

	// A marker id can be any text. Its end tells two markers apart: the line number stands there.
	pausePointHistoryMaxMarkerNameLength = 60

	pausePointHistoryFileNote = "The file holds every kept hit, oldest first and one per line, the latest included. HitSequence numbers are shared by all pause points and restart after a domain reload, so they order hits but do not count them."

	pausePointHistoryNotWrittenWarningFormat = "The history could not be written to a file, so CapturedVariableHistory carries it: %v"
)

var pausePointHistoryUnsafeNameCharacters = regexp.MustCompile(`[^A-Za-z0-9._-]`)

// movePausePointHistoryToFile writes the hits Unity kept for a marker to a file and leaves only the
// file's path in the answer. Why: every kept hit repeats all its variables, so the history would make
// up nearly the whole answer, while most readers want the latest hit or the counts. The file holds the
// latest hit too, so that it can be read alone. Without a hit before the latest one nothing is written,
// because CapturedVariables already holds all there is. A history that cannot be written stays in the
// answer.
func movePausePointHistoryToFile(
	projectRoot string,
	response pausePointStatusResponse,
	now time.Time,
) pausePointStatusResponse {
	keptHits := response.CapturedVariableHistory
	earlierHits := pausePointHitsBeforeLatest(response)
	response.CapturedVariableHistory = nil
	if len(earlierHits) == 0 {
		return response
	}

	path, err := writePausePointHistoryFile(projectRoot, response.Id, keptHits, now)
	if err != nil {
		response.CapturedVariableHistory = earlierHits
		appendPausePointWarningToBothForms(
			&response, fmt.Sprintf(pausePointHistoryNotWrittenWarningFormat, err))
		return response
	}
	response.CapturedVariableHistoryPath = path
	response.CapturedVariableHistoryNote = pausePointHistoryFileNote
	return response
}

// moveClearedPausePointHistoryToFile does the same to the answer of clear-pause-point, which the runner
// otherwise passes on as Unity wrote it. That answer never has CapturedVariables, so a history that
// cannot be written stays in it whole. A single hit is left out here as well: pause-point-status still
// answers with it, because Unity keeps the hits of a cleared marker.
func moveClearedPausePointHistoryToFile(
	projectRoot string,
	answer json.RawMessage,
	now time.Time,
) json.RawMessage {
	var response pausePointStatusResponse
	if json.Unmarshal(answer, &response) != nil {
		return answer
	}
	response = movePausePointHistoryToFile(projectRoot, response, now)
	if len(response.CapturedVariableHistory) > 0 {
		return addResultFields(answer, map[string]any{
			"Message":  restatePausePointWarningCountMessage(response.Message, len(response.Warnings)),
			"Warning":  response.Warning,
			"Warnings": response.Warnings,
		})
	}

	answer = removeResultField(answer, "CapturedVariableHistory")
	if response.CapturedVariableHistoryPath == "" {
		return answer
	}
	return addResultFields(answer, map[string]any{
		"CapturedVariableHistoryPath": response.CapturedVariableHistoryPath,
		"CapturedVariableHistoryNote": response.CapturedVariableHistoryNote,
	})
}

// pausePointHitsBeforeLatest leaves out the latest hit, whose variables the answer already has in
// CapturedVariables.
func pausePointHitsBeforeLatest(response pausePointStatusResponse) []pausePointCapturedHistoryFrame {
	earlierHits := []pausePointCapturedHistoryFrame{}
	for _, hit := range response.CapturedVariableHistory {
		if hit.HitSequence != response.LastHitSequence {
			earlierHits = append(earlierHits, hit)
		}
	}
	return earlierHits
}

func writePausePointHistoryFile(
	projectRoot string,
	markerID string,
	hits []pausePointCapturedHistoryFrame,
	now time.Time,
) (string, error) {
	content, err := encodePausePointHistory(hits)
	if err != nil {
		return "", err
	}
	directory := filepath.Join(projectRoot, ".uloop", "outputs", "PausePointHistory")
	if err := os.MkdirAll(directory, 0o755); err != nil {
		return "", err
	}
	path := filepath.Join(directory, pausePointHistoryFileName(markerID, now))
	if err := os.WriteFile(path, content, 0o644); err != nil {
		return "", err
	}
	deleteOldestPausePointHistoryFiles(directory)
	return path, nil
}

// encodePausePointHistory writes the hits as a JSON array with one hit per line, so that a reader can
// take single hits with line tools as well as parse the whole file.
func encodePausePointHistory(hits []pausePointCapturedHistoryFrame) ([]byte, error) {
	lines := make([][]byte, len(hits))
	for index, hit := range hits {
		line, err := encodeResultValue(hit)
		if err != nil {
			return nil, err
		}
		lines[index] = line
	}
	return slices.Concat([]byte("[\n"), bytes.Join(lines, []byte(",\n")), []byte("\n]\n")), nil
}

// pausePointHistoryFileName names a file after the marker and the moment, in the form the Editor names
// its own output files.
func pausePointHistoryFileName(markerID string, now time.Time) string {
	name := markerID[strings.LastIndexAny(markerID, `/\`)+1:]
	name = pausePointHistoryUnsafeNameCharacters.ReplaceAllString(name, "_")
	if name == "" {
		name = "pause-point"
	}
	name = name[max(0, len(name)-pausePointHistoryMaxMarkerNameLength):]
	moment := strings.ReplaceAll(now.Format("20060102_150405.000"), ".", "_")
	return name + "_" + moment + ".json"
}

// deleteOldestPausePointHistoryFiles keeps the directory from growing without bound. A file that
// cannot be read or deleted stays: the answer is already complete without the clean-up.
func deleteOldestPausePointHistoryFiles(directory string) {
	// Why not filepath.Glob: it would read a project path such as "Game [dev]" as a pattern too.
	entries, err := os.ReadDir(directory)
	if err != nil {
		return
	}
	files := []os.FileInfo{}
	for _, entry := range entries {
		info, err := entry.Info()
		if err == nil && filepath.Ext(info.Name()) == ".json" {
			files = append(files, info)
		}
	}
	// The name decides between equal times, as it does for the Editor's own output files.
	slices.SortFunc(files, func(left os.FileInfo, right os.FileInfo) int {
		return cmp.Or(right.ModTime().Compare(left.ModTime()), strings.Compare(right.Name(), left.Name()))
	})
	for _, file := range files[min(len(files), pausePointHistoryMaxFiles):] {
		_ = os.Remove(filepath.Join(directory, file.Name()))
	}
}
