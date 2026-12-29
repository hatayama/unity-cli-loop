package affectedtests

import (
	"path/filepath"
	"slices"
	"strings"
)

// Project is what only Unity can tell about the project. The Editor names it by the same field names.
type Project struct {
	Assemblies []Assembly
	// Packages are those in a folder that can be edited, and not in the package cache.
	Packages []Package
	// RemovedScriptAssemblies names the assembly that each of Changes.RemovedScripts belonged to, in the same order;
	// empty where Unity knows none.
	RemovedScriptAssemblies []string
}

// Assembly is one script assembly of the project, as Unity compiles it for the Editor.
type Assembly struct {
	Name string
	// Sources are the paths of its scripts, absolute or from the project root.
	Sources []string
	// References are the names of the script assemblies whose types it can use.
	References []string
	// HasTests says that the assembly can contain tests.
	HasTests bool
	// AssetTypes are the full names of the outermost types that are or contain one whose objects scenes and assets
	// can hold.
	AssetTypes []string
}

// Package is a package of the project.
type Package struct {
	Name string
	// Folder is absolute or from the project root.
	Folder string
}

// projectFiles knows what Unity makes of the files of a project.
type projectFiles struct {
	// sources are the paths of the scripts of each assembly, absolute and without symbolic links.
	sources    [][]string
	assemblies map[string]int
	// bySource holds the assembly of each script, and removed the name of the one that a removed script belonged to.
	bySource map[string]int
	removed  map[string]string
	packages []Package
}

func newProjectFiles(project Project, changes Changes) *projectFiles {
	files := &projectFiles{
		sources:    make([][]string, len(project.Assemblies)),
		assemblies: map[string]int{},
		bySource:   map[string]int{},
		removed:    map[string]string{},
	}
	folders := folderResolver{projectRoot: changes.projectRoot, resolved: map[string]string{}}
	for index, assembly := range project.Assemblies {
		files.assemblies[assembly.Name] = index
		for _, source := range assembly.Sources {
			folder, name := filepath.Split(filepath.FromSlash(source))
			path := filepath.Join(folders.resolve(folder), name)
			files.sources[index] = append(files.sources[index], path)
			files.bySource[pathKey(path)] = index
		}
	}
	for index, script := range changes.RemovedScripts() {
		if index < len(project.RemovedScriptAssemblies) {
			files.removed[script] = project.RemovedScriptAssemblies[index]
		}
	}
	for _, known := range project.Packages {
		folder := folders.resolve(filepath.FromSlash(known.Folder))
		files.packages = append(files.packages, Package{Name: known.Name, Folder: folder})
	}
	return files
}

// folderResolver finds folders without symbolic links, which git leaves out of the paths it prints.
type folderResolver struct {
	projectRoot string
	resolved    map[string]string
}

// resolve returns the absolute path of a folder given as absolute or from the project root.
func (resolver folderResolver) resolve(folder string) string {
	if resolved, isKnown := resolver.resolved[folder]; isKnown {
		return resolved
	}
	path := folder
	if !filepath.IsAbs(path) {
		path = filepath.Join(resolver.projectRoot, path)
	}
	resolver.resolved[folder] = resolveLinks(path)
	return resolver.resolved[folder]
}

// findSource returns the assembly that a script is compiled into.
func (files *projectFiles) findSource(path string) (int, bool) {
	assembly, found := files.bySource[pathKey(path)]
	return assembly, found
}

func (files *projectFiles) findAssembly(name string) (int, bool) {
	assembly, found := files.assemblies[name]
	return assembly, found
}

// findFormerAssembly returns the assembly that a removed script belonged to, unless Unity compiles it no more.
func (files *projectFiles) findFormerAssembly(file changedFile) (int, bool) {
	return files.findAssembly(files.removed[file.nameForUnity()])
}

// findAssetPath returns the path that a file has in Unity, where the name of a package stands for its folder.
func (files *projectFiles) findAssetPath(file changedFile) string {
	for _, known := range files.packages {
		if rest, isInside := cutFolder(file.path, known.Folder); isInside {
			return "Packages/" + known.Name + "/" + rest
		}
	}
	return file.name
}

// hasPackageIn reports whether a folder is that of a package, or has one inside.
func (files *projectFiles) hasPackageIn(folder string) bool {
	folder = resolveLinks(folder)
	return slices.ContainsFunc(files.packages, func(known Package) bool {
		_, isInside := cutFolder(known.Folder, folder)
		return isInside || pathKey(known.Folder) == pathKey(folder)
	})
}

// cutFolder returns the path from a folder on, with forward slashes, and reports whether the path is inside it.
func cutFolder(path string, folder string) (string, bool) {
	around := pathKey(folder) + "/"
	if !strings.HasPrefix(pathKey(path), around) {
		return "", false
	}
	parts := strings.Split(filepath.ToSlash(path), "/")
	return strings.Join(parts[strings.Count(around, "/"):], "/"), true
}

// pathKey is equal for two spellings of a path that differ only by case, which git and the file system can differ in.
func pathKey(path string) string {
	return strings.ToLower(filepath.ToSlash(path))
}
