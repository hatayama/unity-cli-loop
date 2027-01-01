package automation

import (
	"bytes"
	"context"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"testing"
)

const (
	dispatcherMarkers    = "cli/dispatcher/release-triggers/"
	projectRunnerMarkers = "cli/project-runner/release-triggers/"
	sharedInput          = "cli/common/clicore/output.go"
	// earlierInput is a shared input that the repository of these tests has on main already.
	earlierInput = "cli/common/clicore/earlier.go"

	// checkReleaseTriggersArgument makes this test binary check the markers, see TestMain.
	checkReleaseTriggersArgument = "check-release-triggers"
)

func runReleaseTriggerMarkerForTest(config ReleaseTriggerMarkerConfig) (int, string, string) {
	stdout := bytes.Buffer{}
	stderr := bytes.Buffer{}
	exitCode := RunReleaseTriggerMarker(context.Background(), &stdout, &stderr, config)
	return exitCode, stdout.String(), stderr.String()
}

// newReleaseTriggerMarkerRepo returns a repository on the branch "topic", with the markers of an earlier change on
// main and a commit hook that checks the markers.
func newReleaseTriggerMarkerRepo(t *testing.T) releaseTriggerGuardRepo {
	t.Helper()
	command, err := os.Executable()
	if err != nil {
		t.Fatalf("failed to find this test binary: %v", err)
	}
	repo := newReleaseTriggerGuardRepo(t)
	hook := fmt.Sprintf("#!/bin/sh\nexec \"%s\" %s \"$PWD\"\n", filepath.ToSlash(command), checkReleaseTriggersArgument)
	if err := os.WriteFile(filepath.Join(repo.root, ".git", "hooks", "pre-commit"), []byte(hook), 0o755); err != nil {
		t.Fatalf("failed to install the hook: %v", err)
	}
	runGitInRepo(t, repo.root, "switch", "-q", "-c", "earlier")
	repo.commitMarked(earlierInput, "earlier\n")
	repo.squashIntoMain("earlier")
	runGitInRepo(t, repo.root, "switch", "-q", "-c", "topic")
	return repo
}

func (repo releaseTriggerGuardRepo) stageFile(relativePath string, content string) {
	repo.t.Helper()
	absolutePath := filepath.Join(repo.root, filepath.FromSlash(relativePath))
	if err := os.MkdirAll(filepath.Dir(absolutePath), 0o755); err != nil {
		repo.t.Fatalf("failed to create the folder of %s: %v", relativePath, err)
	}
	if err := os.WriteFile(absolutePath, []byte(content), 0o644); err != nil {
		repo.t.Fatalf("failed to write %s: %v", relativePath, err)
	}
	runGitInRepo(repo.t, repo.root, "add", relativePath)
}

// mark stages the markers that the staged files need.
func (repo releaseTriggerGuardRepo) mark() {
	repo.t.Helper()
	exitCode, stdout, stderr := runReleaseTriggerMarkerForTest(ReleaseTriggerMarkerConfig{RepositoryRoot: repo.root, BaseRef: "main"})
	if exitCode != 0 {
		repo.t.Fatalf("exit code = %d, stdout = %q, stderr = %q", exitCode, stdout, stderr)
	}
}

// commitStaged commits what is staged; the hook fails the test when markers are missing.
func (repo releaseTriggerGuardRepo) commitStaged(message string) {
	repo.t.Helper()
	runGitInRepo(repo.t, repo.root, "commit", "-m", message)
}

func (repo releaseTriggerGuardRepo) commitMarked(relativePath string, content string) {
	repo.t.Helper()
	repo.stageFile(relativePath, content)
	repo.mark()
	repo.commitStaged("change " + relativePath)
}

func (repo releaseTriggerGuardRepo) tryCommit(args ...string) (string, error) {
	command := exec.Command("git", append([]string{"-C", repo.root, "-c", "user.name=test", "-c", "user.email=test@example.com", "commit"}, args...)...)
	output, err := command.CombinedOutput()
	return string(output), err
}

// stagedFilesUnder lists the files below a folder as the next commit would hold them.
func (repo releaseTriggerGuardRepo) stagedFilesUnder(folder string) []string {
	repo.t.Helper()
	return strings.Fields(runGitInRepoOutput(repo.t, repo.root, "ls-files", "--", folder))
}

