package projectrunner

import (
	"bytes"
	"context"
	"encoding/json"
	"testing"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

// Verifies the printed answer says what every answer of the command said once, and only what the last one said about
// scripts that are not live.
func TestSavedEditsNotes_WriteTo_SumsUpTheAnswers(t *testing.T) {
	cases := map[string]struct {
		answers []string
		printed string
		want    string
	}{
		"NothingSaid": {
			answers: []string{`{"Success":true}`, `{}`},
			printed: `{"Success":true,"Message":"List<int> & more"}`,
			want:    `{"Success":true,"Message":"List<int> & more"}`,
		},
		"SaidByAnAnswerThatIsNotPrinted": {
			answers: []string{`{"SavedEdits":{"Applied":["Assets/A.cs"],"Warnings":["w1"]}}`, `{}`},
			printed: `{"Success":true}`,
			want:    `{"Success":true,"SavedEdits":{"Applied":["Assets/A.cs"],"Warnings":["w1"]}}`,
		},
		"SaidOnceIsAddedUp": {
			answers: []string{
				`{"SavedEdits":{"Applied":["Assets/A.cs","Assets/B.cs"],"Warnings":["w1"]}}`,
				`{"SavedEdits":{"Applied":["Assets/A.cs"],"Warnings":["w2","w1"]}}`,
			},
			printed: `{"SavedEdits":{"Applied":["Assets/A.cs"],"Warnings":["w2","w1"]}}`,
			want:    `{"SavedEdits":{"Applied":["Assets/B.cs","Assets/A.cs"],"Warnings":["w2","w1"]}}`,
		},
		"OnlyTheLastStateCounts": {
			answers: []string{
				`{"SavedEdits":{"NotLive":[{"File":"Assets/A.cs","Reason":"r1"}],"Message":"m1"}}`,
				`{"SavedEdits":{"NotLive":[{"File":"Assets/B.cs","Reason":"r2"}],"NotLiveTotal":12}}`,
			},
			printed: `{}`,
			want:    `{"SavedEdits":{"NotLive":[{"File":"Assets/B.cs","Reason":"r2"}],"NotLiveTotal":12}}`,
		},
		"AStateThatEndedIsNotSaid": {
			answers: []string{
				`{"SavedEdits":{"NotLive":[{"File":"Assets/A.cs","Reason":"r1"}],"Message":"m1"}}`,
				`{"Success":true}`,
			},
			printed: `{"Success":true}`,
			want:    `{"Success":true}`,
		},
		"AppliedAndThenRefused": {
			answers: []string{
				`{"SavedEdits":{"Applied":["Assets/A.cs","Assets/B.cs"]}}`,
				`{"SavedEdits":{"NotLive":[{"File":"Assets/A.cs","Reason":"r"}]}}`,
			},
			printed: `{}`,
			want:    `{"SavedEdits":{"Applied":["Assets/B.cs"],"NotLive":[{"File":"Assets/A.cs","Reason":"r"}]}}`,
		},
		"UnlistedFilesStayCounted": {
			answers: []string{
				`{"SavedEdits":{"Applied":["Assets/A.cs"],"AppliedTotal":4}}`,
				`{"SavedEdits":{"Applied":["Assets/B.cs"]}}`,
			},
			printed: `{}`,
			want:    `{"SavedEdits":{"Applied":["Assets/A.cs","Assets/B.cs"],"AppliedTotal":5}}`,
		},
		"AnAnswerThatIsNoObjectSaysNothing": {
			answers: []string{`{"SavedEdits":{"Applied":["Assets/A.cs"]}}`, `"text"`},
			printed: `{}`,
			want:    `{"SavedEdits":{"Applied":["Assets/A.cs"]}}`,
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			notes := &savedEditsNotes{}
			for _, answer := range testCase.answers {
				notes.add(json.RawMessage(answer))
			}

			if got := string(notes.writeTo(json.RawMessage(testCase.printed))); got != testCase.want {
				t.Fatalf("got  %s\nwant %s", got, testCase.want)
			}
		})
	}
}

// Verifies a request that only its own command sees reports to the notes of that command, and to nobody without them.
func TestNoteSavedEdits_ReportsToTheNotesOfTheContext(t *testing.T) {
	answer := json.RawMessage(`{"SavedEdits":{"Applied":["Assets/A.cs"]}}`)
	noteSavedEdits(context.Background(), answer)
	ctx, notes := withSavedEditsNotes(context.Background())

	noteSavedEdits(ctx, answer)

	if got := string(notes.writeTo(json.RawMessage(`{}`))); got != string(answer) {
		t.Fatalf("got %s, want %s", got, answer)
	}
}

