package affectedtests

import (
	"context"
	"errors"
	"os"
	"os/exec"
	"path/filepath"
	"slices"
	"strings"
	"testing"
)

// gitProject is a project in a repository of its own.
type gitProject struct {
	t    *testing.T
	root string
}

func newGitProject(t *testing.T) gitProject {
	t.Helper()
	project := gitProject{t: t, root: t.TempDir()}
	project.git("init", "-q", "-b", "main")
	project.git("config", "user.name", "Test")
	project.git("config", "user.email", "test@example.com")
	project.git("config", "commit.gpgsign", "false")
	return project
}

func (project gitProject) git(args ...string) {
	project.t.Helper()
	command := exec.Command("git", args...)
	command.Dir = project.root
	if output, err := command.CombinedOutput(); err != nil {
		project.t.Fatalf("git %v: %v\n%s", args, err, output)
	}
}

func (project gitProject) write(path string, content string) {
	project.t.Helper()
	target := filepath.Join(project.root, filepath.FromSlash(path))
	if err := os.MkdirAll(filepath.Dir(target), 0o755); err != nil {
		project.t.Fatal(err)
	}
	if err := os.WriteFile(target, []byte(content), 0o644); err != nil {
		project.t.Fatal(err)
	}
}

func (project gitProject) remove(path string) {
	project.t.Helper()
	if err := os.Remove(filepath.Join(project.root, filepath.FromSlash(path))); err != nil {
		project.t.Fatal(err)
	}
}

func (project gitProject) commit(paths ...string) {
	project.t.Helper()
	project.git(append([]string{"add", "--"}, paths...)...)
	project.git("commit", "-q", "-m", "Change")
}

func (project gitProject) findChanges(since string) string {
	project.t.Helper()
	changes, err := FindChanges(context.Background(), project.root, since)
	if err != nil {
		project.t.Fatal(err)
	}
	found := []string{}
	for _, file := range changes.files {
		status := map[fileStatus]string{fileAdded: "+", fileModified: "~", fileDeleted: "-"}[file.status]
		found = append(found, status+file.name+"("+file.former+")")
	}
	slices.Sort(found)
	return strings.Join(found, " ")
}

// Verifies which files count as changed since the last commit, and that scripts and their .meta files come with their
// earlier content.
func TestFindChangesComparesWithTheLastCommit(t *testing.T) {
	project := newGitProject(t)
	project.write("Assets/Kept.cs", "kept")
	project.write("Assets/Edited.cs", "before")
	project.write("Assets/Edited.cs.meta", "before")
	project.write("Assets/Data.txt.meta", "before")
	project.write("Assets/Staged.cs", "before")
	project.write("Assets/Removed 敵.cs", "before")
	project.write("Assets/Moved.cs", "moved")
	project.write("Assets/Moved.cs.meta", "moved")
	project.write("Assets/Data.txt", "before")
	project.write(".gitignore", "Ignored.cs\n")
	project.commit("Assets", ".gitignore")

	project.write("Assets/Edited.cs", "after")
	project.write("Assets/Edited.cs.meta", "after")
	project.write("Assets/Data.txt.meta", "after")
	project.write("Assets/Staged.cs", "after")
	project.git("add", "--", "Assets/Staged.cs")
	project.remove("Assets/Removed 敵.cs")
	project.git("mv", "Assets/Moved.cs", "Assets/Renamed.cs")
	project.git("mv", "Assets/Moved.cs.meta", "Assets/Renamed.cs.meta")
	project.write("Assets/Data.txt", "after")
	project.write("Assets/New.cs", "new")
	project.write("Assets/Ignored.cs", "new")

	want := "+Assets/New.cs() +Assets/Renamed.cs() +Assets/Renamed.cs.meta() " +
		"-Assets/Moved.cs(moved) -Assets/Moved.cs.meta(moved) -Assets/Removed 敵.cs(before) " +
		"~Assets/Data.txt() ~Assets/Data.txt.meta() ~Assets/Edited.cs(before) ~Assets/Edited.cs.meta(before) ~Assets/Staged.cs(before)"
	if got := project.findChanges(""); got != want {
		t.Fatalf("changes = %s\nwant      %s", got, want)
	}
}

