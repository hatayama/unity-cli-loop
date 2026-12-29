package affectedtests

import "slices"

// scriptVersions compares the types in the changed scripts with those in their earlier versions.
// Why by type and not by file: moving a type to another file, or editing its neighbour, changes nothing about it.
type scriptVersions struct {
	// texts are all scripts of the project, and after them the earlier versions of the changed ones.
	texts      []sourceText
	textByPath map[string]int
	moves      scriptMoves
	// former and current hold, for each changed file, the position of its text.
	former  map[int]int
	current map[int]int
}

// newScriptVersions takes the paths of the scripts of each assembly.
func newScriptVersions(sources [][]string, moves scriptMoves) *scriptVersions {
	versions := &scriptVersions{textByPath: map[string]int{}, moves: moves, former: map[int]int{}, current: map[int]int{}}
	for assembly, paths := range sources {
		for _, path := range paths {
			versions.textByPath[pathKey(path)] = len(versions.texts)
			versions.texts = append(versions.texts, sourceText{assembly: assembly, path: path, script: path})
		}
	}
	return versions
}

// addChanged takes a changed script of an assembly, and its position among the changed files.
func (versions *scriptVersions) addChanged(index int, file changedFile, assembly int) {
	former := sourceText{assembly: assembly, path: file.path, version: formerText, former: file.former, script: file.path}
	if file.status == fileDeleted {
		former.script = versions.moves.successorOf(file.path)
	} else {
		versions.current[index] = versions.textByPath[pathKey(file.path)]
		versions.texts[versions.current[index]].version = currentText
	}
	versions.former[index] = len(versions.texts)
	versions.texts = append(versions.texts, former)
}

// findFormerTypes returns the positions of the types in the earlier version of a changed file.
func (versions *scriptVersions) findFormerTypes(file int, code *codebase, files []sourceFile) []int {
	text, isKnown := versions.former[file]
	if !isKnown {
		return nil
	}
	found := []int{}
	for _, declared := range files[text].types {
		found = append(found, code.positions[typeKey{assembly: versions.texts[text].assembly, fullName: declared.fullName()}])
	}
	return found
}

// comparedCode is one type, or the code that counts for a whole assembly, in the changed scripts.
type comparedCode struct {
	former  []uint64
	current []uint64
	// files are the changed files with a part of it.
	files map[int]bool
}

func (compared *comparedCode) hasChanged() bool {
	slices.Sort(compared.former)
	slices.Sort(compared.current)
	return !slices.Equal(compared.former, compared.current)
}

// findChangedTypes returns, for each changed file, the positions of the types whose behaviour it changes.
func (versions *scriptVersions) findChangedTypes(code *codebase, files []sourceFile) map[int][]int {
	types := map[typeKey]*comparedCode{}
	assemblies := map[int]*comparedCode{}
	for file, text := range versions.former {
		assembly := versions.texts[text].assembly
		for _, declared := range files[text].types {
			compared := findCompared(types, typeKey{assembly: assembly, fullName: declared.fullName()}, file)
			compared.former = append(compared.former, declared.digest)
		}
		if files[text].assemblyDigest != digestTokens(nil) {
			compared := findCompared(assemblies, assembly, file)
			compared.former = append(compared.former, files[text].assemblyDigest)
		}
	}
	for file, text := range versions.current {
		assembly := versions.texts[text].assembly
		for _, declared := range files[text].types {
			compared := findCompared(types, typeKey{assembly: assembly, fullName: declared.fullName()}, file)
			compared.current = append(compared.current, declared.digest)
		}
		if files[text].assemblyDigest != digestTokens(nil) {
			compared := findCompared(assemblies, assembly, file)
			compared.current = append(compared.current, files[text].assemblyDigest)
		}
	}

	changed := map[int][]int{}
	for key, compared := range types {
		addChanged(changed, compared, []int{code.positions[key]})
	}
	for assembly, compared := range assemblies {
		addChanged(changed, compared, code.findTypesOf(assembly))
	}
	return changed
}

func findCompared[Key comparable](all map[Key]*comparedCode, key Key, file int) *comparedCode {
	compared, isKnown := all[key]
	if !isKnown {
		compared = &comparedCode{files: map[int]bool{}}
		all[key] = compared
	}
	compared.files[file] = true
	return compared
}

func addChanged(changed map[int][]int, compared *comparedCode, positions []int) {
	if !compared.hasChanged() {
		return
	}
	for file := range compared.files {
		changed[file] = append(changed[file], positions...)
	}
}
