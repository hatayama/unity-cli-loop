package automation

import (
	"bytes"
	"context"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

const (
	dispatcherMarkers    = "cli/dispatcher/release-triggers/"
	projectRunnerMarkers = "cli/project-runner/release-triggers/"
)

func runReleaseTriggerMarkerForTest(repoRoot string, baseRef string) (int, string, string) {
	stdout := bytes.Buffer{}
	stderr := bytes.Buffer{}
	exitCode := RunReleaseTriggerMarker(context.Background(), &stdout, &stderr, repoRoot, baseRef)
	return exitCode, stdout.String(), stderr.String()
}

// stageFile writes a file and stages it without committing it.
func (repo releaseTriggerGuardRepo) stageFile(relativePath string, content string) {
	repo.t.Helper()
	absolutePath := filepath.Join(repo.root, filepath.FromSlash(relativePath))
	if err := os.MkdirAll(filepath.Dir(absolutePath), 0o755); err != nil {
		repo.t.Fatalf("failed to create %s directory: %v", relativePath, err)
	}
	if err := os.WriteFile(absolutePath, []byte(content), 0o644); err != nil {
		repo.t.Fatalf("failed to write %s: %v", relativePath, err)
	}
	runGitInRepo(repo.t, repo.root, "add", relativePath)
}

// stagedFilesUnder lists the files below a folder as the next commit would hold them.
func (repo releaseTriggerGuardRepo) stagedFilesUnder(folder string) []string {
	repo.t.Helper()
	return strings.Fields(runGitInRepoOutput(repo.t, repo.root, "ls-files", "--", folder))
}

// mark runs the marker command and fails the test when the command fails.
func (repo releaseTriggerGuardRepo) mark(baseRef string) string {
	repo.t.Helper()
	exitCode, stdout, stderr := runReleaseTriggerMarkerForTest(repo.root, baseRef)
	if exitCode != 0 {
		repo.t.Fatalf("exit code = %d, stdout = %q, stderr = %q", exitCode, stdout, stderr)
	}
	return stdout
}

// Verifies a staged shared change gets a staged marker in each release it reaches, and the guard then passes.
func TestRunReleaseTriggerMarkerMarksEveryReleaseASharedChangeReaches(t *testing.T) {
	cases := []struct {
		name              string
		changedFile       string
		wantProjectRunner int
	}{
		{"shared by both", "cli/common/clicore/output.go", 1},
		{"dispatcher only", "cli/common/version/compare.go", 0},
		{"installer", "scripts/install.sh", 0},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerGuardRepo(t)
			repo.stageFile(testCase.changedFile, "changed\n")

			stdout := repo.mark("base")

			dispatcher := repo.stagedFilesUnder(dispatcherMarkers)
			projectRunner := repo.stagedFilesUnder(projectRunnerMarkers)
			if len(dispatcher) != 1 || len(projectRunner) != testCase.wantProjectRunner {
				t.Fatalf("dispatcher markers = %v, project runner markers = %v", dispatcher, projectRunner)
			}
			if !strings.Contains(stdout, dispatcher[0]) {
				t.Fatalf("expected the output to name %s, got %q", dispatcher[0], stdout)
			}
			runGitInRepo(t, repo.root, "commit", "-m", "shared change")
			if exitCode, _, stderr := runReleaseTriggerGuardForTest(ReleaseTriggerGuardConfig{BaseRef: "base"}); exitCode != 0 {
				t.Fatalf("expected the guard to pass, got %q", stderr)
			}
		})
	}
}

// Verifies nothing is staged when no release would miss the change.
func TestRunReleaseTriggerMarkerLeavesOtherChangesAlone(t *testing.T) {
	cases := []struct {
		name    string
		changes map[string]string
	}{
		{"nothing staged", map[string]string{}},
		{"not a release input", map[string]string{"cli/common/clicore/output_test.go": "changed\n"}},
		{"catalog descriptions", map[string]string{CatalogRelativePath: mergeBaseCatalogDescriptionOnly + "\n"}},
		{"both packages changed as well", map[string]string{
			"cli/common/clicore/output.go": "changed\n",
			"cli/dispatcher/main.go":       "changed\n",
			"cli/project-runner/main.go":   "changed\n",
		}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerGuardRepo(t)
			for changedFile, content := range testCase.changes {
				repo.stageFile(changedFile, content)
			}

			stdout := repo.mark("base")

			if markers := append(repo.stagedFilesUnder(dispatcherMarkers), repo.stagedFilesUnder(projectRunnerMarkers)...); len(markers) != 0 {
				t.Fatalf("expected no markers, got %v", markers)
			}
			if !strings.Contains(stdout, "No release trigger marker is needed.") {
				t.Fatalf("stdout = %q", stdout)
			}
		})
	}
}

// Verifies a branch keeps its one marker when it changes shared inputs again.
func TestRunReleaseTriggerMarkerMarksABranchOnce(t *testing.T) {
	repo := newReleaseTriggerGuardRepo(t)
	repo.stageFile("cli/common/clicore/output.go", "first\n")
	repo.mark("base")
	runGitInRepo(t, repo.root, "commit", "-m", "first")
	first := repo.stagedFilesUnder(dispatcherMarkers)
	repo.stageFile("cli/common/clicore/output.go", "second\n")

	repo.mark("base")

	assertStringSlicesEqual(t, repo.stagedFilesUnder(dispatcherMarkers), first, "markers")
}

