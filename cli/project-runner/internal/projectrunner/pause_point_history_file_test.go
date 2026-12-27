package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

const historyTestMarkerID = "Assets/Scripts/Enemy.cs:42"

// historyTestHit is one kept hit whose variables tell which hit they came from.
func historyTestHit(sequence int) pausePointCapturedHistoryFrame {
	return pausePointCapturedHistoryFrame{
		HitSequence:       sequence,
		FrameCount:        sequence * 10,
		CapturedVariables: historyTestVariables(sequence),
		CallerFrames:      []pausePointCallerFrame{},
	}
}

func historyTestVariables(sequence int) []pausePointCapturedVariable {
	return []pausePointCapturedVariable{
		{Name: "speed", Scope: "Local", TypeName: "System.Int32", Value: pausePointVariableValue(fmt.Sprint(sequence))},
		{Name: "target", Scope: "Field", TypeName: "List<Enemy>", Value: pausePointVariableValue("<none>")},
	}
}

// stubPausePointHits makes Unity answer for a trace marker whose kept hits are the given ones, oldest
// first and the latest included, as Unity sends them.
func stubPausePointHits(t *testing.T, sequences ...int) {
	t.Helper()

	originalQuery := queryPausePointStatus
	t.Cleanup(func() {
		queryPausePointStatus = originalQuery
	})
	queryPausePointStatus = func(
		ctx context.Context,
		connection unityipc.Connection,
		id string,
	) (pausePointStatusResponse, error) {
		return historyTestAnswer(sequences...), nil
	}
}

func historyTestAnswer(sequences ...int) pausePointStatusResponse {
	answer := pausePointStatusResponse{
		Success:     true,
		Id:          historyTestMarkerID,
		Status:      pausePointStatusEnabled,
		IsEnabled:   true,
		Mode:        pausePointModeTrace,
		EditorState: pausePointEditorState{IsPlaying: true},
	}
	if len(sequences) == 0 {
		return answer
	}
	latest := sequences[len(sequences)-1]
	answer.Status = pausePointStatusHit
	answer.IsHit = true
	answer.HitCount = latest
	answer.HistoryDroppedCount = latest - len(sequences)
	answer.LastHitSequence = latest
	answer.CapturedVariables = historyTestVariables(latest)
	for _, sequence := range sequences {
		answer.CapturedVariableHistory = append(answer.CapturedVariableHistory, historyTestHit(sequence))
	}
	return answer
}

// runPausePointStatusIn runs pause-point-status against the project in projectRoot and returns its
// answer, and the names of the fields it has.
func runPausePointStatusIn(t *testing.T, projectRoot string, args ...string) (pausePointStatusResponse, map[string]json.RawMessage) {
	t.Helper()

	return runPausePointCommandForAnswer(t, func(stdout io.Writer, stderr io.Writer) int {
		return runPausePointStatusCommand(
			context.Background(),
			unityipc.Connection{ProjectRoot: projectRoot},
			append([]string{"--id", historyTestMarkerID}, args...),
			stdout,
			stderr)
	})
}

func runPausePointCommandForAnswer(
	t *testing.T,
	run func(stdout io.Writer, stderr io.Writer) int,
) (pausePointStatusResponse, map[string]json.RawMessage) {
	t.Helper()

	var stdout bytes.Buffer
	var stderr bytes.Buffer
	if code := run(&stdout, &stderr); code != 0 {
		t.Fatalf("expected success, got %d: %s%s", code, stdout.String(), stderr.String())
	}
	var answer pausePointStatusResponse
	fields := map[string]json.RawMessage{}
	if err := json.Unmarshal(stdout.Bytes(), &answer); err != nil {
		t.Fatalf("stdout is not valid JSON: %v\n%s", err, stdout.String())
	}
	if err := json.Unmarshal(stdout.Bytes(), &fields); err != nil {
		t.Fatalf("stdout is not a JSON object: %v\n%s", err, stdout.String())
	}
	return answer, fields
}

func assertNoAnswerField(t *testing.T, fields map[string]json.RawMessage, names ...string) {
	t.Helper()

	for _, name := range names {
		if value, ok := fields[name]; ok {
			t.Errorf("the answer must not have %s: %s", name, value)
		}
	}
}

