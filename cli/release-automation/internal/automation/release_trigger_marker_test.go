package automation

import (
	"bytes"
	"context"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
)

const (
	dispatcherMarkers    = "cli/dispatcher/release-triggers/"
	projectRunnerMarkers = "cli/project-runner/release-triggers/"
	sharedInput          = "cli/common/clicore/output.go"

	// markReleaseTriggersArgument makes this test binary run the marker command, see TestMain.
	markReleaseTriggersArgument = "mark-release-triggers"
)

func runReleaseTriggerMarkerForTest(repoRoot string, baseRef string) (int, string, string) {
	stdout := bytes.Buffer{}
	stderr := bytes.Buffer{}
	exitCode := RunReleaseTriggerMarker(context.Background(), &stdout, &stderr, repoRoot, baseRef)
	return exitCode, stdout.String(), stderr.String()
}

// newReleaseTriggerMarkerRepo returns a repository on the branch "topic", with a marker of an earlier change on main
// and the marker command as its commit hook.
func newReleaseTriggerMarkerRepo(t *testing.T) releaseTriggerGuardRepo {
	t.Helper()
	command, err := os.Executable()
	if err != nil {
		t.Fatalf("failed to find this test binary: %v", err)
	}
	repo := newReleaseTriggerGuardRepo(t)
	hook := fmt.Sprintf("#!/bin/sh\nexec \"%s\" %s \"$PWD\"\n", filepath.ToSlash(command), markReleaseTriggersArgument)
	if err := os.WriteFile(filepath.Join(repo.root, ".git", "hooks", "pre-commit"), []byte(hook), 0o755); err != nil {
		t.Fatalf("failed to install the hook: %v", err)
	}
	runGitInRepo(t, repo.root, "switch", "-q", "-c", "earlier")
	repo.commitFile("cli/common/clicore/earlier.go", "earlier\n")
	repo.squashIntoMain("earlier")
	runGitInRepo(t, repo.root, "switch", "-q", "-c", "topic")
	return repo
}

// withoutHook runs commits that the marker command must not see, as on a server or where no shared input is staged.
func (repo releaseTriggerGuardRepo) withoutHook(commits func()) {
	repo.t.Helper()
	hook := filepath.Join(repo.root, ".git", "hooks", "pre-commit")
	if err := os.Rename(hook, hook+".off"); err != nil {
		repo.t.Fatalf("failed to take the hook away: %v", err)
	}
	commits()
	if err := os.Rename(hook+".off", hook); err != nil {
		repo.t.Fatalf("failed to put the hook back: %v", err)
	}
}

// writeFile writes a file without staging it.
func (repo releaseTriggerGuardRepo) writeFile(relativePath string, content string) {
	repo.t.Helper()
	absolutePath := filepath.Join(repo.root, filepath.FromSlash(relativePath))
	if err := os.MkdirAll(filepath.Dir(absolutePath), 0o755); err != nil {
		repo.t.Fatalf("failed to create the folder of %s: %v", relativePath, err)
	}
	if err := os.WriteFile(absolutePath, []byte(content), 0o644); err != nil {
		repo.t.Fatalf("failed to write %s: %v", relativePath, err)
	}
}

func (repo releaseTriggerGuardRepo) stageFile(relativePath string, content string) {
	repo.t.Helper()
	repo.writeFile(relativePath, content)
	runGitInRepo(repo.t, repo.root, "add", relativePath)
}

// stagedFilesUnder lists the files below a folder as the next commit would hold them.
func (repo releaseTriggerGuardRepo) stagedFilesUnder(folder string) []string {
	repo.t.Helper()
	return strings.Fields(runGitInRepoOutput(repo.t, repo.root, "ls-files", "--", folder))
}

// squashIntoMain merges a branch the way pull requests are merged here, and returns the files the commit added.
func (repo releaseTriggerGuardRepo) squashIntoMain(branch string) string {
	repo.t.Helper()
	runGitInRepo(repo.t, repo.root, "switch", "-q", "main")
	runGitInRepo(repo.t, repo.root, "merge", "--squash", branch)
	repo.withoutHook(func() { runGitInRepo(repo.t, repo.root, "commit", "-m", "merge "+branch) })
	return runGitInRepoOutput(repo.t, repo.root, "diff", "--name-only", "--no-renames", "--diff-filter=A", "HEAD~1", "HEAD")
}

