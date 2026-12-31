package dispatcher

import (
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"regexp"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
)

var (
	editorVersionPattern = regexp.MustCompile(`(?m)^m_EditorVersion:\s*(.+)$`)
	// editorRevisionPattern takes nothing but a hexadecimal revision, because the revision goes into a command the
	// reader of an error may run.
	editorRevisionPattern = regexp.MustCompile(`(?m)^m_EditorVersionWithRevision:\s*(\S+)\s+\(([0-9a-f]+)\)\s*$`)
)

// requestedEditor is the installed Editor a command works with.
type requestedEditor struct {
	version        string
	executablePath string
}

// findRequestedEditor returns the Editor of requestedVersion, the value of --editor-version, or of the version in the
// project's ProjectVersion.txt when requestedVersion is empty.
func findRequestedEditor(
	projectRoot string,
	requestedVersion string,
	findExecutable func(string) (string, error),
) (requestedEditor, error) {
	version := requestedVersion
	if version == "" {
		projectVersion, err := readUnityEditorVersion(projectRoot)
		if err != nil {
			return requestedEditor{}, err
		}
		version = projectVersion
	}

	executablePath, err := findExecutable(version)
	var notFound editorinstall.NotFoundError
	if errors.As(err, &notFound) {
		return requestedEditor{}, unityEditorNotInstalledError{
			version:        version,
			requested:      requestedVersion != "",
			revision:       readUnityEditorRevision(projectRoot, version),
			searchedPaths:  notFound.SearchedPaths,
			isUnfinished:   notFound.IsUnfinished,
			hasOfficialCLI: editorinstall.HasOfficialCLI(),
		}
	}
	if err != nil {
		return requestedEditor{}, err
	}
	return requestedEditor{version: version, executablePath: executablePath}, nil
}

func readUnityEditorVersion(projectRoot string) (string, error) {
	content, err := os.ReadFile(filepath.Join(projectRoot, projectVersionFilePath))
	if err != nil {
		return "", err
	}
	matches := editorVersionPattern.FindStringSubmatch(string(content))
	if len(matches) != 2 {
		return "", fmt.Errorf("unity editor version not found in %s", projectVersionFilePath)
	}
	version := strings.TrimSpace(matches[1])
	if version == "" {
		return "", fmt.Errorf("unity editor version is empty in %s", projectVersionFilePath)
	}
	return version, nil
}

// readUnityEditorRevision returns the revision the project's ProjectVersion.txt has for version. It returns "" when the
// file has none, as in older projects, or when it is about another version.
func readUnityEditorRevision(projectRoot string, version string) string {
	content, err := os.ReadFile(filepath.Join(projectRoot, projectVersionFilePath))
	if err != nil {
		return ""
	}
	matches := editorRevisionPattern.FindStringSubmatch(string(content))
	if len(matches) != 3 || matches[1] != version {
		return ""
	}
	return matches[2]
}
