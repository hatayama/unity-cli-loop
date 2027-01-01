package automation

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"fmt"
	"io"
	"os"
	"path"
	"path/filepath"
	"regexp"
	"slices"
	"strings"
)

// releaseTriggerMarkerFolder is the folder under a package root for files that exist only so that release-please
// counts a commit as a change of that package.
const releaseTriggerMarkerFolder = "release-triggers"

var releaseTriggerMarkerName = regexp.MustCompile(`^[0-9a-f]{20}$`)

// releaseTriggerMarkerUpdate is what has to change in one package's marker folder.
type releaseTriggerMarkerUpdate struct {
	add     string
	remove  []string
	restore []string
}

// RunReleaseTriggerMarker stages a marker file in every package that the branch's change to shared release inputs
// reaches. The change is what the next commit would hold, compared with where the branch left baseRef.
//
// The result depends on those two states alone: a package the change reaches holds the marker of this change and no
// other, and any other package holds what it holds at the base. So a run repairs whatever an earlier commit, an
// abandoned commit or a revert left behind.
//
// Why repoRoot is not looked up: in a linked worktree Git hands GIT_DIR to its hooks, and Git then takes the current
// folder for the root.
func RunReleaseTriggerMarker(ctx context.Context, stdout io.Writer, stderr io.Writer, repoRoot string, baseRef string) int {
	updates, base, err := planReleaseTriggerMarkers(ctx, repoRoot, baseRef)
	if err != nil {
		writeReleaseTriggerLine(stderr, err)
		return 1
	}
	if len(updates) == 0 {
		writeReleaseTriggerLine(stdout, "Release trigger markers are up to date.")
		return 0
	}
	// Why refuse: for a commit of named files Git runs the hook on a temporary index. The markers would be in the
	// commit, but the real index would still hold their opposite, and the next commit would take them out again.
	if strings.HasPrefix(filepath.Base(os.Getenv("GIT_INDEX_FILE")), "next-index-") {
		writeReleaseTriggerLine(stderr, "This commit needs release trigger markers, which cannot be added to a commit of named files. "+
			"Stage the files, run `scripts/stamp-release-inputs.sh`, and commit without naming files.")
		return 1
	}
	for _, update := range updates {
		if err := applyReleaseTriggerMarkerUpdate(ctx, repoRoot, base, update); err != nil {
			writeReleaseTriggerLine(stderr, fmt.Errorf("failed to update the release trigger markers: %w", err))
			return 1
		}
		if update.add != "" {
			writeReleaseTriggerLine(stdout, "Staged "+update.add)
		}
	}
	return 0
}

// planReleaseTriggerMarkers returns the updates the staged files need, and the commit they are compared with.
func planReleaseTriggerMarkers(ctx context.Context, repoRoot string, baseRef string) ([]releaseTriggerMarkerUpdate, string, error) {
	if repoRoot == "" || baseRef == "" {
		return nil, "", errors.New("--repository-root and --base are required")
	}
	// Why the merged branch counts as well: while a merge is being committed, the staged files already hold its
	// changes, and they are not changes of this branch.
	heads := []string{"HEAD"}
	if _, err := gitOutput(ctx, repoRoot, "rev-parse", "--verify", "--quiet", "MERGE_HEAD"); err == nil {
		heads = append(heads, "MERGE_HEAD")
	}
	base, err := gitMergeBase(ctx, repoRoot, baseRef, heads...)
	if err != nil {
		return nil, "", fmt.Errorf("failed to resolve merge-base (ULOOP_RELEASE_TRIGGER_BASE names another base than origin/main): %w", err)
	}
	stagedTree, err := gitOutput(ctx, repoRoot, "write-tree")
	if err != nil {
		return nil, "", fmt.Errorf("failed to read the staged files: %w", err)
	}
	stagedTree = strings.TrimSpace(stagedTree)
	marker, reached, err := releaseTriggerMarkerFor(ctx, repoRoot, base, stagedTree)
	if err != nil {
		return nil, "", err
	}

	updates := []releaseTriggerMarkerUpdate{}
	for _, root := range releaseTriggerRoots() {
		folder := path.Join(root, releaseTriggerMarkerFolder)
		staged, err := releaseTriggerMarkersIn(ctx, repoRoot, stagedTree, folder)
		if err != nil {
			return nil, "", err
		}
		wanted := []string{path.Join(folder, marker)}
		if !reached[root] {
			if wanted, err = releaseTriggerMarkersIn(ctx, repoRoot, base, folder); err != nil {
				return nil, "", err
			}
		}
		update := releaseTriggerMarkerUpdate{remove: withoutStrings(staged, wanted)}
		missing := withoutStrings(wanted, staged)
		if reached[root] && len(missing) == 1 {
			update.add = missing[0]
		} else {
			update.restore = missing
		}
		if len(update.remove)+len(missing) > 0 {
			updates = append(updates, update)
		}
	}
	return updates, base, nil
}