// squashIntoMain merges a branch the way pull requests are merged here, checks the commit with the guard, and returns
// the files it added.
func (repo releaseTriggerGuardRepo) squashIntoMain(branch string) string {
	repo.t.Helper()
	runGitInRepo(repo.t, repo.root, "switch", "-q", "main")
	runGitInRepo(repo.t, repo.root, "merge", "--squash", branch)
	repo.commitStaged("merge " + branch)
	if exitCode, _, stderr := runReleaseTriggerGuardForTest(ReleaseTriggerGuardConfig{BaseRef: "HEAD~1"}); exitCode != 0 {
		repo.t.Fatalf("expected the guard to accept the merge of %s, got %q", branch, stderr)
	}
	return runGitInRepoOutput(repo.t, repo.root, "diff", "--name-only", "--no-renames", "--diff-filter=A", "HEAD~1", "HEAD")
}

// Verifies the merge of a shared change adds one marker to each package it reaches in place of the earlier one, leaves
// the other package's folder alone, and leaves nothing behind in the checkout.
func TestRunReleaseTriggerMarkerMarksEveryMergedSharedChange(t *testing.T) {
	cases := []struct {
		name              string
		branch            func(repo releaseTriggerGuardRepo)
		wantProjectRunner bool
	}{
		{"shared by both", func(repo releaseTriggerGuardRepo) { repo.commitMarked(sharedInput, "changed\n") }, true},
		{"dispatcher only", func(repo releaseTriggerGuardRepo) { repo.commitMarked("cli/common/version/compare.go", "changed\n") }, false},
		{"installer", func(repo releaseTriggerGuardRepo) { repo.commitMarked("scripts/install.sh", "changed\n") }, false},
		{"structure of the tool catalog", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked(CatalogRelativePath, mergeBaseCatalogStructural+"\n")
		}, true},
		{"file name with a space", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked("cli/common/clicore/new helper.go", "changed\n")
		}, true},
		{"file name that Git quotes", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked("cli/common/clicore/追加.go", "changed\n")
		}, true},
		{"a file whose name starts like a package", func(repo releaseTriggerGuardRepo) {
			if runtime.GOOS == "windows" {
				repo.t.Skip("Windows has no file names with a backslash")
			}
			repo.stageFile(`cli/dispatcher\notes.md`, "changed\n")
			repo.commitMarked(sharedInput, "changed\n")
		}, true},
		{"renamed to a file that is no input", func(repo releaseTriggerGuardRepo) {
			runGitInRepo(repo.t, repo.root, "mv", earlierInput, "cli/common/clicore/earlier_test.go")
			repo.mark()
			repo.commitStaged("rename")
		}, true},
		{"a change in the packages that is taken back later", func(repo releaseTriggerGuardRepo) {
			repo.stageFile("cli/dispatcher/main.go", "changed\n")
			repo.stageFile("cli/project-runner/main.go", "changed\n")
			repo.commitMarked(sharedInput, "changed\n")
			runGitInRepo(repo.t, repo.root, "rm", "-q", "cli/dispatcher/main.go", "cli/project-runner/main.go")
			repo.commitStaged("take the package changes back")
		}, true},
		{"the first of two commits reverted", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked(sharedInput, "first\n")
			repo.commitMarked("cli/common/clicore/other.go", "second\n")
			runGitInRepo(repo.t, repo.root, "revert", "--no-commit", "HEAD~1")
			repo.mark()
			repo.commitStaged("revert the first")
		}, true},
		{"markers ignored on this machine", func(repo releaseTriggerGuardRepo) {
			exclude := filepath.Join(repo.root, ".git", "info", "exclude")
			if err := os.WriteFile(exclude, []byte(releaseTriggerMarkerFolder+"/\n"), 0o644); err != nil {
				repo.t.Fatalf("failed to write %s: %v", exclude, err)
			}
			repo.commitMarked(sharedInput, "changed\n")
		}, true},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerMarkerRepo(t)
			earlierProjectRunner := repo.stagedFilesUnder(projectRunnerMarkers)
			testCase.branch(repo)
			if status := runGitInRepoOutput(t, repo.root, "status", "--porcelain"); status != "" {
				t.Fatalf("expected nothing left over after the commits, got %q", status)
			}

			added := repo.squashIntoMain("topic")

			if markers := repo.stagedFilesUnder(dispatcherMarkers); len(markers) != 1 || !strings.Contains(added, markers[0]) {
				t.Fatalf("dispatcher markers = %v, added files = %q", markers, added)
			}
			if !testCase.wantProjectRunner {
				assertStringSlicesEqual(t, repo.stagedFilesUnder(projectRunnerMarkers), earlierProjectRunner, "project runner markers")
				return
			}
			if markers := repo.stagedFilesUnder(projectRunnerMarkers); len(markers) != 1 || !strings.Contains(added, markers[0]) {
				t.Fatalf("project runner markers = %v, added files = %q", markers, added)
			}
		})
	}
}