// Verifies the requests whose answers a pause point wait decodes and drops report to the notes of the command.
func TestPausePointRequests_NoteWhatTheirAnswersSayAboutSavedEdits(t *testing.T) {
	const applied = `{"Applied":["Assets/A.cs"]}`
	cases := map[string]func(ctx context.Context, connection unityipc.Connection) error{
		pausePointGetLogsCommandName: func(ctx context.Context, connection unityipc.Connection) error {
			_, err := fetchMatchingLogsFromUnity(ctx, connection, "jump", 10)
			return err
		},
		pausePointResumePlayCommandName: func(ctx context.Context, connection unityipc.Connection) error {
			_, err := sendControlPlayModeForPausePointFromUnity(ctx, connection, "Status")
			return err
		},
	}
	for command, send := range cases {
		t.Run(command, func(t *testing.T) {
			listener := newLoopbackIpcListener(t)
			serverErr := make(chan error, 1)
			go serveSingleIPCResponse(
				listener, command, make(chan map[string]any, 1), serverErr, `{"Success":true,"SavedEdits":`+applied+`}`)
			connection := unityipc.Connection{
				Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
				ProjectRoot: t.TempDir(),
			}
			ctx, notes := withSavedEditsNotes(context.Background())

			if err := send(ctx, connection); err != nil {
				t.Fatal(err)
			}

			requireSavedEdits(t, notes.writeTo(json.RawMessage(`{}`)), applied)
		})
	}
}

// Verifies the answer of a waited play mode change says what became of saved edits during the wait: the first answer
// and each poll take it from Unity, which says it only once.
func TestRunControlPlayModeWithStateWait_SaysWhatThePollsSaidAboutSavedEdits(t *testing.T) {
	originalPoll := controlPlayModeStatePoll
	controlPlayModeStatePoll = time.Millisecond
	t.Cleanup(func() { controlPlayModeStatePoll = originalPoll })
	listener := newLoopbackIpcListener(t)
	serverErr := make(chan error, 1)
	go serveControlPlayModeResponses(
		listener,
		make(chan map[string]any, 3),
		serverErr,
		[]string{
			`{"IsPlaying":true,"IsPaused":false,"Message":"Play mode paused","SavedEdits":{"Applied":["Assets/A.cs"]}}`,
			`{"IsPlaying":true,"IsPaused":false,"SavedEdits":{"Applied":["Assets/B.cs"]}}`,
			`{"IsPlaying":true,"IsPaused":true,"SavedEdits":{"NotLive":[{"File":"Assets/C.cs","Reason":"r"}]}}`,
		})
	connection := unityipc.Connection{
		Endpoint:    unityipc.Endpoint{Network: listener.Addr().Network(), Address: listener.Addr().String()},
		ProjectRoot: t.TempDir(),
	}
	var stdout, stderr bytes.Buffer

	code := runControlPlayModeWithStateWait(
		context.Background(),
		connection,
		map[string]any{controlPlayModeActionParam: "Pause", controlPlayModeTimeoutParam: 5},
		&stdout,
		&stderr)

	if code != 0 {
		t.Fatalf("failed with %d: %s", code, stderr.String())
	}
	requireSavedEdits(t, stdout.Bytes(),
		`{"Applied":["Assets/A.cs","Assets/B.cs"],"NotLive":[{"File":"Assets/C.cs","Reason":"r"}]}`)
}

// Verifies a hit of enable-pause-point --await says what Unity said about saved edits when the pause point was enabled
// and when the logs were read.
func TestRunEnablePausePointAndAwait_Hit_SaysWhatBecameOfSavedEdits(t *testing.T) {
	stubPausePointWaitAlwaysEnabled(t)
	stubEnablePausePointSends(t, []string{
		`{"Success":true,"Id":"jump","TimeoutSeconds":5,"SavedEdits":{"Applied":["Assets/A.cs"]}}`,
	}, []error{nil})
	queryPausePointStatus = func(context.Context, unityipc.Connection, string) (pausePointStatusResponse, error) {
		return pausePointStatusResponse{Id: "jump", Status: pausePointStatusHit, IsHit: true, HitCount: 1}, nil
	}
	fetchMatchingLogs = func(ctx context.Context, _ unityipc.Connection, _ string, _ int) (pausePointMatchingLogsResult, error) {
		noteSavedEdits(ctx, json.RawMessage(`{"SavedEdits":{"Applied":["Assets/B.cs"]}}`))
		return pausePointMatchingLogsResult{Logs: []pausePointMatchingLog{}}, nil
	}
	var stdout, stderr bytes.Buffer

	code := runEnablePausePointAndAwait(
		context.Background(),
		unityipc.Connection{ProjectRoot: t.TempDir()},
		map[string]any{"Id": "jump"},
		pausePointCapturedVariablesModeFull,
		nil, nil, "", nil, false,
		t.TempDir(),
		&stdout,
		&stderr,
	)

	if code != 0 {
		t.Fatalf("failed with %d: %s", code, stderr.String())
	}
	requireSavedEdits(t, stdout.Bytes(), `{"Applied":["Assets/A.cs","Assets/B.cs"]}`)
}