func readPausePointHistoryFile(t *testing.T, path string) ([]pausePointCapturedHistoryFrame, string) {
	t.Helper()

	content, err := os.ReadFile(path)
	if err != nil {
		t.Fatalf("cannot read the history file: %v", err)
	}
	var hits []pausePointCapturedHistoryFrame
	if err := json.Unmarshal(content, &hits); err != nil {
		t.Fatalf("the history file is not a JSON array of hits: %v\n%s", err, content)
	}
	return hits, string(content)
}

func assertHistoryFileHits(t *testing.T, path string, wantSequences ...int) {
	t.Helper()

	hits, _ := readPausePointHistoryFile(t, path)
	got := []string{}
	for _, hit := range hits {
		if len(hit.CapturedVariables) == 0 || hit.CapturedVariables[0].Value == nil {
			t.Fatalf("hit %d has no values: %#v", hit.HitSequence, hit)
		}
		got = append(got, fmt.Sprintf("%d=%s", hit.HitSequence, *hit.CapturedVariables[0].Value))
	}
	want := []string{}
	for _, sequence := range wantSequences {
		want = append(want, fmt.Sprintf("%d=%d", sequence, sequence))
	}
	if strings.Join(got, " ") != strings.Join(want, " ") {
		t.Errorf("hits in the file: got %v, want %v", got, want)
	}
}

func pausePointHistoryDirectoryIn(projectRoot string) string {
	return filepath.Join(projectRoot, ".uloop", "outputs", "PausePointHistory")
}

// hitAnswerCommands lists every command that answers with a hit marker's status.
func hitAnswerCommands(mode pausePointCapturedVariablesMode) map[string]func(unityipc.Connection, io.Writer, io.Writer) int {
	waitOptions := waitForPausePointOptions{
		id:                    historyTestMarkerID,
		timeoutSeconds:        1,
		timeout:               time.Second,
		capturedVariablesMode: mode,
	}
	return map[string]func(unityipc.Connection, io.Writer, io.Writer) int{
		"pause-point-status": func(connection unityipc.Connection, stdout io.Writer, stderr io.Writer) int {
			args := []string{"--id", historyTestMarkerID, "--captured-variables", string(mode)}
			return runPausePointStatusCommand(context.Background(), connection, args, stdout, stderr)
		},
		"await-pause-point": func(connection unityipc.Connection, stdout io.Writer, stderr io.Writer) int {
			return runWaitForPausePoint(context.Background(), connection, waitOptions, stdout, stderr)
		},
		"enable-pause-point --await": func(connection unityipc.Connection, stdout io.Writer, stderr io.Writer) int {
			return runPausePointWaitAfterEnable(
				context.Background(), connection, waitOptions, enablePausePointPropagatedFields{}, stdout, stderr)
		},
	}
}

// stubPausePointHitDuringWait makes Unity answer the first question with the hits a trace marker has
// before a wait, which returns only on a newer one, and later questions with one hit more. A command
// that does not wait asks once and gets the later answer.
func stubPausePointHitDuringWait(t *testing.T, waits bool) {
	t.Helper()

	stubPausePointHits(t, 5, 6, 7)
	laterAnswer := queryPausePointStatus
	isFirst := true
	queryPausePointStatus = func(
		ctx context.Context,
		connection unityipc.Connection,
		id string,
	) (pausePointStatusResponse, error) {
		if waits && isFirst {
			isFirst = false
			return historyTestAnswer(5, 6), nil
		}
		return laterAnswer(ctx, connection, id)
	}
}

