package automation

import (
	"context"
	"errors"
	"fmt"
	"io"
	"os"
	"path"
	"path/filepath"
	"sort"
	"strings"
)

// releaseTriggerMarkerFolder is the folder under a package root for files that exist only so that release-please
// counts a commit as a change of that package.
const releaseTriggerMarkerFolder = "release-triggers"

// RunReleaseTriggerMarker stages a marker file in every release that the branch's change reaches without touching its
// package root. The change is what the next commit would hold, compared with where the branch left baseRef.
//
// Why repoRoot is not looked up: in a linked worktree Git hands GIT_DIR to its hooks, and Git then takes the current
// folder for the root.
func RunReleaseTriggerMarker(ctx context.Context, stdout io.Writer, stderr io.Writer, repoRoot string, baseRef string) int {
	markers, err := addMissingReleaseTriggerMarkers(ctx, repoRoot, baseRef)
	if err != nil {
		writeReleaseTriggerLine(stderr, err)
		return 1
	}
	if len(markers) == 0 {
		writeReleaseTriggerLine(stdout, "No release trigger marker is needed.")
		return 0
	}
	for _, marker := range markers {
		writeReleaseTriggerLine(stdout, "Staged "+marker)
	}
	return 0
}

func addMissingReleaseTriggerMarkers(ctx context.Context, repoRoot string, baseRef string) ([]string, error) {
	if repoRoot == "" || baseRef == "" {
		return nil, errors.New("--repository-root and --base are required")
	}
	mergeBase, err := gitMergeBase(ctx, repoRoot, baseRef, "HEAD")
	if err != nil {
		return nil, fmt.Errorf("failed to resolve merge-base: %w", err)
	}
	stagedTree, err := gitOutput(ctx, repoRoot, "write-tree")
	if err != nil {
		return nil, fmt.Errorf("failed to read the staged files: %w", err)
	}
	stagedTree = strings.TrimSpace(stagedTree)
	result, err := analyzeReleaseTriggerChange(ctx, repoRoot, mergeBase, stagedTree)
	if err != nil {
		return nil, err
	}

	markers := []string{}
	for _, root := range missingReleaseTriggerRoots(result) {
		marker, err := replaceReleaseTriggerMarkers(ctx, repoRoot, root, stagedTree)
		if err != nil {
			return nil, err
		}
		markers = append(markers, marker)
	}
	return markers, nil
}

func missingReleaseTriggerRoots(result ReleaseTriggerGuardResult) []string {
	seen := map[string]bool{}
	roots := []string{}
	for _, violation := range result.Violations {
		for _, root := range violation.MissingTriggerRoots {
			if seen[root] {
				continue
			}
			seen[root] = true
			roots = append(roots, root)
		}
	}
	sort.Strings(roots)
	return roots
}

// replaceReleaseTriggerMarkers stages one new marker under root and removes those of earlier changes, which have done
// their work once they are merged.
func replaceReleaseTriggerMarkers(ctx context.Context, repoRoot string, root string, stagedTree string) (string, error) {
	folder := path.Join(root, releaseTriggerMarkerFolder)
	if _, err := gitOutput(ctx, repoRoot, "rm", "-r", "--quiet", "--ignore-unmatch", "--", folder); err != nil {
		return "", fmt.Errorf("failed to remove earlier release trigger markers: %w", err)
	}

	// Why the staged tree is the name: no two branches hold the same one, so two branches never write the same file.
	// Why it is the whole content: Git takes a removed and an added file with similar content for a rename, and two
	// branches that rename one file differently are a conflict.
	marker := path.Join(folder, stagedTree)
	absolutePath := filepath.Join(repoRoot, filepath.FromSlash(marker))
	if err := os.MkdirAll(filepath.Dir(absolutePath), 0o755); err != nil {
		return "", fmt.Errorf("failed to write the release trigger marker: %w", err)
	}
	if err := os.WriteFile(absolutePath, []byte(stagedTree+"\n"), 0o644); err != nil {
		return "", fmt.Errorf("failed to write the release trigger marker: %w", err)
	}
	if _, err := gitOutput(ctx, repoRoot, "add", "--", marker); err != nil {
		return "", fmt.Errorf("failed to stage the release trigger marker: %w", err)
	}
	return marker, nil
}