// releaseTriggerMarkerFor names the marker of the change from base to tree, and tells which package roots it reaches.
//
// Why the base belongs to the name: the same change can come back after it was reverted, and a marker that is there
// already would leave the second commit without one.
func releaseTriggerMarkerFor(ctx context.Context, repoRoot string, base string, tree string) (string, map[string]bool, error) {
	changes, err := gitChangesBetween(ctx, repoRoot, base, tree)
	if err != nil {
		return "", nil, fmt.Errorf("failed to inspect changed files: %w", err)
	}
	// Why files inside a package do not stand in for its marker: a later commit can take them back, and nothing would
	// look at the shared change again.
	outside := []string{}
	for _, change := range changes {
		if !isUnderAnyRoot(change.path, releaseTriggerRoots()) {
			outside = append(outside, change.path)
		}
	}
	outside, _, err = filterDescriptionOnlyCatalogChange(ctx, repoRoot, base, tree, outside)
	if err != nil {
		return "", nil, err
	}

	reached := map[string]bool{}
	inputs := map[string]bool{}
	for _, violation := range AnalyzeReleaseTriggerGuard(outside).Violations {
		for _, root := range violation.MissingTriggerRoots {
			reached[root] = true
		}
		for _, input := range violation.ChangedInputs {
			inputs[input] = true
		}
	}
	name := sha256.New()
	_, _ = fmt.Fprintln(name, base)
	for _, change := range changes {
		if inputs[change.path] {
			_, _ = fmt.Fprintln(name, change.versions, change.path)
		}
	}
	return hex.EncodeToString(name.Sum(nil))[:20], reached, nil
}

// releaseTriggerMarkersIn lists the markers a commit or tree holds in folder. Other files there are not ours.
func releaseTriggerMarkersIn(ctx context.Context, repoRoot string, tree string, folder string) ([]string, error) {
	output, err := gitOutput(ctx, repoRoot, "ls-tree", "-z", "--name-only", tree, folder+"/")
	if err != nil {
		return nil, fmt.Errorf("failed to list release trigger markers: %w", err)
	}
	markers := []string{}
	for _, file := range splitNulTerminated(output) {
		if isReleaseTriggerMarker(file) {
			markers = append(markers, file)
		}
	}
	return markers, nil
}

func isReleaseTriggerMarker(file string) bool {
	return path.Base(path.Dir(file)) == releaseTriggerMarkerFolder && releaseTriggerMarkerName.MatchString(path.Base(file))
}

func applyReleaseTriggerMarkerUpdate(ctx context.Context, repoRoot string, base string, update releaseTriggerMarkerUpdate) error {
	if len(update.remove) > 0 {
		if _, err := gitOutput(ctx, repoRoot, append([]string{"rm", "--force", "--quiet", "--"}, update.remove...)...); err != nil {
			return err
		}
	}
	if len(update.restore) > 0 {
		if _, err := gitOutput(ctx, repoRoot, append([]string{"checkout", "--quiet", base, "--"}, update.restore...)...); err != nil {
			return err
		}
	}
	if update.add == "" {
		return nil
	}

	absolutePath := filepath.Join(repoRoot, filepath.FromSlash(update.add))
	if err := os.MkdirAll(filepath.Dir(absolutePath), 0o755); err != nil {
		return err
	}
	// Why the name is the whole content: Git takes a removed and an added file with similar content for a rename, and
	// two branches that rename one file differently are a conflict.
	if err := os.WriteFile(absolutePath, []byte(path.Base(update.add)+"\n"), 0o644); err != nil {
		return err
	}
	_, err := gitOutput(ctx, repoRoot, "add", "--force", "--", update.add)
	return err
}

// releaseTriggerRoots lists every package root that a shared release input can reach.
func releaseTriggerRoots() []string {
	roots := []string{}
	for _, rule := range releaseTriggerRules {
		roots = append(roots, withoutStrings(rule.triggerRoots, roots)...)
	}
	return roots
}

func isUnderAnyRoot(file string, roots []string) bool {
	return slices.ContainsFunc(roots, func(root string) bool { return strings.HasPrefix(file, root) })
}

func withoutStrings(values []string, excluded []string) []string {
	kept := []string{}
	for _, value := range values {
		if !slices.Contains(excluded, value) {
			kept = append(kept, value)
		}
	}
	return kept
}
