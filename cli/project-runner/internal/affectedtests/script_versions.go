package affectedtests

import "slices"

// scriptVersions compares the types in the changed scripts with those in their earlier versions.
// Why by type and not by file: moving a type to another file, or editing its neighbour, changes nothing about it.
type scriptVersions struct {
	textByPath map[string]int
	// former and current hold, for each changed file, the position of its text.
	former  map[int]int
	current map[int]int
}

func newScriptVersions(texts []sourceText) *scriptVersions {
	versions := &scriptVersions{textByPath: map[string]int{}, former: map[int]int{}, current: map[int]int{}}
	for index, text := range texts {
		versions.textByPath[pathKey(text.path)] = index
	}
	return versions
}

func (versions *scriptVersions) addFormer(file int, text int) {
	versions.former[file] = text
}

func (versions *scriptVersions) addCurrent(file int, path string) {
	versions.current[file] = versions.textByPath[pathKey(path)]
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
func (versions *scriptVersions) findChangedTypes(code *codebase, texts []sourceText, files []sourceFile) map[int][]int {
	types := map[typeKey]*comparedCode{}
	assemblies := map[int]*comparedCode{}
	for file, text := range versions.former {
		assembly := texts[text].assembly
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
		assembly := texts[text].assembly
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
