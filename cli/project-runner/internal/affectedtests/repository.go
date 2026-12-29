package affectedtests

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"slices"
	"strconv"
	"strings"
)

// ComparisonError says why the project cannot be compared with an earlier revision, and what helps.
type ComparisonError struct {
	Message    string
	NextAction string
}

func (err *ComparisonError) Error() string {
	return err.Message
}

// repository is the git working tree that contains the project.
type repository struct {
	root string
}

// revision is a commit to compare the working tree with.
type revision struct {
	commit string
	// description names the commit for a reader.
	description string
}

func openRepository(ctx context.Context, folder string) (repository, error) {
	root, err := runGit(ctx, folder, "", "rev-parse", "--show-toplevel")
	if errors.Is(err, exec.ErrNotFound) {
		return repository{}, &ComparisonError{
			Message:    "git was not found, and it is what tells which files changed.",
			NextAction: "Install git, or name the tests to run with `--filter-type` and `--filter-value`.",
		}
	}
	if err != nil {
		return repository{}, &ComparisonError{
			Message:    fmt.Sprintf("git cannot tell which files of the project changed: %v", err),
			NextAction: "Run the command in a project that is in a git repository, or name the tests to run with `--filter-type` and `--filter-value`.",
		}
	}
	return repository{root: filepath.FromSlash(strings.TrimRight(root, "\r\n"))}, nil
}

// findBase returns the last commit, or the one where the current branch left since when that is not empty.
func (repo repository) findBase(ctx context.Context, since string) (revision, error) {
	head, err := runGit(ctx, repo.root, "", "rev-parse", "--verify", "--quiet", "HEAD^{commit}")
	if err != nil {
		return revision{}, &ComparisonError{
			Message:    "The git repository has no commit yet, so there is nothing to compare the files with.",
			NextAction: "Commit the project first, or run the tests without `--affected`.",
		}
	}
	if since == "" {
		return revision{commit: strings.TrimSpace(head), description: "HEAD"}, nil
	}
	if _, err := runGit(ctx, repo.root, "", "rev-parse", "--verify", "--quiet", "--end-of-options", since+"^{commit}"); err != nil {
		return revision{}, &ComparisonError{
			Message:    fmt.Sprintf("git knows no revision %q.", since),
			NextAction: "Pass a branch, a tag, or a commit that exists here; `git fetch` gets the branches of a remote.",
		}
	}
	base, err := runGit(ctx, repo.root, "", "merge-base", "--end-of-options", since, "HEAD")
	if err != nil {
		return revision{}, &ComparisonError{
			Message:    fmt.Sprintf("HEAD and %q have no commit in common.", since),
			NextAction: "Pass a revision that the current branch started from; in a shallow clone, fetch more history first.",
		}
	}
	commit := strings.TrimSpace(base)
	return revision{commit: commit, description: fmt.Sprintf("%.9s, where HEAD left %s", commit, since)}, nil
}

// fileChange is one file that differs from the revision.
type fileChange struct {
	// path is relative to the root of the repository, with forward slashes.
	path   string
	status fileStatus
	// standsForOthers says that the entry is a repository of its own or a link. git does not name the files behind it.
	standsForOthers bool
}

type fileStatus int

const (
	fileModified fileStatus = iota
	fileAdded
	fileDeleted
)

// findChanges returns the files of the working tree that differ from a commit, untracked ones included.
func (repo repository) findChanges(ctx context.Context, commit string) ([]fileChange, error) {
	// Why the explicit options: the configuration of the user can change what a plain diff reports.
	tracked, err := runGit(ctx, repo.root, "", "diff", "--raw", "--no-abbrev", "-z", "--no-renames", "--no-ext-diff",
		"--ignore-submodules=none", commit, "--")
	if err != nil {
		return nil, fmt.Errorf("git could not compare the files: %w", err)
	}
	untracked, err := runGit(ctx, repo.root, "", "ls-files", "--others", "--exclude-standard", "-z")
	if err != nil {
		return nil, fmt.Errorf("git could not list the new files: %w", err)
	}

	changes := []fileChange{}
	fields := splitNUL(tracked)
	for index := 0; index+1 < len(fields); index += 2 {
		changes = append(changes, parseChange(fields[index], fields[index+1]))
	}
	for _, path := range splitNUL(untracked) {
		changes = append(changes, fileChange{path: path, status: fileAdded})
	}
	return changes, nil
}

// parseChange reads what git says about a path: the modes of the file before and after, two full hashes, and a letter, as
// in ":100644 000000 <hash> <hash> D".
func parseChange(description string, path string) fileChange {
	change := fileChange{path: path, status: fileModified}
	for _, part := range strings.Fields(strings.TrimPrefix(description, ":")) {
		switch part {
		case "A":
			change.status = fileAdded
		case "D":
			change.status = fileDeleted
		case linkMode, repositoryMode:
			change.standsForOthers = true
		}
	}
	return change
}

// The modes that git gives to entries that are no files.
const (
	linkMode       = "120000"
	repositoryMode = "160000"
)

func splitNUL(output string) []string {
	return strings.FieldsFunc(output, func(mark rune) bool { return mark == 0 })
}

// readFiles returns the content that files had in a commit, by path.
func (repo repository) readFiles(ctx context.Context, commit string, paths []string) (map[string]string, error) {
	if len(paths) == 0 {
		return map[string]string{}, nil
	}
	request := strings.Builder{}
	for _, path := range paths {
		request.WriteString(commit + ":" + path + "\n")
	}
	answer, err := runGit(ctx, repo.root, request.String(), "cat-file", "--batch")
	if err != nil {
		return nil, fmt.Errorf("git could not read the earlier files: %w", err)
	}
	return parseBatch(answer, paths)
}

// parseBatch reads the answers of git cat-file --batch, one per asked path.
func parseBatch(answer string, asked []string) (map[string]string, error) {
	contents := map[string]string{}
	for _, path := range asked {
		header, rest, found := strings.Cut(answer, "\n")
		if !found {
			return nil, fmt.Errorf("git left out the earlier version of %s", path)
		}
		answer = rest
		size, err := strconv.Atoi(header[strings.LastIndexByte(header, ' ')+1:])
		if err != nil || size+1 > len(answer) {
			return nil, fmt.Errorf("git answered %q for the earlier version of %s", header, path)
		}
		contents[path] = answer[:size]
		answer = answer[size+1:]
	}
	return contents, nil
}

// runGit runs git in a folder and returns what it printed.
func runGit(ctx context.Context, folder string, input string, args ...string) (string, error) {
	command := exec.CommandContext(ctx, "git", args...)
	command.Dir = folder
	command.Env = gitEnvironment(os.Environ())
	command.Stdin = strings.NewReader(input)
	failure := bytes.Buffer{}
	command.Stderr = &failure
	output, err := command.Output()
	if err == nil {
		return string(output), nil
	}
	if reason := strings.TrimSpace(failure.String()); reason != "" {
		return "", fmt.Errorf("%s", reason)
	}
	return "", err
}

// gitEnvironment returns the variables for a git that finds the repository by its folder.
// Why drop some: git sets them for its hooks, and they would point at the repository or the index of the hook.
func gitEnvironment(variables []string) []string {
	kept := slices.DeleteFunc(slices.Clone(variables), func(variable string) bool {
		name, _, _ := strings.Cut(variable, "=")
		return slices.Contains([]string{"GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX", "GIT_COMMON_DIR"}, name)
	})
	// Without the optional locks, a git command of the user never finds the index locked by this one.
	return append(kept, "GIT_OPTIONAL_LOCKS=0", "LC_ALL=C")
}
