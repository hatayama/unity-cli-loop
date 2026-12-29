package affectedtests

import (
	"encoding/json"
	"fmt"
	"os"
	"path"
	"slices"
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

// wideExtensions are those of files and folders that change how scripts are compiled or which code is loaded.
var wideExtensions = wordSet(".additionalfile .asmref .rsp .bundle .dll .so .dylib")

// changesCode reports whether the path is that of a file with such an extension, or in a folder with one.
func changesCode(name string) bool {
	return slices.ContainsFunc(strings.Split(strings.ToLower(name), "/"), func(part string) bool {
		return wideExtensions[path.Ext(part)]
	})
}

// findRole returns the role of a changed file, and the assembly it belongs to when the role is about one.
func findRole(file changedFile, project *projectFiles) (fileRole, int) {
	if assembly, isCompiled := project.findSource(file.path); isCompiled {
		return roleScript, assembly
	}
	assetPath := project.findAssetPath(file)
	area, rest, _ := strings.Cut(assetPath, "/")
	isAsset := (area == "Assets" || area == "Packages") && !isHiddenFromUnity(rest)
	switch {
	case area == "ProjectSettings" || isPackageList(assetPath):
		return roleEverything, 0
	case file.standsForOthers || isFolder(file.path):
		if isAsset || project.hasPackageIn(file.path) {
			return roleEverything, 0
		}
		return roleNone, 0
	case !isAsset:
		return roleNone, 0
	default:
		return findRoleOfAsset(file, project)
	}
}

// findRoleOfAsset returns the role of a changed file that Unity imports, unless it is a script of an assembly.
func findRoleOfAsset(file changedFile, project *projectFiles) (fileRole, int) {
	if described, isMeta := strings.CutSuffix(file.name, ".meta"); isMeta {
		return findRoleOfImportSettings(file, described), 0
	}
	extension := strings.ToLower(path.Ext(file.name))
	switch {
	case changesCode(file.name):
		return roleEverything, 0
	case extension == ".asmdef":
		return findRoleOfAssemblyDefinition(file, project)
	case extension == ".cs":
		return findRoleOfOtherScript(file, project)
	default:
		return roleAsset, 0
	}
}

// isPackageList reports whether the file says which packages the project has, or in which version, as the package.json of
// each package does.
func isPackageList(assetPath string) bool {
	parts := strings.Split(assetPath, "/")
	if parts[0] != "Packages" {
		return false
	}
	return len(parts) == 2 && (parts[1] == "manifest.json" || parts[1] == "packages-lock.json") ||
		len(parts) == 3 && parts[2] == "package.json"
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
	case changesCode(described):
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
	if assembly, isCompiled := project.findAssembly(readAssemblyName(file.path)); isCompiled {
		return roleAssembly, assembly
	}
	// The scripts around it moved to another assembly, or the Editor compiles them no more.
	return roleEverything, 0
}

// readAssemblyName returns the name in an assembly definition; "" when it is gone or cannot be read.
func readAssemblyName(path string) string {
	content, err := os.ReadFile(path)
	if err != nil {
		return ""
	}
	definition := struct {
		Name string `json:"name"`
	}{}
	if err := json.Unmarshal([]byte(strings.TrimPrefix(string(content), "\ufeff")), &definition); err != nil {
		return ""
	}
	return definition.Name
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
