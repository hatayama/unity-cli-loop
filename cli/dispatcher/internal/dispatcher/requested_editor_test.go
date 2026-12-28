package dispatcher

import (
	"errors"
	"os"
	"path/filepath"
	"reflect"
	"runtime"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
)

const (
	testEditorVersion  = "6000.0.1f1"
	testEditorRevision = "0123456789ab"
)

// createProjectWithVersionFile returns a Unity project whose ProjectVersion.txt has the given content.
func createProjectWithVersionFile(t *testing.T, content string) string {
	t.Helper()
	projectRoot := createLaunchTestProject(t)
	writeDispatcherTestFile(t, filepath.Join(projectRoot, projectVersionFilePath), content)
	return projectRoot
}

// noEditorInstalled stands in for a machine on which no Editor of any version is installed.
func noEditorInstalled(version string) (string, error) {
	return "", editorinstall.NotFoundError{Version: version, SearchedPaths: []string{"<EDITORS>/" + version}}
}

func TestFindRequestedEditorPrefersTheVersionAskedFor(t *testing.T) {
	// Verifies the Editor is the one of ProjectVersion.txt unless --editor-version names another, which then needs no
	// ProjectVersion.txt at all.
	cases := []struct {
		name        string
		projectRoot string
		requested   string
		want        string
	}{
		{name: "version of the project", projectRoot: createVersionedLaunchTestProject(t), want: "2022.3.0f1"},
		{name: "version asked for", projectRoot: createVersionedLaunchTestProject(t), requested: testEditorVersion, want: testEditorVersion},
		{name: "no ProjectVersion.txt", projectRoot: createLaunchTestProject(t), requested: testEditorVersion, want: testEditorVersion},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			editor, err := findRequestedEditor(testCase.projectRoot, testCase.requested, func(version string) (string, error) {
				return "<EDITORS>/" + version, nil
			})

			want := requestedEditor{version: testCase.want, executablePath: "<EDITORS>/" + testCase.want}
			if err != nil || editor != want {
				t.Fatalf("got %#v err=%v, want %#v", editor, err, want)
			}
		})
	}
}

func TestFindRequestedEditorPassesOtherFailuresOn(t *testing.T) {
	// Verifies a lookup that failed for another reason is not reported as an Editor that is not installed.
	failure := errors.New("lookup failed")

	_, err := findRequestedEditor(createLaunchTestProject(t), testEditorVersion, func(string) (string, error) { return "", failure })

	if !errors.Is(err, failure) {
		t.Fatalf("expected the lookup failure, got %v", err)
	}
}

func TestFindRequestedEditorReportsAMissingEditor(t *testing.T) {
	// Verifies the error names the version and who asked for it, where it was looked for, and that running the command again is safe.
	cases := []struct {
		name        string
		requested   string
		wantVersion string
		wantMessage string
	}{
		{name: "version of the project", wantVersion: "2022.3.0f1", wantMessage: "This project needs Unity 2022.3.0f1, which is not installed."},
		{name: "version asked for", requested: testEditorVersion, wantVersion: testEditorVersion, wantMessage: "Unity 6000.0.1f1, which --editor-version asks for, is not installed."},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			projectRoot := createVersionedLaunchTestProject(t)

			_, err := findRequestedEditor(projectRoot, testCase.requested, noEditorInstalled)

			cliErr := clierrors.ClassifyError(err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.LaunchCommandName})
			if cliErr.ErrorCode != "UNITY_EDITOR_NOT_INSTALLED" || cliErr.Message != testCase.wantMessage {
				t.Fatalf("error mismatch: %#v", cliErr)
			}
			if cliErr.Retryable || !cliErr.SafeToRetry || cliErr.ProjectRoot != projectRoot || cliErr.Command != clicore.LaunchCommandName {
				t.Fatalf("envelope mismatch: %#v", cliErr)
			}
			wantDetails := map[string]any{
				"EditorVersion": testCase.wantVersion,
				"SearchedPaths": []string{"<EDITORS>/" + testCase.wantVersion},
			}
			if !reflect.DeepEqual(cliErr.Details, wantDetails) {
				t.Fatalf("details mismatch: got %#v want %#v", cliErr.Details, wantDetails)
			}
		})
	}
}