// Verifies a wait that no hit ends says which saved edits are not live: the game never reaches a line that it does not
// run yet. Both commands that wait say it.
func TestPausePointWaitTimeout_SaysWhichSavedEditsAreNotLive(t *testing.T) {
	const notLive = `{"NotLive":[{"File":"Assets/A.cs","Reason":"r"}]}`
	options := waitForPausePointOptions{id: "jump", timeoutSeconds: 1, timeout: 20 * time.Millisecond, markerJustEnabled: true}
	cases := map[string]func(ctx context.Context, connection unityipc.Connection, stdout *bytes.Buffer, stderr *bytes.Buffer) int{
		"await-pause-point": func(ctx context.Context, connection unityipc.Connection, stdout *bytes.Buffer, stderr *bytes.Buffer) int {
			return runWaitForPausePoint(ctx, connection, options, stdout, stderr)
		},
		"enable-pause-point --await": func(ctx context.Context, connection unityipc.Connection, stdout *bytes.Buffer, stderr *bytes.Buffer) int {
			return runPausePointWaitAfterEnable(ctx, connection, options, enablePausePointPropagatedFields{}, stdout, stderr)
		},
	}
	for name, run := range cases {
		t.Run(name, func(t *testing.T) {
			stubPausePointWaitAlwaysEnabled(t)
			fetchMatchingLogs = func(ctx context.Context, _ unityipc.Connection, _ string, _ int) (pausePointMatchingLogsResult, error) {
				noteSavedEdits(ctx, json.RawMessage(`{"SavedEdits":`+notLive+`}`))
				return pausePointMatchingLogsResult{Logs: []pausePointMatchingLog{}}, nil
			}
			var stdout, stderr bytes.Buffer

			code := run(context.Background(), unityipc.Connection{ProjectRoot: t.TempDir()}, &stdout, &stderr)

			envelope := struct {
				Error struct{ Details json.RawMessage }
			}{}
			if err := json.Unmarshal(stderr.Bytes(), &envelope); err != nil || code != 1 {
				t.Fatalf("code = %d, err = %v, stderr = %s", code, err, stderr.String())
			}
			requireSavedEdits(t, envelope.Error.Details, notLive)
		})
	}
}

// Verifies a recording made in one command says what the start, the mark and the stop said about saved edits.
func TestRunRecordVideoOneShot_SaysWhatBecameOfSavedEdits(t *testing.T) {
	fake := newRecordVideoOneShotFake()
	fake.startResponse = `{"Success":true,"SavedEdits":{"Applied":["Assets/A.cs"]}}`
	fake.markResponse = `{"Success":true,"SavedEdits":{"Applied":["Assets/B.cs"]}}`
	fake.stopResponse = `{"Success":true,"SavedEdits":{"Warnings":["w"]}}`
	fake.install(t)

	run := runRecordVideoOneShotForTest(context.Background(), []string{"--trigger", "simulate-keyboard --action Press --key Space"})

	if run.code != 0 {
		t.Fatalf("run = %+v", run)
	}
	requireSavedEdits(t, []byte(run.stdout), `{"Applied":["Assets/A.cs","Assets/B.cs"],"Warnings":["w"]}`)
}

// Verifies a measurement made in one command says what the start and the stop said about saved edits.
func TestRunProfile_SaysWhatBecameOfSavedEdits(t *testing.T) {
	fake := newProfileFake(t)
	fake.startResponse = `{"Success":true,"SavedEdits":{"Applied":["Assets/A.cs"]}}`
	fake.stopResponse = `{"Success":true,"SavedEdits":{"NotLive":[{"File":"Assets/B.cs","Reason":"r"}]}}`

	run := runProfileForTest(context.Background())

	if run.code != 0 {
		t.Fatalf("run = %+v", run)
	}
	requireSavedEdits(t, []byte(run.stdout),
		`{"Applied":["Assets/A.cs"],"NotLive":[{"File":"Assets/B.cs","Reason":"r"}]}`)
}

func requireSavedEdits(t *testing.T, answer []byte, want string) {
	t.Helper()
	view := struct{ SavedEdits json.RawMessage }{}
	if err := json.Unmarshal(answer, &view); err != nil {
		t.Fatalf("not a JSON object: %v\n%s", err, answer)
	}
	if len(view.SavedEdits) == 0 || !jsonEqual(t, string(view.SavedEdits), want) {
		t.Fatalf("SavedEdits = %s, want %s\n%s", view.SavedEdits, want, answer)
	}
}