// Verifies that a revision to compare with means where the branch left it, uncommitted work included.
func TestFindChangesComparesWithWhereTheBranchBegan(t *testing.T) {
	project := newGitProject(t)
	project.write("Assets/Shared.cs", "first")
	project.commit("Assets")
	project.git("switch", "-q", "-c", "topic")
	project.write("Assets/Committed.cs", "new")
	project.commit("Assets")
	project.git("switch", "-q", "main")
	project.write("Assets/Shared.cs", "changed on main only")
	project.commit("Assets")
	project.git("switch", "-q", "topic")
	project.write("Assets/Uncommitted.cs", "new")

	if got, want := project.findChanges("main"), "+Assets/Committed.cs() +Assets/Uncommitted.cs()"; got != want {
		t.Fatalf("changes since main = %s, want %s", got, want)
	}
	if got, want := project.findChanges(""), "+Assets/Uncommitted.cs()"; got != want {
		t.Fatalf("changes since the last commit = %s, want %s", got, want)
	}
}

// Verifies that files keep the names a reader of the project knows when the project is a part of its repository.
func TestFindChangesNamesFilesFromTheProject(t *testing.T) {
	project := newGitProject(t)
	project.write("Game/Assets/A.cs", "a")
	project.write("README.md", "a")
	project.commit("Game", "README.md")
	project.write("Game/Assets/A.cs", "b")
	project.write("README.md", "b")

	inside := gitProject{t: t, root: filepath.Join(project.root, "Game")}
	if got, want := inside.findChanges(""), "~../README.md() ~Assets/A.cs(a)"; got != want {
		t.Fatalf("changes = %s, want %s", got, want)
	}
}

// Verifies that a change in a repository inside the project, or behind a link, can affect everything, because git names
// only the folder or the link.
func TestSelectRunsEverythingForFilesThatGitDoesNotName(t *testing.T) {
	project := newGitProject(t)
	nested := newGitProject(t)
	nested.write("Code.cs", "class Code { }")
	nested.commit("Code.cs")
	project.git("-c", "protocol.file.allow=always", "submodule", "--quiet", "add", nested.root, "Packages/nested")
	project.commit()
	link := filepath.Join(project.root, "Packages", "linked")
	if err := os.Symlink(nested.root, link); err != nil {
		t.Logf("no links here: %v", err)
	} else {
		project.commit("Packages/linked")
	}
	if got := project.findChanges(""); got != "" {
		t.Fatalf("changes = %s, want none", got)
	}

	project.git("clone", "-q", nested.root, "Packages/cloned")
	project.checkWholeSuiteReason("Packages/cloned")
	project.write("Packages/nested/New.cs", "class New { }")
	project.checkWholeSuiteReason("Packages/nested")
	project.git("rm", "-q", "-f", "Packages/nested")
	project.checkWholeSuiteReason("Packages/nested")
	project.git("commit", "-q", "-m", "Change")
	if err := os.Remove(link); err == nil {
		project.checkWholeSuiteReason("Packages/linked")
	}

	other := newGitProject(t)
	other.write("Assets/A.cs", "class A { }")
	other.commit("Assets")
	if err := os.Symlink(project.root, filepath.Join(other.root, "Packages")); err == nil {
		other.checkWholeSuiteReason("Packages")
	}
}