// Verifies the merge of a shared change adds a marker to each package it reaches, whatever the branch did to get there,
// and nothing but the markers and the change is left over.
func TestRunReleaseTriggerMarkerMarksEveryMergedSharedChange(t *testing.T) {
	cases := []struct {
		name              string
		branch            func(repo releaseTriggerGuardRepo)
		wantProjectRunner bool
	}{
		{"shared by both", func(repo releaseTriggerGuardRepo) { repo.commitFile(sharedInput, "changed\n") }, true},
		{"dispatcher only", func(repo releaseTriggerGuardRepo) { repo.commitFile("cli/common/version/compare.go", "changed\n") }, false},
		{"installer", func(repo releaseTriggerGuardRepo) { repo.commitFile("scripts/install.sh", "changed\n") }, false},
		{"file name with a space", func(repo releaseTriggerGuardRepo) {
			repo.commitFile("cli/common/clicore/new helper.go", "changed\n")
		}, true},
		{"file name that Git quotes", func(repo releaseTriggerGuardRepo) {
			repo.commitFile("cli/common/clicore/追加.go", "changed\n")
		}, true},
		{"renamed to a file that is no input", func(repo releaseTriggerGuardRepo) {
			runGitInRepo(repo.t, repo.root, "mv", "cli/common/clicore/earlier.go", "cli/common/clicore/earlier_test.go")
			runGitInRepo(repo.t, repo.root, "commit", "-m", "rename")
		}, true},
		{"a change in the packages that is taken back later", func(repo releaseTriggerGuardRepo) {
			repo.stageFile("cli/dispatcher/main.go", "changed\n")
			repo.stageFile("cli/project-runner/main.go", "changed\n")
			repo.commitFile(sharedInput, "changed\n")
			runGitInRepo(repo.t, repo.root, "rm", "-q", "cli/dispatcher/main.go", "cli/project-runner/main.go")
			repo.withoutHook(func() { runGitInRepo(repo.t, repo.root, "commit", "-m", "take the package changes back") })
		}, true},
		{"the first of two commits reverted", func(repo releaseTriggerGuardRepo) {
			repo.commitFile(sharedInput, "first\n")
			repo.commitFile("cli/common/clicore/other.go", "second\n")
			runGitInRepo(repo.t, repo.root, "revert", "--no-commit", "HEAD~1")
			runGitInRepo(repo.t, repo.root, "commit", "-m", "revert the first")
		}, true},
		{"markers ignored on this machine", func(repo releaseTriggerGuardRepo) {
			exclude := filepath.Join(repo.root, ".git", "info", "exclude")
			if err := os.WriteFile(exclude, []byte(releaseTriggerMarkerFolder+"/\n"), 0o644); err != nil {
				repo.t.Fatalf("failed to write %s: %v", exclude, err)
			}
			repo.commitFile(sharedInput, "changed\n")
		}, true},
		{"commit of all files that failed at first", func(repo releaseTriggerGuardRepo) {
			repo.writeFile("cli/common/clicore/earlier.go", "changed\n")
			message := filepath.Join(repo.root, ".git", "hooks", "commit-msg")
			if err := os.WriteFile(message, []byte("#!/bin/sh\nexit 1\n"), 0o755); err != nil {
				repo.t.Fatalf("failed to install the hook: %v", err)
			}
			if output, err := repo.tryCommit("-a", "-m", "refused"); err == nil {
				repo.t.Fatalf("expected the first commit to fail, got %s", output)
			}
			if err := os.Remove(message); err != nil {
				repo.t.Fatalf("failed to remove the hook: %v", err)
			}
			runGitInRepo(repo.t, repo.root, "commit", "-a", "-m", "again")
		}, true},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerMarkerRepo(t)
			testCase.branch(repo)
			if status := runGitInRepoOutput(t, repo.root, "status", "--porcelain"); status != "" {
				t.Fatalf("expected nothing left over after the commits, got %q", status)
			}

			added := repo.squashIntoMain("topic")

			if strings.Count(added, dispatcherMarkers) != 1 || strings.Contains(added, projectRunnerMarkers) != testCase.wantProjectRunner {
				t.Fatalf("added files = %q", added)
			}
			if markers := repo.stagedFilesUnder(dispatcherMarkers); len(markers) != 1 {
				t.Fatalf("expected the marker of the earlier change to be gone, got %v", markers)
			}
		})
	}
}

