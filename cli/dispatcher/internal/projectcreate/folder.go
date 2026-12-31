package projectcreate

import (
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"
	"slices"
	"strings"
)

// disposableNames are what an attempt leaves without having made anything of a project: Unity's working folders and our
// own ignore file.
var disposableNames = []string{"Logs", "Temp", gitignoreFileName}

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
	if err := addGitignore(path); err != nil {
		return preparedFolder{}, fmt.Errorf("write the .gitignore of the project: %w", err)
	}
	return preparedFolder{path: path, before: before}, nil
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
	left := leftovers{folder: folder.path, besideOthers: len(folder.before) > 0}
	for _, name := range names {
		if slices.Contains(folder.before, name) {
			continue
		}
		if slices.Contains(disposableNames, name) && os.RemoveAll(filepath.Join(folder.path, name)) == nil {
			continue
		}
		left.names = append(left.names, name)
	}
	return left
}

// leftovers is what an attempt that made no complete project left in its folder.
type leftovers struct {
	folder string
	names  []string
	// besideOthers is true when the folder held something before the attempt.
	besideOthers bool
}

// nextAttempt says how to try again. Why it names single files and folders where others were there before: the folder
// can be a repository, and its history would go with it.
func (left leftovers) nextAttempt() string {
	if len(left.names) == 0 {
		return "Run the same command again."
	}
	if left.besideOthers {
		return "Delete " + strings.Join(left.names, ", ") + " in " + left.folder + ", which the unfinished attempt left there, " +
			"and run the same command again. Keep everything else in that folder: it was there before."
	}
	return "Delete " + left.folder + ", which holds an unfinished project now, and run the same command again."
}