// Verifies every command that answers for a hit marker keeps the answer to the latest hit and the
// counts, and writes all kept hits, oldest first and the latest included, to the file it names.
func TestPausePointAnswersMoveTheHistoryToAFile(t *testing.T) {
	stubPausePointMatchingLogs(t, nil)
	for name, run := range hitAnswerCommands(pausePointCapturedVariablesModeFull) {
		t.Run(name, func(t *testing.T) {
			projectRoot := t.TempDir()
			stubPausePointHitDuringWait(t, name != "pause-point-status")

			answer, fields := runPausePointCommandForAnswer(t, func(stdout io.Writer, stderr io.Writer) int {
				return run(unityipc.Connection{ProjectRoot: projectRoot}, stdout, stderr)
			})

			assertNoAnswerField(t, fields, "CapturedVariableHistory")
			if answer.HitCount != 7 || *answer.CapturedVariables[0].Value != "7" {
				t.Errorf("the answer must keep the count and the latest hit: %#v", answer)
			}
			if filepath.Dir(answer.CapturedVariableHistoryPath) != pausePointHistoryDirectoryIn(projectRoot) {
				t.Fatalf("unexpected history path: %q", answer.CapturedVariableHistoryPath)
			}
			if answer.CapturedVariableHistoryNote != pausePointHistoryFileNote {
				t.Errorf("unexpected note: %q", answer.CapturedVariableHistoryNote)
			}
			assertHistoryFileHits(t, answer.CapturedVariableHistoryPath, 5, 6, 7)
		})
	}
}

// Verifies the file can be read a line at a time: every hit has a line of its own, and a type name
// such as List<Enemy> stands in it as it is.
func TestPausePointHistoryFileHasOneHitPerLine(t *testing.T) {
	stubPausePointHits(t, 5, 6, 7)

	answer, _ := runPausePointStatusIn(t, t.TempDir())

	_, content := readPausePointHistoryFile(t, answer.CapturedVariableHistoryPath)
	lines := strings.Split(strings.TrimSpace(content), "\n")
	if len(lines) != 5 || lines[0] != "[" || lines[4] != "]" {
		t.Fatalf("expected the three hits between two bracket lines:\n%s", content)
	}
	for index, line := range lines[1:4] {
		var hit pausePointCapturedHistoryFrame
		if err := json.Unmarshal([]byte(strings.TrimSuffix(line, ",")), &hit); err != nil || hit.HitSequence != 5+index {
			t.Errorf("line %d is not hit %d (%v): %s", index+2, 5+index, err, line)
		}
		if !strings.Contains(line, `"List<Enemy>"`) {
			t.Errorf("the type name must stand as it is: %s", line)
		}
	}
}

// Verifies an answer without a hit before the latest one names no file and writes none, because
// CapturedVariables already holds all there is.
func TestPausePointAnswerWithoutEarlierHitsWritesNoFile(t *testing.T) {
	for name, sequences := range map[string][]int{"no hit": {}, "one hit": {1}} {
		t.Run(name, func(t *testing.T) {
			projectRoot := t.TempDir()
			stubPausePointHits(t, sequences...)

			_, fields := runPausePointStatusIn(t, projectRoot)

			assertNoAnswerField(t, fields,
				"CapturedVariableHistory", "CapturedVariableHistoryPath", "CapturedVariableHistoryNote")
			assertNoPausePointHistoryDirectory(t, projectRoot)
		})
	}
}

func assertNoPausePointHistoryDirectory(t *testing.T, projectRoot string) {
	t.Helper()

	if _, err := os.Stat(pausePointHistoryDirectoryIn(projectRoot)); !os.IsNotExist(err) {
		t.Errorf("no history directory may exist: %v", err)
	}
}

// Verifies --captured-variable-names narrows the file as well, so a caller that asked for one variable
// can read its values over time without the others.
func TestPausePointHistoryFileFollowsTheRequestedNames(t *testing.T) {
	stubPausePointHits(t, 5, 6)

	answer, _ := runPausePointStatusIn(t, t.TempDir(), "--captured-variable-names", "speed")

	hits, _ := readPausePointHistoryFile(t, answer.CapturedVariableHistoryPath)
	for _, hit := range hits {
		if len(hit.CapturedVariables) != 1 || hit.CapturedVariables[0].Name != "speed" {
			t.Errorf("hit %d must hold only speed: %#v", hit.HitSequence, hit.CapturedVariables)
		}
	}
}

// Verifies --captured-variables names shortens the answer only: the file still has the values, so the
// caller does not have to ask again for them.
func TestPausePointHistoryFileKeepsTheValuesInNamesMode(t *testing.T) {
	stubPausePointHits(t, 5, 6)

	answer, fields := runPausePointStatusIn(t, t.TempDir(), "--captured-variables", "names")

	if strings.Contains(string(fields["CapturedVariables"]), `"Value"`) {
		t.Errorf("the answer must leave the values out: %s", fields["CapturedVariables"])
	}
	if len(answer.CapturedVariables) != 2 || answer.CapturedVariables[0].Name != "speed" ||
		answer.CapturedVariables[0].TypeName != "System.Int32" {
		t.Errorf("the answer must keep the names and types: %#v", answer.CapturedVariables)
	}
	assertHistoryFileHits(t, answer.CapturedVariableHistoryPath, 5, 6)
}

