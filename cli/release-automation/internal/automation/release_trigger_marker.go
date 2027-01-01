package automation

import (
	"context"
	"crypto/rand"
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

// ReleaseTriggerMarkerConfig says which checkout to look at and what its branch will be merged into.
//
// Why the root is not looked up: in a linked worktree Git hands GIT_DIR to its hooks, and Git then takes the current
// folder for the root.
type ReleaseTriggerMarkerConfig struct {
	RepositoryRoot string
	BaseRef        string
	// CheckOnly reports what is missing and changes nothing. Why the commit hook needs it: a hook that stages files
	// leaves them behind when the commit is given up, and for a commit of named files Git throws its staging away.
	CheckOnly bool
}

// releaseTriggerMarkerUpdate is what has to change in one package's marker folder.
type releaseTriggerMarkerUpdate struct {
	folder  string
	add     bool
	remove  []string
	restore []string
}

// RunReleaseTriggerMarker stages a marker file in every package that the branch's change to shared release inputs
// reaches. The change is what the next commit would hold, compared with where the branch left its target.
//
// A package the change reaches holds a marker that neither that point nor the target has. So a marker counts no longer
// once the target has got it through another branch. Any other package holds what it held where the branch left.
func RunReleaseTriggerMarker(ctx context.Context, stdout io.Writer, stderr io.Writer, config ReleaseTriggerMarkerConfig) int {
	updates, base, err := planReleaseTriggerMarkers(ctx, config.RepositoryRoot, config.BaseRef)
	if err != nil {
		writeReleaseTriggerLine(stderr, err)
		return 1
	}
	if len(updates) == 0 {
		writeReleaseTriggerLine(stdout, "Release trigger markers are up to date.")
		return 0
	}
	if config.CheckOnly {
		writeReleaseTriggerLine(stderr, "The release trigger markers do not match this branch's change to shared release inputs. "+
			"Stage the change, run `scripts/stamp-release-inputs.sh`, then commit what is staged without naming files.")
		return 1
	}
	for _, update := range updates {
		if err := applyReleaseTriggerMarkerUpdate(ctx, config.RepositoryRoot, base, update); err != nil {
			writeReleaseTriggerLine(stderr, fmt.Errorf("failed to update the release trigger markers: %w", err))
			return 1
		}
		writeReleaseTriggerLine(stdout, "Updated "+update.folder)
	}
	return 0
}

// planReleaseTriggerMarkers returns the updates the staged files need, and the commit they are compared with.
func planReleaseTriggerMarkers(ctx context.Context, repoRoot string, baseRef string) ([]releaseTriggerMarkerUpdate, string, error) {
	if repoRoot == "" || baseRef == "" {
		return nil, "", errors.New("--repository-root and --base are required")
	}
	// Why resolved once: another worktree can move the target while the steps below read it.
	target, err := gitOutput(ctx, repoRoot, "rev-parse", "--verify", baseRef+"^{commit}")
	if err != nil {
		return nil, "", fmt.Errorf("failed to resolve the target (ULOOP_RELEASE_TRIGGER_BASE names another one than origin/main): %w", err)
	}
	target = strings.TrimSpace(target)
	base, err := gitMergeBase(ctx, repoRoot, target, "HEAD")
	if err != nil {
		return nil, "", fmt.Errorf("failed to resolve merge-base (ULOOP_RELEASE_TRIGGER_BASE names another base than origin/main): %w", err)
	}
	stagedTree, err := gitOutput(ctx, repoRoot, "write-tree")
	if err != nil {
		return nil, "", fmt.Errorf("failed to read the staged files: %w", err)
	}
	stagedTree = strings.TrimSpace(stagedTree)
	reached, err := packagesReachedByChange(ctx, repoRoot, base, stagedTree)
	if err != nil {
		return nil, "", err
	}

	updates := []releaseTriggerMarkerUpdate{}
	for _, root := range releaseTriggerRoots() {
		folder := path.Join(root, releaseTriggerMarkerFolder)
		atBase, err := releaseTriggerMarkersIn(ctx, repoRoot, base, folder)
		if err != nil {
			return nil, "", err
		}
		staged, err := releaseTriggerMarkersIn(ctx, repoRoot, stagedTree, folder)
		if err != nil {
			return nil, "", err
		}
		atTarget, err := releaseTriggerMarkersIn(ctx, repoRoot, target, folder)
		if err != nil {
			return nil, "", err
		}
		if update := planReleaseTriggerMarkerUpdate(folder, slices.Contains(reached, root), atBase, atTarget, staged); update != nil {
			updates = append(updates, *update)
		}
	}
	return updates, base, nil
}

// planReleaseTriggerMarkerUpdate returns nil when the folder is as it should be. atBase is what the folder held where
// the branch left its target, atTarget what it holds at the target now.
func planReleaseTriggerMarkerUpdate(folder string, reached bool, atBase []string, atTarget []string, staged []string) *releaseTriggerMarkerUpdate {
	own := withoutStrings(staged, atBase)
	if reached {
		// Why the target as well: a branch on top of another one shares its marker. Once the other one is merged, that
		// marker adds nothing any more.
		if len(withoutStrings(own, atTarget)) > 0 {
			return nil
		}
		// The earlier markers have done their work, so they go whenever a new one comes.
		return &releaseTriggerMarkerUpdate{folder: folder, add: true, remove: staged}
	}
	missing := withoutStrings(atBase, staged)
	if len(own)+len(missing) == 0 {
		return nil
	}
	return &releaseTriggerMarkerUpdate{folder: folder, remove: own, restore: missing}
}

// packagesReachedByChange lists the package roots that the shared inputs changed between base and tree reach.
func packagesReachedByChange(ctx context.Context, repoRoot string, base string, tree string) ([]string, error) {
	changes, err := gitChangesBetween(ctx, repoRoot, base, tree)
	if err != nil {
		return nil, fmt.Errorf("failed to inspect changed files: %w", err)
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
		return nil, err
	}

	reached := []string{}
	for _, violation := range AnalyzeReleaseTriggerGuard(outside).Violations {
		reached = append(reached, violation.MissingTriggerRoots...)
	}
	return reached, nil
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
	if !update.add {
		return nil
	}

	// Why a random name: two branches must never write the same marker, not even for the same change. The second one
	// to be merged would add nothing.
	random := make([]byte, 10)
	_, _ = rand.Read(random)
	name := hex.EncodeToString(random)
	absoluteFolder := filepath.Join(repoRoot, filepath.FromSlash(update.folder))
	if err := os.MkdirAll(absoluteFolder, 0o755); err != nil {
		return err
	}
	// Why the name is the whole content: Git takes a removed and an added file with similar content for a rename, and
	// two branches that rename one file differently are a conflict.
	if err := os.WriteFile(filepath.Join(absoluteFolder, name), []byte(name+"\n"), 0o644); err != nil {
		return err
	}
	_, err := gitOutput(ctx, repoRoot, "add", "--force", "--", path.Join(update.folder, name))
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
