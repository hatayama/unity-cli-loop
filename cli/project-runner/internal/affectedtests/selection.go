package affectedtests

import (
	"slices"
	"strings"
)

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
	// touched are the positions of what its changes touch first.
	touched []int
}

// Select finds what the changes can affect.
func (changes Changes) Select(project Project) (Selection, error) {
	known := newProjectFiles(project, changes)
	roles := make([]fileRole, len(changes.files))
	owners := make([]int, len(changes.files))
	for index, file := range changes.files {
		roles[index], owners[index] = findRole(file, known)
		if roles[index] == roleEverything {
			return Selection{WholeSuiteReason: wholeSuiteReason(file)}, nil
		}
	}

	texts := []sourceText{}
	for assembly, paths := range known.sources {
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
	files, err := readSourceFiles(texts, newFileNames(changes.files, known).find)
	if err != nil {
		return Selection{}, err
	}

	code := newCodebase(texts, files, project.Assemblies)
	changedTypes := versions.findChangedTypes(code, texts, files)
	selection := Selection{graph: code.graph, assemblies: project.Assemblies}
	seeds := []int{}
	for index, file := range changes.files {
		touched := slices.Concat(changedTypes[index], code.findTypesNaming(index))
		if slices.ContainsFunc(changedTypes[index], code.graph.hasLeftAssets) {
			touched = append(touched, code.graph.assetScriptNode())
		}
		if roles[index] == roleIdleScript || len(changedTypes[index]) > 0 && file.status != fileDeleted {
			selection.scripts = append(selection.scripts, changedScript{name: file.name, touched: touched})
		}
		seeds = append(seeds, touched...)
		switch roles[index] {
		case roleAssembly:
			seeds = append(seeds, code.findTypesOf(owners[index])...)
		case roleAsset:
			seeds = append(seeds, code.graph.assetNode())
		}
	}
	selection.Classes = selection.findClasses(seeds)
	return selection, nil
}

// ScriptsWithoutTests returns the changed scripts whose changes can affect none of the given classes.
func (selection Selection) ScriptsWithoutTests(classesWithTests []string) []string {
	found := []string{}
	for _, script := range selection.scripts {
		reached := selection.findClasses(script.touched)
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

// fileNames finds the changed files that a string in code names.
type fileNames struct {
	// paths are those of each file, on disk and in Unity.
	paths [][]string
	// byName holds the positions of the files by the last part of their paths.
	byName map[string][]int
}

func newFileNames(files []changedFile, project *projectFiles) *fileNames {
	names := &fileNames{byName: map[string][]int{}}
	for index, file := range files {
		names.paths = append(names.paths, []string{file.name, project.findAssetPath(file)})
		last := file.name[strings.LastIndexByte(file.name, '/')+1:]
		names.byName[last] = append(names.byName[last], index)
	}
	return names
}

// find returns the positions of the files with a path that is the text or ends with it.
func (names *fileNames) find(text string) []int {
	path := strings.Trim(strings.ReplaceAll(strings.ReplaceAll(text, `\\`, "/"), `\`, "/"), "/")
	for strings.HasPrefix(path, "../") || strings.HasPrefix(path, "./") {
		_, path, _ = strings.Cut(path, "/")
	}
	found := []int{}
	for _, index := range names.byName[path[strings.LastIndexByte(path, '/')+1:]] {
		isNamed := func(name string) bool { return name == path || strings.HasSuffix(name, "/"+path) }
		if slices.ContainsFunc(names.paths[index], isNamed) {
			found = append(found, index)
		}
	}
	return found
}
