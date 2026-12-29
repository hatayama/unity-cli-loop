package affectedtests

import (
	"os"
	"path/filepath"
	"regexp"
	"strings"
)

// scriptMoves tells which script took the place of a removed one.
// Why the .meta files: scenes and assets name a script by the identifier in there, so a class that moved to a script with
// another identifier is no longer the one that they hold objects of.
type scriptMoves struct {
	// former are the identifiers of the removed scripts by their paths, and current the paths of scripts by theirs.
	former  map[string]string
	current map[string]string
	// newByName are the paths of the new scripts by their file names.
	newByName map[string]string
}

func findScriptMoves(files []changedFile) scriptMoves {
	moves := scriptMoves{former: map[string]string{}, current: map[string]string{}, newByName: map[string]string{}}
	for _, file := range files {
		script, isSettings := cutScriptSettings(file.path)
		switch {
		case !isSettings && file.status == fileAdded:
			moves.newByName[filepath.Base(file.path)] = file.path
		case !isSettings:
		case file.status == fileDeleted:
			moves.former[pathKey(script)] = findIdentifier(file.former)
		default:
			// One that cannot be read is no better than one without an identifier.
			settings, _ := os.ReadFile(file.path)
			moves.current[findIdentifier(string(settings))] = script
		}
	}
	return moves
}

// successorOf returns the script that has the identifier of a removed one, or the removed one itself when none has it.
func (moves scriptMoves) successorOf(path string) string {
	successor, isKnown := moves.newByName[filepath.Base(path)]
	if identifier := moves.former[pathKey(path)]; identifier != "" {
		successor, isKnown = moves.current[identifier]
	}
	if !isKnown {
		return path
	}
	return successor
}

// cutScriptSettings returns the path of the script that a .meta file belongs to, and reports whether it is one of a script.
func cutScriptSettings(path string) (string, bool) {
	script, isSettings := strings.CutSuffix(path, ".meta")
	return script, isSettings && isScript(script)
}

var scriptIdentifier = regexp.MustCompile(`(?m)^guid: *([0-9a-fA-F]+)`)

// findIdentifier returns the identifier that the .meta file of an asset gives it; "" for none.
func findIdentifier(settings string) string {
	matched := scriptIdentifier.FindStringSubmatch(settings)
	if matched == nil {
		return ""
	}
	return matched[1]
}
