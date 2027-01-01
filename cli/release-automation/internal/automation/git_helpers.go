package automation

import (
	"context"
	"errors"
	"fmt"
	"os/exec"
	"path/filepath"
	"strings"
)

// gitMergeBase returns the merge-base commit of baseRef and the merge of all headRefs.
func gitMergeBase(ctx context.Context, repoRoot string, baseRef string, headRefs ...string) (string, error) {
	command := exec.CommandContext(ctx, "git", append([]string{"-C", repoRoot, "merge-base", baseRef}, headRefs...)...)
	output, err := command.Output()
	if err != nil {
		return "", fmt.Errorf("git merge-base %s %s failed: %w", baseRef, strings.Join(headRefs, " "), err)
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

// gitFileChange is one file that differs between two commits or trees. versions holds the modes and contents on both
// sides as Git prints them.
type gitFileChange struct {
	path     string
	versions string
}

func (change gitFileChange) isRemoval() bool {
	return strings.HasSuffix(change.versions, " D")
}

// gitChangesBetween lists the files that differ between two commits or trees. A renamed file is listed twice, under
// its old and its new name.
func gitChangesBetween(ctx context.Context, repoRoot string, base string, head string) ([]gitFileChange, error) {
	output, err := gitOutput(ctx, repoRoot, "diff", "--raw", "-z", "--no-abbrev", "--no-renames", base, head, "--")
	if err != nil {
		return nil, err
	}
	fields := splitNulTerminated(output)
	changes := []gitFileChange{}
	for index := 0; index+1 < len(fields); index += 2 {
		changes = append(changes, gitFileChange{versions: fields[index], path: fields[index+1]})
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