// Verifies a branch that changes no shared input in the end merges without a marker, and keeps the earlier ones.
func TestRunReleaseTriggerMarkerLeavesOtherChangesAlone(t *testing.T) {
	cases := []struct {
		name   string
		branch func(repo releaseTriggerGuardRepo)
	}{
		{"no release input", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked("cli/common/clicore/output_test.go", "changed\n")
		}},
		{"catalog descriptions", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked(CatalogRelativePath, mergeBaseCatalogDescriptionOnly+"\n")
		}},
		{"only inside a package", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked("cli/dispatcher/internal/install/scripts/install_darwin.sh", "changed\n")
		}},
		{"shared change taken back", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked(sharedInput, "changed\n")
			runGitInRepo(repo.t, repo.root, "rm", "-q", sharedInput)
			repo.commitMarked("docs/notes.md", "notes\n")
		}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerMarkerRepo(t)
			before := append(repo.stagedFilesUnder(dispatcherMarkers), repo.stagedFilesUnder(projectRunnerMarkers)...)
			testCase.branch(repo)
			repo.squashIntoMain("topic")

			after := append(repo.stagedFilesUnder(dispatcherMarkers), repo.stagedFilesUnder(projectRunnerMarkers)...)
			assertStringSlicesEqual(t, after, before, "markers")
		})
	}
}

// Verifies a file somebody keeps in the marker folder is no marker and stays.
func TestRunReleaseTriggerMarkerKeepsFilesThatAreNoMarkers(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.commitMarked(dispatcherMarkers+"README.md", "notes\n")
	repo.commitMarked(sharedInput, "changed\n")

	if files := repo.stagedFilesUnder(dispatcherMarkers); len(files) != 2 || !strings.Contains(strings.Join(files, " "), "README.md") {
		t.Fatalf("expected the notes beside one marker, got %v", files)
	}
}

// Verifies branches that were open at the same time merge one after the other without a conflict, and each merge of a
// shared change adds markers of its own.
func TestRunReleaseTriggerMarkerLetsParallelBranchesMerge(t *testing.T) {
	cases := []struct {
		name   string
		second func(repo releaseTriggerGuardRepo)
	}{
		{"different changes", func(repo releaseTriggerGuardRepo) { repo.commitMarked("cli/common/clicore/second.go", "second\n") }},
		{"the same change, and one goes on", func(repo releaseTriggerGuardRepo) {
			repo.commitMarked(sharedInput, "changed\n")
			repo.commitMarked("cli/common/clicore/second.go", "second\n")
		}},
		{"one takes the earlier change back", func(repo releaseTriggerGuardRepo) {
			runGitInRepo(repo.t, repo.root, "revert", "--no-commit", "main")
			repo.mark()
			repo.commitStaged("take it back")
		}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerMarkerRepo(t)
			repo.commitMarked(sharedInput, "changed\n")
			runGitInRepo(t, repo.root, "switch", "-q", "-c", "second", "main")
			testCase.second(repo)

			for _, branch := range []string{"topic", "second"} {
				added := repo.squashIntoMain(branch)
				if !strings.Contains(added, dispatcherMarkers) || !strings.Contains(added, projectRunnerMarkers) {
					t.Fatalf("expected the merge of %s to add a marker to both packages, got %q", branch, added)
				}
			}
		})
	}
}

// Verifies a branch on top of another one gets a marker of its own once the other one is merged, although it holds the
// other one's marker, which was new to its base.
func TestRunReleaseTriggerMarkerReplacesAMarkerTheTargetHolds(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.commitMarked(sharedInput, "first\n")
	runGitInRepo(t, repo.root, "switch", "-q", "-c", "second")
	repo.commitMarked("cli/common/clicore/second.go", "second\n")
	repo.squashIntoMain("topic")
	runGitInRepo(t, repo.root, "switch", "-q", "second")
	if exitCode, _, _ := runReleaseTriggerMarkerForTest(ReleaseTriggerMarkerConfig{RepositoryRoot: repo.root, BaseRef: "main", CheckOnly: true}); exitCode != 1 {
		t.Fatalf("expected the check to miss a marker, got exit code %d", exitCode)
	}

	repo.mark()
	repo.commitStaged("mark again")

	added := repo.squashIntoMain("second")
	if !strings.Contains(added, dispatcherMarkers) || !strings.Contains(added, projectRunnerMarkers) {
		t.Fatalf("expected the merge to add a marker to both packages, got %q", added)
	}
}