// Verifies a branch that changes no shared input in the end merges without a marker, and keeps what the folder holds.
func TestRunReleaseTriggerMarkerLeavesOtherChangesAlone(t *testing.T) {
	cases := []struct {
		name   string
		branch func(repo releaseTriggerGuardRepo)
	}{
		{"no release input", func(repo releaseTriggerGuardRepo) { repo.commitFile("cli/common/clicore/output_test.go", "changed\n") }},
		{"catalog descriptions", func(repo releaseTriggerGuardRepo) {
			repo.commitFile(CatalogRelativePath, mergeBaseCatalogDescriptionOnly+"\n")
		}},
		{"only inside a package", func(repo releaseTriggerGuardRepo) {
			repo.commitFile("cli/dispatcher/internal/install/scripts/install_darwin.sh", "changed\n")
		}},
		{"shared change taken back", func(repo releaseTriggerGuardRepo) {
			repo.commitFile(sharedInput, "changed\n")
			repo.removeFile(sharedInput)
			repo.commitFile("docs/notes.md", "notes\n")
		}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerMarkerRepo(t)
			before := repo.stagedFilesUnder(dispatcherMarkers)
			testCase.branch(repo)

			added := repo.squashIntoMain("topic")

			if strings.Contains(added, releaseTriggerMarkerFolder) {
				t.Fatalf("expected no marker, got %q", added)
			}
			assertStringSlicesEqual(t, repo.stagedFilesUnder(dispatcherMarkers), before, "markers")
		})
	}
}

// Verifies a file somebody keeps in the marker folder is no marker and stays.
func TestRunReleaseTriggerMarkerKeepsFilesThatAreNoMarkers(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.commitFile(dispatcherMarkers+"README.md", "notes\n")
	repo.commitFile(sharedInput, "changed\n")

	if files := repo.stagedFilesUnder(dispatcherMarkers); len(files) != 2 || !strings.Contains(strings.Join(files, " "), "README.md") {
		t.Fatalf("expected the notes beside one marker, got %v", files)
	}
}

