// Package projectcreate makes a new Unity project from a template.
package projectcreate

import (
	"context"
	_ "embed"
	"errors"
	"io/fs"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"time"

	"github.com/hatayama/unity-cli-loop/common/unityprocess"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/heldfile"
)

const (
	gitignoreFileName  = ".gitignore"
	logFileNamePattern = "uloop-create-project-*.log"
)

//go:embed gitignore.txt
var gitignoreContent []byte

// projectFiles are the files that every Unity project has, so a run that did not make them made no project.
var projectFiles = []string{
	filepath.Join("ProjectSettings", "ProjectVersion.txt"),
	filepath.Join("Packages", "manifest.json"),
}

// Request says which project to make, and with what.
type Request struct {
	// Folder is the absolute path of the project. Folders above it that do not exist are made too.
	Folder string
	// EditorPath is the executable of the Editor that makes the project, and whose version the project gets.
	EditorPath string
	// Template is the absolute path of a template: an archive, or a folder with the content of one.
	Template string
	// WithoutGraphics is for a machine on which an Editor with graphics cannot start.
	WithoutGraphics bool
	// NewCommand builds the command that starts the Editor with the given arguments.
	NewCommand func(editorPath string, args []string) *exec.Cmd
	// EndEditor ends the Editor with the given process id, and the programs it started, because those can go on writing
	// into the folder.
	EndEditor func(pid int) error
}

// CheckFolder returns a FolderInUseError when Create would refuse folder, and changes nothing.
func CheckFolder(folder string) error {
	// Why not only read the folder: for a file, Windows answers that the path does not exist.
	info, err := os.Stat(folder)
	if errors.Is(err, fs.ErrNotExist) {
		return nil
	}
	if err != nil {
		return err
	}
	if !info.IsDir() {
		return FolderInUseError{Folder: folder}
	}
	entries, err := os.ReadDir(folder)
	if err != nil {
		return err
	}
	for _, entry := range entries {
		if !canStayBesideNewProject(entry) {
			return FolderInUseError{Folder: folder, Entry: entry.Name()}
		}
	}
	return nil
}

// canStayBesideNewProject reports whether entry is no sign of other work in the folder: a hidden file or folder, or one
// of the files a new repository starts with.
func canStayBesideNewProject(entry fs.DirEntry) bool {
	name := strings.ToLower(entry.Name())
	if strings.HasPrefix(name, ".") {
		return true
	}
	return !entry.IsDir() && (strings.HasPrefix(name, "readme") || strings.HasPrefix(name, "license"))
}

// Create makes the project and returns when Unity has ended. It also adds a .gitignore for Unity projects unless the
// folder has one. It returns a FolderInUseError before it changes anything, and a UnityFailedError when Unity made no
// project. When ctx is cancelled it ends Unity and returns an InterruptedError. After either of these two the folder has
// what was there before, and what Unity had made of a project until then; the error says which of it is in the way.
func Create(ctx context.Context, request Request) error {
	if err := CheckFolder(request.Folder); err != nil {
		return err
	}
	logPath, err := newLogFile()
	if err != nil {
		return err
	}
	folder, err := prepareFolder(request.Folder)
	if err != nil {
		removeLogFile(logPath)
		return err
	}
	startedAt := time.Now()
	runErr := runToItsEnd(ctx, request.NewCommand(request.EditorPath, unityArgs(request, logPath)), request.EndEditor)
	if ctx.Err() != nil {
		removeLogFile(logPath)
		return InterruptedError{left: folder.clearFailedAttempt(), cause: ctx.Err()}
	}
	if runErr != nil || !hasProject(request.Folder) {
		return newUnityFailedError(folder.clearFailedAttempt(), logPath, startedAt, runErr)
	}
	removeLogFile(logPath)
	return nil
}

// newLogFile makes the file for Unity's log. Why not in the project: the log of a run that fails has to stay, and it
// would be in the way of the next attempt there.
func newLogFile() (string, error) {
	file, err := os.CreateTemp("", logFileNamePattern)
	if err != nil {
		return "", err
	}
	return file.Name(), file.Close()
}

// removeLogFile deletes the log. Why a failure is not reported: the file is in nobody's way, and the project is not
// affected.
func removeLogFile(path string) {
	_ = heldfile.RemoveAll(path)
}

func unityArgs(request Request, logPath string) []string {
	args := []string{
		"-batchmode", "-quit",
		"-createProject", request.Folder,
		"-cloneFromTemplate", request.Template,
		"-logFile", logPath,
	}
	if request.WithoutGraphics {
		args = append(args, "-nographics")
	}
	return append(args, unityprocess.LaunchMarkerArg)
}

// runToItsEnd runs command and calls end for it when ctx is cancelled.
func runToItsEnd(ctx context.Context, command *exec.Cmd, end func(pid int) error) error {
	if err := command.Start(); err != nil {
		return err
	}
	ended := make(chan error, 1)
	go func() { ended <- command.Wait() }()
	select {
	case err := <-ended:
		return err
	case <-ctx.Done():
		if err := end(command.Process.Pid); err != nil {
			// Why: the wait below would never come back from an Editor that goes on.
			_ = command.Process.Kill()
		}
		return <-ended
	}
}

func hasProject(folder string) bool {
	for _, name := range projectFiles {
		if _, err := os.Stat(filepath.Join(folder, name)); err != nil {
			return false
		}
	}
	return true
}