// Verifies a marker the branch got from its base does not count as its own after the target has replaced it.
func TestRunReleaseTriggerMarkerDoesNotCountAMarkerOfTheBase(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.commitMarked(sharedInput, "first\n")
	repo.squashIntoMain("topic")
	runGitInRepo(t, repo.root, "branch", "second")
	runGitInRepo(t, repo.root, "switch", "-q", "-c", "third")
	repo.commitMarked(sharedInput, "third\n")
	repo.squashIntoMain("third")
	runGitInRepo(t, repo.root, "switch", "-q", "second")
	repo.stageFile("cli/common/clicore/second.go", "second\n")

	exitCode, _, _ := runReleaseTriggerMarkerForTest(ReleaseTriggerMarkerConfig{RepositoryRoot: repo.root, BaseRef: "main", CheckOnly: true})

	if exitCode != 1 {
		t.Fatalf("expected the check to miss a marker, got exit code %d", exitCode)
	}
}

// Verifies the check refuses a commit whose markers are missing, says what to do, and changes neither the staged files
// nor the checkout; the same commit goes through once the markers are staged.
func TestRunReleaseTriggerMarkerCheckRefusesWithoutChangingAnything(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.stageFile(sharedInput, "changed\n")
	before := runGitInRepoOutput(t, repo.root, "status", "--porcelain")

	output, err := repo.tryCommit("-m", "unmarked")

	if err == nil || !strings.Contains(output, "run `scripts/stamp-release-inputs.sh`") {
		t.Fatalf("expected a refusal that names the script, got %v: %s", err, output)
	}
	if after := runGitInRepoOutput(t, repo.root, "status", "--porcelain"); after != before {
		t.Fatalf("status before = %q, after = %q", before, after)
	}
	repo.mark()
	repo.commitStaged("marked")
}

// Verifies a commit of named files is refused when it would leave the staged markers out.
func TestRunReleaseTriggerMarkerCheckRefusesACommitThatLeavesTheMarkersOut(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.stageFile(earlierInput, "changed\n")
	repo.mark()

	output, err := repo.tryCommit("-m", "named", earlierInput)

	if err == nil || !strings.Contains(output, "without naming files") {
		t.Fatalf("expected a refusal that says how to commit, got %v: %s", err, output)
	}
}

// Verifies the command finds the package roots when Git runs it from a hook of a linked worktree: GIT_DIR is set then,
// and the command runs in a folder below the root.
func TestRunReleaseTriggerMarkerWorksFromAHookOfALinkedWorktree(t *testing.T) {
	repo := newReleaseTriggerGuardRepo(t)
	worktree := releaseTriggerGuardRepo{t: t, root: filepath.Join(t.TempDir(), "linked")}
	runGitInRepo(t, repo.root, "worktree", "add", "-q", "-b", "topic", worktree.root, "main")
	worktree.stageFile(sharedInput, "changed\n")
	t.Setenv("GIT_DIR", strings.TrimSpace(runGitInRepoOutput(t, worktree.root, "rev-parse", "--absolute-git-dir")))
	t.Chdir(filepath.Join(worktree.root, "cli", "common"))

	worktree.mark()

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
		{"unknown base", func(t *testing.T) string { return newReleaseTriggerGuardRepo(t).root }, "missing-ref", "ULOOP_RELEASE_TRIGGER_BASE"},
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
		}, "base", "failed to update the release trigger markers"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repoRoot := testCase.setup(t)

			exitCode, _, stderr := runReleaseTriggerMarkerForTest(ReleaseTriggerMarkerConfig{RepositoryRoot: repoRoot, BaseRef: testCase.baseRef})

			if exitCode != 1 || !strings.Contains(stderr, testCase.wantErr) {
				t.Fatalf("exit code = %d, expected stderr containing %q, got %q", exitCode, testCase.wantErr, stderr)
			}
		})
	}
}
