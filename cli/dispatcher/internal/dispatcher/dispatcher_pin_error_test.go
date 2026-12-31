package dispatcher

import (
	"bytes"
	"context"
	"path/filepath"
	"strings"
	"testing"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
)

func TestRunDispatcherTellsAMissingPackageFromAProjectThatWasNeverOpened(t *testing.T) {
	// Verifies that a command in a project without the uloop package asks for the package, and that the same command in
	// a project that has it in its manifest asks for a launch, because Unity has yet to download it.
	cases := map[string]struct {
		manifest    string
		wantCode    string
		wantActions []string
	}{
		"no package": {
			manifest:    `{"dependencies":{"com.unity.ugui":"2.0.0"}}`,
			wantCode:    errorCodeUloopPackageNotInstalled,
			wantActions: []string{"uloop package install", "uloop launch"},
		},
		"package not downloaded yet": {
			manifest:    `{"dependencies":{"` + dispatcherUnityPackageName + `":"3.99.0"}}`,
			wantCode:    clierrors.ErrorCodeInternalError,
			wantActions: []string{"uloop launch"},
		},
		"manifest that cannot be read": {
			manifest:    `broken`,
			wantCode:    clierrors.ErrorCodeInternalError,
			wantActions: []string{"uloop launch"},
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			projectRoot := createLaunchTestProject(t)
			writeVerifyProjectFile(t, filepath.Join(projectRoot, "Packages", "manifest.json"), testCase.manifest)
			var stdout, stderr bytes.Buffer

			code := runDispatcherWithDeps(context.Background(), []string{"compile", "--project-path", projectRoot}, &stdout, &stderr, fakeDispatcherRunDeps(t))

			failure := decodeErrorEnvelope(t, stderr.String())
			if code != 1 || failure.ErrorCode != testCase.wantCode {
				t.Fatalf("exit code %d, got %+v, want %s", code, failure, testCase.wantCode)
			}
			for index, action := range testCase.wantActions {
				if !strings.Contains(failure.NextActions[index], action) {
					t.Fatalf("next actions %q, want %q in place %d", failure.NextActions, action, index)
				}
			}
		})
	}
}