// projectRootWithoutOutputs is a project in which no output can be written: .uloop is a file there.
func projectRootWithoutOutputs(t *testing.T) string {
	t.Helper()

	projectRoot := t.TempDir()
	if err := os.WriteFile(filepath.Join(projectRoot, ".uloop"), nil, 0o644); err != nil {
		t.Fatal(err)
	}
	return projectRoot
}

// Verifies a history that cannot be written stays in the answer, without repeating the latest hit, and
// that a warning says why.
func TestPausePointHistoryStaysInTheAnswerWhenItCannotBeWritten(t *testing.T) {
	stubPausePointHits(t, 5, 6, 7)

	answer, fields := runPausePointStatusIn(t, projectRootWithoutOutputs(t))

	assertNoAnswerField(t, fields, "CapturedVariableHistoryPath", "CapturedVariableHistoryNote")
	if len(answer.CapturedVariableHistory) != 2 || answer.CapturedVariableHistory[1].HitSequence != 6 {
		t.Errorf("the hits before the latest one must stay: %#v", answer.CapturedVariableHistory)
	}
	if len(answer.Warnings) != 1 || !strings.Contains(answer.Warnings[0], "could not be written") {
		t.Errorf("a warning must say why: %#v", answer.Warnings)
	}
}

// Verifies --captured-variables names leaves the values out of a history that stays in the answer too.
func TestPausePointHistoryInTheAnswerFollowsNamesMode(t *testing.T) {
	stubPausePointHits(t, 5, 6)

	_, fields := runPausePointStatusIn(t, projectRootWithoutOutputs(t), "--captured-variables", "names")

	history := string(fields["CapturedVariableHistory"])
	if !strings.Contains(history, `"Name":"speed"`) || strings.Contains(history, `"Value"`) {
		t.Errorf("the history must have the names without the values: %s", history)
	}
}

// runClearPausePointIn runs clear-pause-point against a Unity that kept the given hits, oldest first, and
// returns its answer and the names of the fields it has, in order.
func runClearPausePointIn(t *testing.T, projectRoot string, sequences ...int) (pausePointStatusResponse, string) {
	t.Helper()

	history, err := json.Marshal(historyTestAnswer(sequences...).CapturedVariableHistory)
	if err != nil {
		t.Fatal(err)
	}
	server := startFakeUnityResultServer(t, projectRoot, pausePointClearCommandName, fmt.Sprintf(
		`{"ClearedCount":1,"Id":%q,"CapturedVariableHistory":%s,"LastHitSequence":%d,"Message":"cleared","Success":true}`,
		historyTestMarkerID, history, sequences[len(sequences)-1]))

	var stdout, stderr bytes.Buffer
	code := runTool(
		context.Background(), server.connection, pausePointClearCommandName, map[string]any{}, &stdout, &stderr)

	if code != 0 {
		t.Fatalf("expected success, got %d: %s%s", code, stdout.String(), stderr.String())
	}
	names, err := collectTopLevelJSONObjectKeys(stdout.Bytes())
	if err != nil {
		t.Fatalf("stdout is not a JSON object: %v\n%s", err, stdout.String())
	}
	var answer pausePointStatusResponse
	if err := json.Unmarshal(stdout.Bytes(), &answer); err != nil {
		t.Fatal(err)
	}
	return answer, strings.Join(names, " ")
}

// Verifies clear-pause-point, whose answer Unity writes, hands its history to a file too and leaves the
// rest of the answer as Unity wrote it, order included. After a single hit it has nothing to hand over.
func TestClearPausePointMovesTheHistoryToAFile(t *testing.T) {
	const untouchedFields = "ClearedCount Id LastHitSequence Message Success"

	answer, fields := runClearPausePointIn(t, t.TempDir(), 5, 6)

	if want := untouchedFields + " CapturedVariableHistoryNote CapturedVariableHistoryPath"; fields != want {
		t.Fatalf("fields after two hits:\n got %s\nwant %s", fields, want)
	}
	assertHistoryFileHits(t, answer.CapturedVariableHistoryPath, 5, 6)

	if _, fields = runClearPausePointIn(t, t.TempDir(), 6); fields != untouchedFields {
		t.Errorf("fields after a single hit:\n got %s\nwant %s", fields, untouchedFields)
	}
}

