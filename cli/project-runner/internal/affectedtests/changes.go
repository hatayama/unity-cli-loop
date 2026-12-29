// Package affectedtests finds the test classes that a change to a Unity project can affect. It asks git which files
// changed, and reads from the code which types use the changed ones, so no test has to run first.
package affectedtests

import (
	"context"
	"os"
	"path/filepath"
	"strings"
)

// Changes are the files of a project that differ from an earlier revision.
type Changes struct {
	comparedWith string
	projectRoot  string
	files        []changedFile
}

type changedFile struct {
	// name is the path from the project root, with forward slashes.
	name   string
	path   string
	status fileStatus
	// standsForOthers says that git names the entry in place of the files behind it.
	standsForOthers bool
	// former is the earlier content of a script or its .meta file; empty when there was none, and for every other file.
	former string
}

// nameForUnity is the path from the project root, or an absolute one outside the project.
func (file changedFile) nameForUnity() string {
	if strings.HasPrefix(file.name, "../") {
		return filepath.ToSlash(file.path)
	}
	return file.name
}

// FindChanges asks git which files differ from the last commit, uncommitted and new ones included. When since is
// not empty, it compares with the commit where the current branch left that revision instead. A project that cannot
// be compared yields a *ComparisonError.
func FindChanges(ctx context.Context, projectRoot string, since string) (Changes, error) {
	projectRoot = resolveLinks(projectRoot)
	repo, err := openRepository(ctx, projectRoot)
	if err != nil {
		return Changes{}, err
	}
	base, err := repo.findBase(ctx, since)
	if err != nil {
		return Changes{}, err
	}
	found, err := repo.findChanges(ctx, base.commit)
	if err != nil {
		return Changes{}, err
	}

	read := []string{}
	for _, change := range found {
		_, isSettings := cutScriptSettings(change.path)
		if change.status != fileAdded && (isSettings || isScript(change.path)) {
			read = append(read, change.path)
		}
	}
	former, err := repo.readFiles(ctx, base.commit, read)
	if err != nil {
		return Changes{}, err
	}

	changes := Changes{comparedWith: base.description, projectRoot: projectRoot}
	for _, change := range found {
		path := filepath.Join(repo.root, filepath.FromSlash(change.path))
		changes.files = append(changes.files, changedFile{
			name:            nameFrom(projectRoot, path),
			path:            path,
			status:          change.status,
			standsForOthers: change.standsForOthers,
			former:          former[change.path],
		})
	}
	return changes, nil
}

// ComparedWith names the earlier revision for a reader.
func (changes Changes) ComparedWith() string {
	return changes.comparedWith
}

// FileCount is the number of changed files, those outside the project included.
func (changes Changes) FileCount() int {
	return len(changes.files)
}

// RemovedScripts are the paths of the removed scripts, from the project root or absolute. Select needs to know which
// assembly each one belonged to, and only Unity can tell.
func (changes Changes) RemovedScripts() []string {
	scripts := []string{}
	for _, file := range changes.files {
		if file.status == fileDeleted && isScript(file.name) {
			scripts = append(scripts, file.nameForUnity())
		}
	}
	return scripts
}

func isScript(path string) bool {
	return strings.EqualFold(filepath.Ext(path), ".cs")
}

// nameFrom returns the path from a folder, with forward slashes.
func nameFrom(folder string, path string) string {
	relative, err := filepath.Rel(folder, path)
	if err != nil {
		return filepath.ToSlash(path)
	}
	return filepath.ToSlash(relative)
}

// resolveLinks returns the path without symbolic links, which git leaves out of the paths it prints.
func resolveLinks(path string) string {
	resolved, err := filepath.EvalSymlinks(path)
	if err != nil {
		return filepath.Clean(path)
	}
	return resolved
}

func isFolder(path string) bool {
	info, err := os.Stat(path)
	return err == nil && info.IsDir()
}
