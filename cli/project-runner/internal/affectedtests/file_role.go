package affectedtests

import (
	"encoding/json"
	"fmt"
	"os"
	"path"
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
func findRole(file changedFile, project *projectFiles) (fileRole, int) {
	if assembly, isCompiled := project.findSource(file.path); isCompiled {
		return roleScript, assembly
	}
	assetPath := project.findAssetPath(file)
	area, rest, _ := strings.Cut(assetPath, "/")
	if area == "ProjectSettings" || assetPath == "Packages/manifest.json" || assetPath == "Packages/packages-lock.json" {
		return roleEverything, 0
	}
	if area != "Assets" && area != "Packages" || isHiddenFromUnity(rest) {
		return roleNone, 0
	}
	if file.standsForOthers || isFolder(file.path) {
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
		return findRoleOfAssemblyDefinition(file, project)
	case extension == ".cs":
		return findRoleOfOtherScript(file, project)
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

func findRoleOfAssemblyDefinition(file changedFile, project *projectFiles) (fileRole, int) {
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
	if assembly, isCompiled := project.findAssembly(definition.Name); isCompiled {
		return roleAssembly, assembly
	}
	return roleNone, 0
}

// findRoleOfOtherScript returns the role of a script that is in no assembly.
func findRoleOfOtherScript(file changedFile, project *projectFiles) (fileRole, int) {
	if file.status != fileDeleted {
		return roleIdleScript, 0
	}
	if assembly, isKnown := project.findFormerAssembly(file); isKnown {
		return roleScript, assembly
	}
	return roleEverything, 0
}

func wholeSuiteReason(file changedFile) string {
	return fmt.Sprintf("%s changed, and it can affect any test.", file.name)
}
