package projectcreate

import (
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"
	"slices"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/heldfile"
)

// preparedFolder is the folder of a new project, and what was in it before.
type preparedFolder struct {
	path   string
	before []string
}

// prepareFolder makes the folder and gives it a .gitignore unless it has one. Why before Unity runs: a place that
// cannot be written to is noticed at once, and while there is nothing half done.
func prepareFolder(path string) (preparedFolder, error) {
	if err := os.MkdirAll(path, 0o755); err != nil {
		return preparedFolder{}, fmt.Errorf("make the folder of the project: %w", err)
	}
	before, err := namesInFolder(path)
	if err != nil {
		return preparedFolder{}, err
	}
	folder := preparedFolder{path: path, before: before}
	if err := addGitignore(path); err != nil {
		folder.clearFailedAttempt()
		return preparedFolder{}, fmt.Errorf("write the .gitignore of the project: %w", err)
	}
	return folder, nil
}

func namesInFolder(path string) ([]string, error) {
	entries, err := os.ReadDir(path)
	names := []string{}
	for _, entry := range entries {
		names = append(names, entry.Name())
	}
	return names, err
}

func addGitignore(folder string) error {
	file, err := os.OpenFile(filepath.Join(folder, gitignoreFileName), os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if errors.Is(err, fs.ErrExist) {
		return nil
	}
	if err != nil {
		return err
	}
	_, writeErr := file.Write(gitignoreContent)
	return errors.Join(writeErr, file.Close())
}

// clearFailedAttempt removes what is of no use after an attempt that made no complete project, and returns what else
// the attempt added. Why that stays: it can be most of a project, so deleting it is for the user to decide.
func (folder preparedFolder) clearFailedAttempt() leftovers {
	names, _ := namesInFolder(folder.path)
	left := leftovers{folder: folder.path}
	for _, name := range names {
		if slices.Contains(folder.before, name) {
			continue
		}
		path := filepath.Join(folder.path, name)
		if isDisposable(name) && heldfile.Retry(func() error { return os.RemoveAll(path) }) == nil {
			continue
		}
		left.names = append(left.names, name)
	}
	return left
}

// isDisposable reports whether what an attempt has added under this name says nothing about a project: it is one of
// Unity's working folders or our own ignore file.
func isDisposable(name string) bool {
	switch name {
	case "Logs", "Temp", gitignoreFileName:
		return true
	default:
		return false
	}
}

// leftovers is what an attempt that made no complete project left in its folder.
type leftovers struct {
	folder string
	names  []string
}

// nextAttempt says how to try again. Why it names single files and folders and never the whole folder: that one can be a
// repository, whose history would go with it, or the current folder of the caller.
func (left leftovers) nextAttempt() string {
	if len(left.names) == 0 {
		return "Run the same command again."
	}
	return "Run the same command again after you have deleted what the unfinished attempt left in " + left.folder +
		", and nothing else there: " + strings.Join(left.names, ", ")
}
