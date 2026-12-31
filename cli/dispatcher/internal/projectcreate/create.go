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
)

const logFileNamePattern = "uloop-create-project-*.log"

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
	// EndEditor ends the Editor with the given process id, together with the programs it started where these would live
	// on.
	EndEditor func(pid int) error
}

// CheckFolder returns a FolderInUseError when Create would refuse folder, and changes nothing.
func CheckFolder(folder string) error {
	entries, err := os.ReadDir(folder)
	if errors.Is(err, fs.ErrNotExist) {
		return nil
	}
	if info, statErr := os.Stat(folder); statErr == nil && !info.IsDir() {
		return FolderInUseError{Folder: folder}
	}
	if err != nil {
		return err
	}
	for _, entry := range entries {
		if !canStayBesideNewProject(entry.Name()) {
			return FolderInUseError{Folder: folder, Entry: entry.Name()}
		}
	}
	return nil
}

// canStayBesideNewProject reports whether a file or folder of this name is no sign of other work in the folder: what a
// new repository starts with, hidden files, and what Unity leaves when it ends before it has made anything.
func canStayBesideNewProject(name string) bool {
	lowerName := strings.ToLower(name)
	return strings.HasPrefix(name, ".") ||
		strings.HasPrefix(lowerName, "readme") ||
		strings.HasPrefix(lowerName, "license") ||
		name == "Logs" || name == "Temp"
}

// Create makes the project and returns when Unity has ended. It also adds a .gitignore for Unity projects unless the
// folder has one. It returns a FolderInUseError before it starts anything, and a UnityFailedError when Unity made no
// project. When ctx is cancelled it ends Unity and returns an InterruptedError, and what Unity had made until then stays.
func Create(ctx context.Context, request Request) error {
	if err := CheckFolder(request.Folder); err != nil {
		return err
	}
	logPath, err := newLogFile()
	if err != nil {
		return err
	}
	startedAt := time.Now()
	runErr := runToItsEnd(ctx, request.NewCommand(request.EditorPath, unityArgs(request, logPath)), request.EndEditor)
	if ctx.Err() != nil {
		_ = os.Remove(logPath)
		return InterruptedError{Folder: request.Folder, cause: ctx.Err()}
	}
	if runErr != nil || !hasProject(request.Folder) {
		return newUnityFailedError(request.Folder, logPath, startedAt, runErr)
	}
	_ = os.Remove(logPath)
	return addGitignore(request.Folder)
}

// newLogFile makes the file for Unity's log. Why not in the project: Unity has yet to make that folder, and a run that
// fails would leave it with content.
func newLogFile() (string, error) {
	file, err := os.CreateTemp("", logFileNamePattern)
	if err != nil {
		return "", err
	}
	return file.Name(), file.Close()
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

func addGitignore(folder string) error {
	file, err := os.OpenFile(filepath.Join(folder, ".gitignore"), os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if errors.Is(err, fs.ErrExist) {
		return nil
	}
	if err != nil {
		return err
	}
	_, writeErr := file.Write(gitignoreContent)
	return errors.Join(writeErr, file.Close())
}
