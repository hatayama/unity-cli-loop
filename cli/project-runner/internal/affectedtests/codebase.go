package affectedtests

import (
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"
	"runtime"
	"sync"
	"sync/atomic"
)

// sourceText is one script, or an earlier version of it.
type sourceText struct {
	assembly int
	path     string
	version  textVersion
	// former is the code of an earlier version, which is not at the path any more.
	former string
}

type textVersion int

const (
	// unchangedText is a script that is the same as before the change.
	unchangedText textVersion = iota
	currentText
	formerText
	// removedText is the last version of a script that is gone.
	removedText
)

func (version textVersion) isFormer() bool {
	return version == formerText || version == removedText
}

// isRemovedScriptOf reports whether the text was the script that Unity knew the type by, which has the name of the type.
func (text sourceText) isRemovedScriptOf(declared declaredType) bool {
	return text.version == removedText && filepath.Base(text.path) == declared.name+".cs"
}

func (text sourceText) read() (string, error) {
	if text.version.isFormer() {
		return text.former, nil
	}
	content, err := os.ReadFile(text.path)
	if errors.Is(err, fs.ErrNotExist) {
		// Deleted after Unity listed it.
		return "", nil
	}
	if err != nil {
		return "", fmt.Errorf("a script could not be read: %w", err)
	}
	return string(content), nil
}

// readSourceFiles reads the texts and keeps the names that types and extension methods in them have.
func readSourceFiles(texts []sourceText, findNamedFiles func(text string) []int) ([]sourceFile, error) {
	// Why twice: only after all of them are read is it known which names are those of types.
	declared, err := readEach(texts, interest{})
	if err != nil {
		return nil, err
	}
	wanted := interest{types: map[string]bool{}, extensionMethods: map[string]bool{}, findNamedFiles: findNamedFiles}
	for _, file := range declared {
		for _, declaration := range file.types {
			wanted.addType(declaration)
		}
	}
	return readEach(texts, wanted)
}

func readEach(texts []sourceText, wanted interest) ([]sourceFile, error) {
	files := make([]sourceFile, len(texts))
	failures := make([]error, len(texts))
	forEachInParallel(len(texts), func(index int) {
		source, err := texts[index].read()
		files[index], failures[index] = readSourceFile(source, wanted), err
	})
	return files, errors.Join(failures...)
}

func forEachInParallel(count int, work func(index int)) {
	next := atomic.Int64{}
	workers := sync.WaitGroup{}
	for range min(runtime.GOMAXPROCS(0), count) {
		workers.Go(func() {
			for index := next.Add(1) - 1; index < int64(count); index = next.Add(1) - 1 {
				work(int(index))
			}
		})
	}
	workers.Wait()
}

// typeKey identifies an outermost type across the files that declare parts of it.
type typeKey struct {
	assembly int
	fullName string
}

// codebase is what the scripts of a project declare, together with the earlier versions of the changed ones.
type codebase struct {
	graph     *typeGraph
	positions map[typeKey]int
}

func newCodebase(texts []sourceText, files []sourceFile, assemblies []Assembly) *codebase {
	names := make([]assemblyNames, len(assemblies))
	byName := map[string]int{}
	for index, assembly := range assemblies {
		byName[assembly.Name] = index
	}
	for index, assembly := range assemblies {
		names[index] = assemblyNames{visible: map[int]bool{index: true}, imports: newImports()}
		for _, reference := range assembly.References {
			if referenced, isKnown := byName[reference]; isKnown {
				names[index].visible[referenced] = true
			}
		}
	}

	assetTypes := findAssetTypes(assemblies)
	types := []typeNode{}
	positions := map[typeKey]int{}
	for index, file := range files {
		assembly := texts[index].assembly
		names[assembly].imports.add(file.globalImports)
		names[assembly].uses = append(names[assembly].uses, file.assemblyUses)
		for _, declared := range file.types {
			key := typeKey{assembly: assembly, fullName: declared.fullName()}
			position, isKnown := positions[key]
			if !isKnown {
				position = len(types)
				positions[key] = position
				types = append(types, typeNode{
					assembly:    assembly,
					namespace:   declared.namespace,
					name:        declared.name,
					uses:        newUsedNames(),
					bases:       newUsedNames(),
					isAssetType: assetTypes[key],
				})
			}
			types[position].addDeclaration(declared, texts[index].version)
			types[position].hasLostScript = types[position].hasLostScript || texts[index].isRemovedScriptOf(declared)
		}
	}
	return &codebase{graph: newTypeGraph(types, names), positions: positions}
}

func findAssetTypes(assemblies []Assembly) map[typeKey]bool {
	found := map[typeKey]bool{}
	for index, assembly := range assemblies {
		for _, name := range assembly.AssetTypes {
			found[typeKey{assembly: index, fullName: name}] = true
		}
	}
	return found
}

// findTypesOf returns the positions of all types of an assembly.
func (code *codebase) findTypesOf(assembly int) []int {
	found := []int{}
	for position := range code.graph.types {
		if code.graph.types[position].assembly == assembly {
			found = append(found, position)
		}
	}
	return found
}

// findTypesNaming returns the positions of the types with a string that names a changed file.
func (code *codebase) findTypesNaming(file int) []int {
	found := []int{}
	for position := range code.graph.types {
		if code.graph.types[position].uses.files[file] {
			found = append(found, position)
		}
	}
	return found
}