func TestFindRequestedEditorSaysHowToInstallAMissingEditor(t *testing.T) {
	// Verifies the steps in the error come from this machine and this project: `unity install` comes first only when the
	// official CLI is on PATH, and Unity Hub's link has the revision of ProjectVersion.txt.
	programName := "unity"
	if runtime.GOOS == "windows" {
		programName = "unity.exe"
	}
	projectRoot := createProjectWithVersionFile(t, "m_EditorVersion: 6000.0.1f1\nm_EditorVersionWithRevision: 6000.0.1f1 (0123456789ab)\n")
	for name, hasOfficialCLI := range map[string]bool{"with the official CLI": true, "without it": false} {
		t.Run(name, func(t *testing.T) {
			programFolder := t.TempDir()
			if hasOfficialCLI {
				if err := os.WriteFile(filepath.Join(programFolder, programName), nil, 0o755); err != nil {
					t.Fatal(err)
				}
			}
			t.Setenv("PATH", programFolder)

			_, err := findRequestedEditor(projectRoot, "", noEditorInstalled)

			actions := clierrors.ClassifyError(err, clierrors.ErrorContext{}).NextActions
			if len(actions) == 0 || (actions[0] == "Run `unity install 6000.0.1f1` (a download of several GB).") != hasOfficialCLI {
				t.Fatalf("official CLI on PATH: %t, but the steps are %q", hasOfficialCLI, actions)
			}
			if !strings.Contains(strings.Join(actions, "\n"), "unityhub://6000.0.1f1/0123456789ab") {
				t.Fatalf("the steps lack the link with the revision of the project: %q", actions)
			}
		})
	}
}

func TestReadUnityEditorVersionRejectsMissingOrEmptyVersion(t *testing.T) {
	// Verifies a ProjectVersion.txt without an editor version line, or with an empty one, is reported instead of launching an unknown Editor.
	cases := map[string]string{
		"no version line": "m_EditorVersionWithRevision: 2022.3.0f1 (abc)\n",
		"empty version":   "m_EditorVersion:   \n",
	}
	wants := map[string]string{
		"no version line": "unity editor version not found in " + projectVersionFilePath,
		"empty version":   "unity editor version is empty in " + projectVersionFilePath,
	}
	for name, content := range cases {
		t.Run(name, func(t *testing.T) {
			projectRoot := t.TempDir()
			writeDispatcherTestFile(t, filepath.Join(projectRoot, projectVersionFilePath), content)

			version, err := readUnityEditorVersion(projectRoot)

			if err == nil || err.Error() != wants[name] || version != "" {
				t.Fatalf("expected %q, got version=%q err=%v", wants[name], version, err)
			}
		})
	}
}

func TestReadUnityEditorRevision(t *testing.T) {
	// Verifies the revision is read only when the project file has one for the version in question. It goes into a
	// command, so anything but a revision counts as none.
	const versionLine = "m_EditorVersion: 6000.0.1f1\n"
	cases := []struct {
		name    string
		content string
		want    string
	}{
		{name: "revision", content: versionLine + "m_EditorVersionWithRevision: 6000.0.1f1 (0123456789ab)\n", want: testEditorRevision},
		{name: "Windows line ends", content: "m_EditorVersion: 6000.0.1f1\r\nm_EditorVersionWithRevision: 6000.0.1f1 (0123456789ab)\r\n", want: testEditorRevision},
		{name: "older file", content: versionLine},
		{name: "revision of another version", content: "m_EditorVersion: 6000.0.2f1\nm_EditorVersionWithRevision: 6000.0.2f1 (0123456789ab)\n"},
		{name: "no revision in it", content: versionLine + "m_EditorVersionWithRevision: 6000.0.1f1 (0123 & echo)\n"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			projectRoot := createProjectWithVersionFile(t, testCase.content)

			if got := readUnityEditorRevision(projectRoot, testEditorVersion); got != testCase.want {
				t.Fatalf("revision = %q, want %q", got, testCase.want)
			}
		})
	}
	if got := readUnityEditorRevision(createLaunchTestProject(t), testEditorVersion); got != "" {
		t.Fatalf("a project without ProjectVersion.txt has no revision, got %q", got)
	}
}

