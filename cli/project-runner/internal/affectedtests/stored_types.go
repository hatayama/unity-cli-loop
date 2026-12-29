package affectedtests

import (
	"path/filepath"
	"regexp"
	"slices"
	"strings"
)

// scriptRole is what a type means to Unity when it looks for the one whose objects a script stands for.
type scriptRole int

const (
	// passedOver is that of a record, an enum, and a delegate, as if they were not in the script.
	passedOver scriptRole = iota
	// inTheWay is that of a generic type: no script stands for it, nor for a type after it.
	inTheWay
	// storable is that of every other type, also of one that is no component.
	storable
)

// scriptLink is how Unity connects a script with a type in it.
type scriptLink int

const (
	// unlinked: Unity takes the script for another type, or for none.
	unlinked scriptLink = iota
	// linkedByPlace: the type is the first one in the script. It counts when no other script has a part of the type.
	linkedByPlace
	// linkedByName: the type has the name of the script.
	linkedByName
)

// findScriptLink returns how Unity connects the script at a path with the type of that name in it.
// Why not only by name: Unity asks for a script with the name of the component, but takes others as well. Which ones was
// found by trying with 2022.3 and 6000.5.
func (file sourceFile) findScriptLink(path string, name string) scriptLink {
	scriptName := strings.TrimSuffix(filepath.Base(path), filepath.Ext(path))
	hasItsName := func(declared declaredType) bool { return declared.role == storable && declared.name == scriptName }
	if slices.ContainsFunc(file.types, hasItsName) {
		if name == scriptName {
			return linkedByName
		}
		return unlinked
	}
	first := slices.IndexFunc(file.types, func(declared declaredType) bool { return declared.role != passedOver })
	if first < 0 || file.types[first].role != storable || file.types[first].name != name {
		return unlinked
	}
	return linkedByPlace
}

// storage is what decides whether assets can hold objects of a type, before or after the change.
type storage struct {
	// baseNames are those of the bases of the type itself, and innerBaseNames those of the types inside it.
	baseNames      []string
	innerBaseNames []string
	// scripts are those with a part of the type.
	scripts map[string]scriptLink
}

func (stored *storage) add(declared declaredType, script string, link scriptLink) {
	stored.baseNames = append(stored.baseNames, declared.baseNames...)
	stored.innerBaseNames = append(stored.innerBaseNames, declared.innerBaseNames...)
	if stored.scripts == nil {
		stored.scripts = map[string]scriptLink{}
	}
	key := pathKey(script)
	stored.scripts[key] = max(stored.scripts[key], link)
}

// holds reports whether assets can name the script to store objects of the type.
func (stored *storage) holds(script string) bool {
	link := stored.scripts[script]
	return link == linkedByName || link == linkedByPlace && len(stored.scripts) == 1
}

// hasLostScript reports whether assets can no longer find the type by a script that they could find it by before.
func (node *typeNode) hasLostScript() bool {
	for script := range node.former.scripts {
		if node.former.holds(script) && !node.current.holds(script) {
			return true
		}
	}
	return false
}

// hasLeftAssets reports whether scenes and assets can have lost objects of the type or of one that derives from it, as
// those of a removed component. Unity tells only which types assets can hold now, and the bases that are gone have to tell
// the rest.
func (graph *typeGraph) hasLeftAssets(index int) bool {
	node := &graph.types[index]
	lost := node.former.baseNames
	if !node.hasLostScript() {
		lost = without(lost, node.current.baseNames)
	}
	own := formerSearch{graph: graph, hasScript: true, seen: map[formerType]bool{}}
	// No script stands for a type inside another one, but one can for a type elsewhere that derives from it.
	inner := formerSearch{graph: graph, hasScript: graph.inherited[index], seen: map[formerType]bool{}}
	return own.findsStorage(index, lost) ||
		inner.findsStorage(index, without(node.former.innerBaseNames, node.current.innerBaseNames))
}

func without(names []string, others []string) []string {
	return slices.DeleteFunc(slices.Clone(names), func(name string) bool { return slices.Contains(others, name) })
}

// formerSearch goes through the bases that types had before the change.
type formerSearch struct {
	graph *typeGraph
	// hasScript says that a script can have stood for the type whose bases these are. Without one, only a serialized
	// reference can have held its objects.
	hasScript bool
	seen      map[formerType]bool
}

// formerType is an outermost type, or the types inside it.
type formerType struct {
	position int
	isInside bool
}

// findsStorage reports whether one of the bases that a type had let scenes and assets hold its objects.
func (search *formerSearch) findsStorage(index int, baseNames []string) bool {
	return slices.ContainsFunc(baseNames, func(name string) bool {
		last := name[strings.LastIndexByte(name, '.')+1:]
		isInProject := false
		for _, base := range search.graph.bases[index] {
			node := &search.graph.types[base]
			if !hasPart(name, node.name) {
				continue
			}
			former, inherited := formerType{position: base, isInside: node.name != last}, node.former.innerBaseNames
			if !former.isInside {
				isInProject, inherited = true, node.former.baseNames
			}
			if search.seen[former] {
				continue
			}
			search.seen[former] = true
			if search.graph.referenced[base] || search.findsStorage(base, inherited) {
				return true
			}
		}
		return search.hasScript && !isInProject && !isNeverStored(last)
	})
}

// neverStoredBases are bases outside the project whose objects no asset holds. Every other one there can be a component.
var neverStoredBases = wordSet(`AssetPostprocessor Attribute DecoratorDrawer Editor EditorWindow EventArgs Exception
PropertyDrawer ScriptableSingleton`)

// interfaceName leaves out a class like IKControl, whose name begins with an abbreviation.
var interfaceName = regexp.MustCompile(`^I[A-Z][a-z]`)

func isNeverStored(base string) bool {
	return interfaceName.MatchString(base) || neverStoredBases[base]
}