// Verifies clear-pause-point keeps every hit in its answer when the file cannot be written, and that its
// message points at the warning that says why.
func TestClearPausePointKeepsTheHistoryItCannotWrite(t *testing.T) {
	answer, _ := runClearPausePointIn(t, projectRootWithoutOutputs(t), 5, 6)

	if len(answer.CapturedVariableHistory) != 2 || answer.CapturedVariableHistory[1].HitSequence != 6 {
		t.Errorf("every hit must stay in the answer: %#v", answer.CapturedVariableHistory)
	}
	if len(answer.Warnings) != 1 || answer.Message != "cleared 1 warning(s). See Warnings." {
		t.Errorf("a warning must say why: %q %#v", answer.Message, answer.Warnings)
	}
}

// Verifies the directory keeps the newest files only, like the Editor's other output directories, and
// that files of another kind are left alone. The project's name has characters that a file pattern
// would read as a set.
func TestPausePointHistoryKeepsTheNewestFiles(t *testing.T) {
	projectRoot := filepath.Join(t.TempDir(), "Game [dev]")
	directory := pausePointHistoryDirectoryIn(projectRoot)
	if err := os.MkdirAll(directory, 0o755); err != nil {
		t.Fatal(err)
	}
	longAgo := time.Now().Add(-time.Hour)
	for index := range 25 {
		for _, extension := range []string{"json", "txt"} {
			path := filepath.Join(directory, fmt.Sprintf("old_%02d.%s", index, extension))
			if err := os.WriteFile(path, nil, 0o644); err != nil {
				t.Fatal(err)
			}
			modified := longAgo.Add(time.Duration(index) * time.Second)
			if err := os.Chtimes(path, modified, modified); err != nil {
				t.Fatal(err)
			}
		}
	}
	stubPausePointHits(t, 5, 6)

	answer, _ := runPausePointStatusIn(t, projectRoot)

	entries, err := os.ReadDir(directory)
	if err != nil {
		t.Fatal(err)
	}
	kept := map[string]int{}
	for _, entry := range entries {
		kept[filepath.Ext(entry.Name())]++
	}
	if kept[".json"] != 20 || kept[".txt"] != 25 {
		t.Errorf("expected 20 history files and 25 others, got %v", kept)
	}
	if _, err := os.Stat(answer.CapturedVariableHistoryPath); err != nil {
		t.Errorf("the file just written must stay: %v", err)
	}
	if _, err := os.Stat(filepath.Join(directory, "old_05.json")); !os.IsNotExist(err) {
		t.Errorf("the oldest files must go first: %v", err)
	}
	if _, err := os.Stat(filepath.Join(directory, "old_06.json")); err != nil {
		t.Errorf("a newer file must stay: %v", err)
	}
}

// Verifies the file is named after the marker and the moment, and that no marker id can lead out of
// the directory or hold a character a file system refuses.
func TestPausePointHistoryFileName(t *testing.T) {
	now := time.Date(2030, time.January, 2, 3, 4, 5, 67_000_000, time.UTC)
	for id, want := range map[string]string{
		"Assets/Scripts/Enemy.cs:42":     "Enemy.cs_42_20300102_030405_067.json",
		`Assets\Scripts\Enemy.cs:42`:     "Enemy.cs_42_20300102_030405_067.json",
		"jump":                           "jump_20300102_030405_067.json",
		"../..":                          ".._20300102_030405_067.json",
		"a<b>|c?*\"\n":                   "a_b__c_____20300102_030405_067.json",
		"":                               "pause-point_20300102_030405_067.json",
		strings.Repeat("a", 200) + ":10": strings.Repeat("a", 57) + "_10_20300102_030405_067.json",
	} {
		if got := pausePointHistoryFileName(id, now); got != want {
			t.Errorf("file name of %q: got %q, want %q", id, got, want)
		}
	}
}
