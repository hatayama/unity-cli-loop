package automation

import (
	"context"
	"errors"
	"fmt"
	"os/exec"
	"path/filepath"
	"strings"
)

// gitMergeBase returns the merge-base commit of baseRef and headRef.
func gitMergeBase(ctx context.Context, repoRoot string, baseRef string, headRef string) (string, error) {
	command := exec.CommandContext(ctx, "git", "-C", repoRoot, "merge-base", baseRef, headRef)
	output, err := command.Output()
	if err != nil {
		return "", fmt.Errorf("git merge-base %s %s failed: %w", baseRef, headRef, err)
	}
	return strings.TrimSpace(string(output)), nil
}

// gitFileAtRef returns the file contents at ref. ok is false when the path is
// absent at that commit so callers can treat a newly added catalog as a
// structural change instead of a show error.
func gitFileAtRef(ctx context.Context, repoRoot string, ref string, path string) ([]byte, bool, error) {
	command := exec.CommandContext(ctx, "git", "-C", repoRoot, "show", ref+":"+path)
	command.Dir = filepath.Clean(repoRoot)
	output, err := command.Output()
	if err == nil {
		return output, true, nil
	}
	var exitErr *exec.ExitError
	if errors.As(err, &exitErr) {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return nil, false, fmt.Errorf("git show %s:%s interrupted: %w", ref, path, ctxErr)
		}
		return nil, false, nil
	}
	return nil, false, fmt.Errorf("git show %s:%s failed: %w", ref, path, err)
}

// gitFileChange is one file that differs between two commits or trees.
type gitFileChange struct {
	path    string
	removed bool
}

// gitChangesBetween lists the files that differ between two commits or trees. A renamed file is listed twice, as
// removed under its old name and as new under the other.
func gitChangesBetween(ctx context.Context, repoRoot string, base string, head string) ([]gitFileChange, error) {
	output, err := gitOutput(ctx, repoRoot, "diff", "--name-status", "-z", "--no-renames", base, head, "--")
	if err != nil {
		return nil, err
	}
	fields := splitNulTerminated(output)
	changes := []gitFileChange{}
	for index := 0; index+1 < len(fields); index += 2 {
		changes = append(changes, gitFileChange{removed: fields[index] == "D", path: fields[index+1]})
	}
	return changes, nil
}

func splitNulTerminated(output string) []string {
	if output == "" {
		return nil
	}
	return strings.Split(strings.TrimSuffix(output, "\x00"), "\x00")
}

// gitOutput runs git in repoRoot and returns what it printed; a failure carries what git said about it.
func gitOutput(ctx context.Context, repoRoot string, args ...string) (string, error) {
	command := exec.CommandContext(ctx, "git", append([]string{"-C", repoRoot}, args...)...)
	stderr := strings.Builder{}
	command.Stderr = &stderr
	output, err := command.Output()
	if err != nil {
		return "", fmt.Errorf("git %s failed: %w: %s", args[0], err, strings.TrimSpace(stderr.String()))
	}
	return string(output), nil
}