// Verifies branches that change shared inputs at the same time merge without a conflict, each merge adds a file
// under both packages, and the markers of earlier changes do not pile up.
func TestRunReleaseTriggerMarkerLetsParallelBranchesMerge(t *testing.T) {
	repo := newReleaseTriggerGuardRepo(t)
	repo.stageFile("cli/common/clicore/old.go", "old\n")
	repo.mark("base")
	runGitInRepo(t, repo.root, "commit", "-m", "earlier change")
	earlier := repo.stagedFilesUnder(dispatcherMarkers)

	branches := []string{"first", "second", "third"}
	for _, branch := range branches {
		runGitInRepo(t, repo.root, "switch", "-q", "-c", branch, "main")
		repo.stageFile("cli/common/clicore/"+branch+".go", branch+"\n")
		repo.mark("main")
		runGitInRepo(t, repo.root, "commit", "-m", branch)
	}
	runGitInRepo(t, repo.root, "switch", "-q", "main")
	for _, branch := range branches {
		runGitInRepo(t, repo.root, "merge", "--squash", branch)
		runGitInRepo(t, repo.root, "commit", "-m", "merge "+branch)
		added := runGitInRepoOutput(t, repo.root, "diff", "--name-only", "--diff-filter=A", "HEAD~1", "HEAD")
		if !strings.Contains(added, dispatcherMarkers) || !strings.Contains(added, projectRunnerMarkers) {
			t.Fatalf("expected the merge of %s to add a file under both packages, got %q", branch, added)
		}
	}

	markers := repo.stagedFilesUnder(dispatcherMarkers)
	if len(markers) != len(branches) || strings.Contains(strings.Join(markers, " "), earlier[0]) {
		t.Fatalf("expected one marker for each branch and not the earlier %v, got %v", earlier, markers)
	}
}

// Verifies a shared change that is applied again after it was reverted is marked again.
func TestRunReleaseTriggerMarkerMarksAChangeThatIsAppliedAgain(t *testing.T) {
	repo := newReleaseTriggerGuardRepo(t)
	repo.stageFile("cli/common/clicore/output.go", "changed\n")
	repo.mark("base")
	runGitInRepo(t, repo.root, "commit", "-m", "change")
	first := repo.stagedFilesUnder(dispatcherMarkers)
	repo.removeFile("cli/common/clicore/output.go")
	runGitInRepo(t, repo.root, "tag", "reverted")
	repo.stageFile("cli/common/clicore/output.go", "changed\n")

	repo.mark("reverted")

	again := repo.stagedFilesUnder(dispatcherMarkers)
	if len(again) != 1 || again[0] == first[0] {
		t.Fatalf("expected a new marker instead of %v, got %v", first, again)
	}
}

// Verifies the marker lands in the package root when Git runs the command from a hook of a linked worktree: GIT_DIR is
// set then, and the command runs in a folder below the root.
func TestRunReleaseTriggerMarkerWorksFromAHookOfALinkedWorktree(t *testing.T) {
	repo := newReleaseTriggerGuardRepo(t)
	worktree := releaseTriggerGuardRepo{t: t, root: filepath.Join(t.TempDir(), "linked")}
	runGitInRepo(t, repo.root, "worktree", "add", "-q", "-b", "topic", worktree.root, "main")
	worktree.stageFile("cli/common/clicore/output.go", "changed\n")
	gitDir := strings.TrimSpace(runGitInRepoOutput(t, worktree.root, "rev-parse", "--absolute-git-dir"))
	t.Setenv("GIT_DIR", gitDir)
	t.Chdir(filepath.Join(worktree.root, "cli", "common"))

	worktree.mark("main")

	if markers := worktree.stagedFilesUnder(dispatcherMarkers); len(markers) != 1 {
		t.Fatalf("expected one marker under %s, got %v", dispatcherMarkers, markers)
	}
}

// Verifies each unusable input fails with its own error.
func TestRunReleaseTriggerMarkerReportsUnusableInputs(t *testing.T) {
	cases := []struct {
		name    string
		setup   func(t *testing.T) string
		baseRef string
		wantErr string
	}{
		{"missing root", func(t *testing.T) string { return "" }, "base", "--repository-root and --base are required"},
		{"missing base", func(t *testing.T) string { return newReleaseTriggerGuardRepo(t).root }, "", "--repository-root and --base are required"},
		{"unknown base", func(t *testing.T) string { return newReleaseTriggerGuardRepo(t).root }, "missing-ref", "failed to resolve merge-base"},
		{"outside git", func(t *testing.T) string { return t.TempDir() }, "base", "failed to resolve merge-base"},
		{"unparsable catalog", func(t *testing.T) string {
			repo := newReleaseTriggerGuardRepo(t)
			repo.stageFile(CatalogRelativePath, "{\n")
			return repo.root
		}, "base", "failed to compare catalog shape"},
		{"folder name taken by a file", func(t *testing.T) string {
			repo := newReleaseTriggerGuardRepo(t)
			repo.stageFile("cli/common/version/compare.go", "changed\n")
			if err := os.WriteFile(filepath.Join(repo.root, "cli", "dispatcher"), nil, 0o644); err != nil {
				t.Fatalf("failed to block the folder: %v", err)
			}
			return repo.root
		}, "base", "failed to write the release trigger marker"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repoRoot := testCase.setup(t)

			exitCode, _, stderr := runReleaseTriggerMarkerForTest(repoRoot, testCase.baseRef)

			if exitCode != 1 || !strings.Contains(stderr, testCase.wantErr) {
				t.Fatalf("exit code = %d, expected stderr containing %q, got %q", exitCode, testCase.wantErr, stderr)
			}
		})
	}
}