// Verifies the same for the folder of a package outside the project, whether git names that folder or one around it.
func TestSelectRunsEverythingForPackagesThatGitDoesNotName(t *testing.T) {
	outer := newGitProject(t)
	nested := newGitProject(t)
	nested.write("Tools/Code.cs", "class Code { }")
	nested.commit("Tools")
	outer.write("Game/Assets/A.cs", "class A { }")
	outer.git("-c", "protocol.file.allow=always", "submodule", "--quiet", "add", nested.root, "Shared")
	outer.git("-c", "protocol.file.allow=always", "submodule", "--quiet", "add", nested.root, "Unused")
	outer.commit("Game")
	project := gitProject{t: t, root: filepath.Join(outer.root, "Game")}
	packages := []Package{
		{Name: "com.example.shared", Folder: "../Shared/Tools"},
		{Name: "com.example.linked", Folder: "../Linked/Tools"},
		{Name: "com.example.cloned", Folder: "../Cloned"},
	}

	outer.write("Unused/Tools/New.cs", "class New { }")
	project.checkWholeSuiteReason("", packages...)
	outer.write("Shared/Tools/New.cs", "class New { }")
	project.checkWholeSuiteReason("../Shared", packages...)
	outer.remove("Shared/Tools/New.cs")
	link := filepath.Join(outer.root, "Linked")
	if err := os.Symlink(nested.root, link); err != nil {
		t.Logf("no links here: %v", err)
	} else {
		project.checkWholeSuiteReason("../Linked", packages...)
		if err := os.Remove(link); err != nil {
			t.Fatal(err)
		}
	}
	outer.git("clone", "-q", nested.root, "Cloned")
	project.checkWholeSuiteReason("../Cloned", packages...)
}

// checkWholeSuiteReason expects every test to be affected because of a changed file, or not all of them when it is empty.
func (project gitProject) checkWholeSuiteReason(changed string, packages ...Package) {
	project.t.Helper()
	changes, err := FindChanges(context.Background(), project.root, "")
	if err != nil {
		project.t.Fatal(err)
	}
	selection, err := changes.Select(Project{Assemblies: testAssemblies, Packages: packages})
	if err != nil {
		project.t.Fatal(err)
	}
	if got, _, _ := strings.Cut(selection.WholeSuiteReason, " changed"); got != changed {
		project.t.Fatalf("whole suite reason = %q, want one about %q", selection.WholeSuiteReason, changed)
	}
}

// Verifies that a project git cannot compare is reported as such, with a way out.
func TestFindChangesSaysWhyItCannotCompare(t *testing.T) {
	outside := gitProject{t: t, root: t.TempDir()}
	empty := newGitProject(t)
	committed := newGitProject(t)
	committed.write("a", "a")
	committed.commit("a")
	committed.git("switch", "-q", "--orphan", "unrelated")
	committed.write("b", "b")
	committed.commit("b")
	for _, testCase := range []struct {
		name    string
		project gitProject
		since   string
		want    string
	}{
		{"no repository", outside, "", "not a git repository"},
		{"no commit", empty, "", "no commit yet"},
		{"unknown revision", committed, "nowhere", `no revision "nowhere"`},
		{"an option for a revision", committed, "--all", `no revision "--all"`},
		{"unrelated history", committed, "main", "no commit in common"},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			_, err := FindChanges(context.Background(), testCase.project.root, testCase.since)
			var comparison *ComparisonError
			if !errors.As(err, &comparison) {
				t.Fatalf("error = %v, want a comparison error", err)
			}
			if !strings.Contains(comparison.Message, testCase.want) || comparison.NextAction == "" {
				t.Fatalf("error = %+v, want a message with %q and a next action", comparison, testCase.want)
			}
		})
	}
}

// Verifies that a command run by a git hook still compares the project's own repository.
func TestFindChangesIgnoresTheRepositoryOfAHook(t *testing.T) {
	project := newGitProject(t)
	project.write("Assets/A.cs", "a")
	project.commit("Assets")
	project.write("Assets/A.cs", "b")
	t.Setenv("GIT_DIR", filepath.Join(t.TempDir(), "other"))
	t.Setenv("GIT_INDEX_FILE", filepath.Join(t.TempDir(), "index"))

	if got, want := project.findChanges(""), "~Assets/A.cs(a)"; got != want {
		t.Fatalf("changes = %s, want %s", got, want)
	}
}
