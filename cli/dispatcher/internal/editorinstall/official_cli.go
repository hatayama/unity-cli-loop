package editorinstall

import (
	"os/exec"
	"path/filepath"
	"strings"
)

// HasOfficialCLI reports whether `unity` runs the official Unity CLI, which can install an Editor.
func HasOfficialCLI() bool {
	programPath, err := exec.LookPath("unity")
	return err == nil && !isEditorProgram(programPath)
}

// isEditorProgram reports whether programPath is an Editor, going by the folder every Editor keeps its executable in.
// Why it can be one: macOS and Windows ignore case in file names, so with an Editor's folder on PATH, or a link to it,
// `unity` opens that Editor whatever arguments follow.
func isEditorProgram(programPath string) bool {
	if target, err := filepath.EvalSymlinks(programPath); err == nil {
		programPath = target
	}
	folderName := filepath.Base(filepath.Dir(programPath))
	return strings.EqualFold(folderName, "MacOS") || strings.EqualFold(folderName, "Editor")
}
