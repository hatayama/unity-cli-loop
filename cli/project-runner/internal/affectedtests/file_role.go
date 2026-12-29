package affectedtests

import (
	"encoding/json"
	"fmt"
	"os"
	"path"
	"path/filepath"
	"strings"
)

// fileRole is how a changed file can affect tests, apart from code that names it.
type fileRole int

const (
	// roleNone: Unity does not read the file, or it says nothing about behaviour.
	roleNone fileRole = iota
	// roleScript: the types in the file can behave differently.
	roleScript
	// roleIdleScript: the Editor compiles the script into no assembly, for example because it is for another platform.
	roleIdleScript
	// roleAssembly: the file defines how one assembly is compiled.
	roleAssembly
	// roleAsset: scenes and assets can behave differently.
	roleAsset
	// roleEverything: any test can be affected.
	roleEverything
)

// wideExtensions are those of files that change how scripts are compiled or which code is loaded.
var wideExtensions = wordSet(".asmref .rsp .dll .so .dylib")

// findRole returns the role of a changed file, and the assembly it belongs to when the role is about one.
func findRole(file changedFile, scripts *scriptLocator) (fileRole, int) {
	if assembly, isCompiled := scripts.findSource(file.path); isCompiled {
		return roleScript, assembly
	}
	area, rest, _ := strings.Cut(file.name, "/")
	if area == "ProjectSettings" || file.name == "Packages/manifest.json" || file.name == "Packages/packages-lock.json" {
		return roleEverything, 0
	}
	if area != "Assets" && area != "Packages" || isHiddenFromUnity(rest) {
		return roleNone, 0
	}
	// git reports a repository inside this one as a folder, and does not say which of its files changed.
	if isFolder(file.path) {
		return roleEverything, 0
	}
	if described, isMeta := strings.CutSuffix(file.name, ".meta"); isMeta {
		return findRoleOfImportSettings(file, described), 0
	}
	extension := strings.ToLower(path.Ext(file.name))
	switch {
	case wideExtensions[extension]:
		return roleEverything, 0
	case extension == ".asmdef":
		return findRoleOfAssemblyDefinition(file, scripts)
	case extension == ".cs":
		return findRoleOfOtherScript(file, scripts)
	default:
		return roleAsset, 0
	}
}

// isHiddenFromUnity reports whether Unity skips the file because of a name on its path.
func isHiddenFromUnity(name string) bool {
	for _, part := range strings.Split(name, "/") {
		if strings.HasPrefix(part, ".") || strings.HasSuffix(part, "~") {
			return true
		}
	}
	return false
}

// findRoleOfImportSettings returns the role of a .meta file, given the name of the file it describes.
func findRoleOfImportSettings(file changedFile, described string) fileRole {
	extension := strings.ToLower(path.Ext(described))
	switch {
	case wideExtensions[extension]:
		return roleEverything
	case extension == ".asmdef" || extension == "" || isFolder(strings.TrimSuffix(file.path, ".meta")):
		return roleNone
	case extension == ".cs" && file.status != fileModified:
		return roleNone
	default:
		return roleAsset
	}
}

func findRoleOfAssemblyDefinition(file changedFile, scripts *scriptLocator) (fileRole, int) {
	content, err := os.ReadFile(file.path)
	if err != nil {
		// The scripts of a removed definition moved to another assembly.
		return roleEverything, 0
	}
	definition := struct {
		Name string `json:"name"`
	}{}
	if err := json.Unmarshal([]byte(strings.TrimPrefix(string(content), "\ufeff")), &definition); err != nil {
		return roleEverything, 0
	}
	if assembly, isCompiled := scripts.findAssembly(definition.Name); isCompiled {
		return roleAssembly, assembly
	}
	return roleNone, 0
}

// findRoleOfOtherScript returns the role of a script that is in no assembly.
func findRoleOfOtherScript(file changedFile, scripts *scriptLocator) (fileRole, int) {
	if file.status != fileDeleted {
		return roleIdleScript, 0
	}
	if assembly, isKnown := scripts.findNearestAssembly(file.path); isKnown {
		return roleScript, assembly
	}
	return roleEverything, 0
}

func wholeSuiteReason(file changedFile) string {
	return fmt.Sprintf("%s changed, and it can affect any test.", file.name)
}

// scriptLocator finds the assembly that a script is compiled into.
type scriptLocator struct {
	bySource map[string]int
	byFolder map[string]int
	byName   map[string]int
}

func newScriptLocator(sources [][]string, assemblies []Assembly) *scriptLocator {
	locator := &scriptLocator{bySource: map[string]int{}, byFolder: map[string]int{}, byName: map[string]int{}}
	for index, assembly := range assemblies {
		locator.byName[assembly.Name] = index
		for _, source := range sources[index] {
			locator.bySource[pathKey(source)] = index
			locator.byFolder[pathKey(filepath.Dir(source))] = index
		}
	}
	return locator
}

// pathKey is equal for two spellings of a path that differ only by case, which git and the file system can differ in.
func pathKey(path string) string {
	return strings.ToLower(filepath.ToSlash(path))
}

func (locator *scriptLocator) findSource(path string) (int, bool) {
	assembly, found := locator.bySource[pathKey(path)]
	return assembly, found
}

func (locator *scriptLocator) findAssembly(name string) (int, bool) {
	assembly, found := locator.byName[name]
	return assembly, found
}

// findNearestAssembly returns the assembly of the scripts in the closest folder around a path.
func (locator *scriptLocator) findNearestAssembly(path string) (int, bool) {
	for folder := filepath.Dir(path); ; folder = filepath.Dir(folder) {
		if assembly, found := locator.byFolder[pathKey(folder)]; found {
			return assembly, true
		}
		if filepath.Dir(folder) == folder {
			return 0, false
		}
	}
}