func TestUnityEditorInstallActions(t *testing.T) {
	// Verifies the steps lead with what this machine has: the official CLI when `unity` runs it, and Unity Hub
	// otherwise, opened with the command of the platform when the revision its link needs is known.
	cases := []struct {
		name           string
		goos           string
		revision       string
		hasOfficialCLI bool
		want           []string
	}{
		{
			name: "macOS with the CLI", goos: "darwin", revision: testEditorRevision, hasOfficialCLI: true,
			want: []string{
				"Run `unity install 6000.0.1f1` (a download of several GB).",
				"Or run `open unityhub://6000.0.1f1/0123456789ab` to open it in Unity Hub, and ask the user to confirm the install there.",
				"Then run the same command again.",
			},
		},
		{
			name: "macOS without the CLI", goos: "darwin", revision: testEditorRevision,
			want: []string{
				"Run `open unityhub://6000.0.1f1/0123456789ab` to open it in Unity Hub, and ask the user to confirm the install there.",
				"Or install the official Unity CLI (https://docs.unity.com/en-us/unity-cli) and run `unity install 6000.0.1f1` (a download of several GB).",
				"Then run the same command again.",
			},
		},
		{
			name: "Windows with the CLI", goos: "windows", revision: testEditorRevision, hasOfficialCLI: true,
			want: []string{
				"Run `unity install 6000.0.1f1` (a download of several GB).",
				"Or run `start unityhub://6000.0.1f1/0123456789ab` to open it in Unity Hub, and ask the user to confirm the install there.",
				"Then run the same command again.",
			},
		},
		{
			name: "Linux without the CLI", goos: "linux", revision: testEditorRevision,
			want: []string{
				"Run `xdg-open unityhub://6000.0.1f1/0123456789ab` to open it in Unity Hub, and ask the user to confirm the install there.",
				"Or install the official Unity CLI (https://docs.unity.com/en-us/unity-cli) and run `unity install 6000.0.1f1` (a download of several GB).",
				"Then run the same command again.",
			},
		},
		{
			name: "no revision with the CLI", goos: "darwin", hasOfficialCLI: true,
			want: []string{
				"Run `unity install 6000.0.1f1` (a download of several GB).",
				"Or ask the user to install it with Unity Hub. Versions the Hub does not list are at https://unity.com/releases/editor/archive.",
				"Then run the same command again.",
			},
		},
		{
			name: "no revision without the CLI", goos: "windows",
			want: []string{
				"Ask the user to install it with Unity Hub. Versions the Hub does not list are at https://unity.com/releases/editor/archive.",
				"Or install the official Unity CLI (https://docs.unity.com/en-us/unity-cli) and run `unity install 6000.0.1f1` (a download of several GB).",
				"Then run the same command again.",
			},
		},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			missing := unityEditorNotInstalledError{
				version:        testEditorVersion,
				revision:       testCase.revision,
				hasOfficialCLI: testCase.hasOfficialCLI,
			}

			if got := missing.installActions(testCase.goos); !reflect.DeepEqual(got, testCase.want) {
				t.Fatalf("actions mismatch:\n got %q\nwant %q", got, testCase.want)
			}
		})
	}
}

func TestUnityEditorInstallActionsForSomethingThatIsNoVersion(t *testing.T) {
	// Verifies text that is not a whole Unity version never becomes part of a command: the step asks to correct it where
	// it came from.
	const fromProject = "Check the version in ProjectSettings/ProjectVersion.txt. A whole version looks like 6000.0.1f1."
	const fromOption = "Pass a whole version to `--editor-version`, such as 6000.0.1f1."
	for _, version := range []string{"6000.0", "latest", "6000.0.1f1; echo", "6000.0.1f1 `echo`", "../6000.0.1f1"} {
		for _, testCase := range []struct {
			requested bool
			want      string
		}{{want: fromProject}, {requested: true, want: fromOption}} {
			missing := unityEditorNotInstalledError{version: version, requested: testCase.requested, hasOfficialCLI: true}

			if got := missing.installActions("darwin"); !reflect.DeepEqual(got, []string{testCase.want}) {
				t.Fatalf("actions for %q = %q, want only %q", version, got, testCase.want)
			}
		}
	}
}
