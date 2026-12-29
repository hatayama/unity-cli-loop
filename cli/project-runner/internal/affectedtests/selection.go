package affectedtests

import (
	"path/filepath"
	"slices"
	"strings"
)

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

// Selection is what a change can affect.
type Selection struct {
	// WholeSuiteReason says why every test can be affected; empty when only Classes can be.
	WholeSuiteReason string
	// Classes are the classes in test assemblies that can be affected, each as "Namespace.Class, Assembly".
	Classes []string

	graph      *typeGraph
	assemblies []Assembly
	scripts    []changedScript
}

// changedScript is an existing script whose types differ from its earlier version, or that the Editor does not compile.
type changedScript struct {
	name string
	// changed are the positions of what its changes touch first; none in a script that the Editor does not compile.
	changed []int
}

// Select finds what the changes can affect. The assemblies come from Unity, because only the compiled project
// tells which script belongs to which one.
func (changes Changes) Select(assemblies []Assembly) (Selection, error) {
	sources := resolveSources(changes.projectRoot, assemblies)
	locator := newScriptLocator(sources, assemblies)
	roles := make([]fileRole, len(changes.files))
	owners := make([]int, len(changes.files))
	for index, file := range changes.files {
		roles[index], owners[index] = findRole(file, locator)
		if roles[index] == roleEverything {
			return Selection{WholeSuiteReason: wholeSuiteReason(file)}, nil
		}
	}

	texts := []sourceText{}
	for assembly, paths := range sources {
		for _, path := range paths {
			texts = append(texts, sourceText{assembly: assembly, path: path})
		}
	}
	versions := newScriptVersions(texts)
	for index, file := range changes.files {
		if roles[index] == roleScript && file.former != "" {
			texts = append(texts, sourceText{assembly: owners[index], former: file.former})
			versions.addFormer(index, len(texts)-1)
		}
		if roles[index] == roleScript && file.status != fileDeleted {
			versions.addCurrent(index, file.path)
		}
	}
	files, err := readSourceFiles(texts, newFileNames(changes.files).find)
	if err != nil {
		return Selection{}, err
	}

	code := newCodebase(texts, files, assemblies)
	changedTypes := versions.findChangedTypes(code, texts, files)
	selection := Selection{graph: code.graph, assemblies: assemblies}
	seeds := []int{}
	for index, file := range changes.files {
		if slices.ContainsFunc(changedTypes[index], code.graph.hasLeftAssets) {
			changedTypes[index] = append(changedTypes[index], code.graph.assetScriptNode())
		}
		seeds = append(seeds, changedTypes[index]...)
		seeds = append(seeds, code.findTypesNaming(index)...)
		switch roles[index] {
		case roleAssembly:
			seeds = append(seeds, code.findTypesOf(owners[index])...)
		case roleAsset:
			seeds = append(seeds, code.graph.assetNode())
		}
		if roles[index] == roleIdleScript || len(changedTypes[index]) > 0 && file.status != fileDeleted {
			selection.scripts = append(selection.scripts, changedScript{name: file.name, changed: changedTypes[index]})
		}
	}
	selection.Classes = selection.findClasses(seeds)
	return selection, nil
}

// ScriptsWithoutTests returns the changed scripts whose changes can affect none of the given classes.
func (selection Selection) ScriptsWithoutTests(classesWithTests []string) []string {
	found := []string{}
	for _, script := range selection.scripts {
		reached := selection.findClasses(script.changed)
		if !slices.ContainsFunc(reached, func(class string) bool { return slices.Contains(classesWithTests, class) }) {
			found = append(found, script.name)
		}
	}
	return found
}

// findClasses returns the classes in test assemblies that a change at the given positions can affect.
func (selection Selection) findClasses(changed []int) []string {
	classes := []string{}
	for position := range selection.graph.findAffected(changed) {
		if position >= len(selection.graph.types) {
			continue
		}
		node := &selection.graph.types[position]
		if assembly := selection.assemblies[node.assembly]; assembly.HasTests {
			classes = append(classes, node.fullName()+", "+assembly.Name)
		}
	}
	slices.Sort(classes)
	return classes
}

// resolveSources returns the paths of the scripts of each assembly, absolute and without symbolic links.
func resolveSources(projectRoot string, assemblies []Assembly) [][]string {
	resolved := make([][]string, len(assemblies))
	folders := map[string]string{}
	for index, assembly := range assemblies {
		for _, source := range assembly.Sources {
			path := filepath.FromSlash(source)
			if !filepath.IsAbs(path) {
				path = filepath.Join(projectRoot, path)
			}
			folder, name := filepath.Split(path)
			target, isKnown := folders[folder]
			if !isKnown {
				target = resolveLinks(folder)
				folders[folder] = target
			}
			resolved[index] = append(resolved[index], filepath.Join(target, name))
		}
	}
	return resolved
}

// fileNames finds the changed files that a string in code names.
type fileNames struct {
	files  []changedFile
	byName map[string][]int
}

func newFileNames(files []changedFile) *fileNames {
	names := &fileNames{files: files, byName: map[string][]int{}}
	for index, file := range files {
		last := file.name[strings.LastIndexByte(file.name, '/')+1:]
		names.byName[last] = append(names.byName[last], index)
	}
	return names
}

// find returns the positions of the files whose path is the text or ends with it.
func (names *fileNames) find(text string) []int {
	path := strings.Trim(strings.ReplaceAll(strings.ReplaceAll(text, `\\`, "/"), `\`, "/"), "/")
	for strings.HasPrefix(path, "../") || strings.HasPrefix(path, "./") {
		_, path, _ = strings.Cut(path, "/")
	}
	found := []int{}
	for _, index := range names.byName[path[strings.LastIndexByte(path, '/')+1:]] {
		if name := names.files[index].name; name == path || strings.HasSuffix(name, "/"+path) {
			found = append(found, index)
		}
	}
	return found
}