// Verifies branches that were open at the same time merge one after the other without a conflict, and each merge of a
// shared change adds a marker of its own.
func TestRunReleaseTriggerMarkerLetsParallelBranchesMerge(t *testing.T) {
	cases := []struct {
		name   string
		first  func(repo releaseTriggerGuardRepo)
		second func(repo releaseTriggerGuardRepo)
	}{
		{"different changes",
			func(repo releaseTriggerGuardRepo) { repo.commitFile("cli/common/clicore/first.go", "first\n") },
			func(repo releaseTriggerGuardRepo) { repo.commitFile("cli/common/clicore/second.go", "second\n") }},
		{"the same first change, and one goes on",
			func(repo releaseTriggerGuardRepo) { repo.commitFile(sharedInput, "changed\n") },
			func(repo releaseTriggerGuardRepo) {
				repo.commitFile(sharedInput, "changed\n")
				repo.commitFile("cli/common/clicore/second.go", "second\n")
			}},
		{"one takes the earlier change back",
			func(repo releaseTriggerGuardRepo) { repo.commitFile("cli/common/clicore/first.go", "first\n") },
			func(repo releaseTriggerGuardRepo) {
				runGitInRepo(repo.t, repo.root, "revert", "--no-commit", "main")
				runGitInRepo(repo.t, repo.root, "commit", "-m", "take it back")
			}},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			repo := newReleaseTriggerMarkerRepo(t)
			testCase.first(repo)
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

// Verifies a shared change that is applied again after it was reverted is marked again.
func TestRunReleaseTriggerMarkerMarksAChangeThatIsAppliedAgain(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.commitFile(sharedInput, "changed\n")
	repo.squashIntoMain("topic")
	repo.withoutHook(func() { repo.removeFile(sharedInput) })
	runGitInRepo(t, repo.root, "switch", "-q", "-c", "again")
	repo.commitFile(sharedInput, "changed\n")

	if added := repo.squashIntoMain("again"); !strings.Contains(added, dispatcherMarkers) {
		t.Fatalf("expected a new marker, got %q", added)
	}
}

// Verifies changes that come in with a merge of main are not taken for changes of the branch while the merge is being
// committed.
func TestRunReleaseTriggerMarkerDoesNotMarkWhatAMergeBringsIn(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.commitFile("docs/notes.md", "notes\n")
	// Why two: the marker of a single change would be the one the branch gets for it by mistake.
	for _, other := range []string{"first", "second"} {
		runGitInRepo(t, repo.root, "switch", "-q", "-c", other, "main")
		repo.commitFile("cli/common/clicore/"+other+".go", "changed\n")
		repo.squashIntoMain(other)
	}
	runGitInRepo(t, repo.root, "switch", "-q", "topic")
	runGitInRepo(t, repo.root, "merge", "--no-commit", "--no-ff", "main")
	runGitInRepo(t, repo.root, "commit", "-m", "merge main")

	if difference := runGitInRepoOutput(t, repo.root, "diff", "--name-only", "main", "HEAD"); strings.TrimSpace(difference) != "docs/notes.md" {
		t.Fatalf("expected only the notes to differ from main, got %q", difference)
	}
}

// Verifies a commit of named files is refused while a marker is missing, because the marker would be staged for removal
// right after it, and goes through once the files are staged.
func TestRunReleaseTriggerMarkerRefusesACommitOfNamedFiles(t *testing.T) {
	repo := newReleaseTriggerMarkerRepo(t)
	repo.writeFile("cli/common/clicore/earlier.go", "changed\n")

	output, err := repo.tryCommit("-m", "named", "cli/common/clicore/earlier.go")

	if err == nil || !strings.Contains(output, "commit without naming files") {
		t.Fatalf("expected a refusal that says what to do, got %v: %s", err, output)
	}
	runGitInRepo(t, repo.root, "add", "cli/common/clicore/earlier.go")
	runGitInRepo(t, repo.root, "commit", "-m", "staged")
	if added := repo.squashIntoMain("topic"); !strings.Contains(added, dispatcherMarkers) {
		t.Fatalf("expected a marker, got %q", added)
	}
}

// Verifies the marker lands in the package root when Git runs the command from a hook of a linked worktree: GIT_DIR is
// set then, and the command runs in a folder below the root.
func TestRunReleaseTriggerMarkerWorksFromAHookOfALinkedWorktree(t *testing.T) {
	repo := newReleaseTriggerGuardRepo(t)
	worktree := releaseTriggerGuardRepo{t: t, root: filepath.Join(t.TempDir(), "linked")}
	runGitInRepo(t, repo.root, "worktree", "add", "-q", "-b", "topic", worktree.root, "main")
	worktree.stageFile(sharedInput, "changed\n")
	t.Setenv("GIT_DIR", strings.TrimSpace(runGitInRepoOutput(t, worktree.root, "rev-parse", "--absolute-git-dir")))
	t.Chdir(filepath.Join(worktree.root, "cli", "common"))

	exitCode, _, stderr := runReleaseTriggerMarkerForTest(worktree.root, "main")

	if markers := worktree.stagedFilesUnder(dispatcherMarkers); exitCode != 0 || len(markers) != 1 {
		t.Fatalf("exit code = %d, markers = %v, stderr = %q", exitCode, markers, stderr)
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
			repo.writeFile("cli/dispatcher", "")
			return repo.root
		}, "base", "failed to update the release trigger markers"},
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

func (repo releaseTriggerGuardRepo) tryCommit(args ...string) (string, error) {
	command := exec.Command("git", append([]string{"-C", repo.root, "-c", "user.name=test", "-c", "user.email=test@example.com", "commit"}, args...)...)
	output, err := command.CombinedOutput()
	return string(output), err
}
