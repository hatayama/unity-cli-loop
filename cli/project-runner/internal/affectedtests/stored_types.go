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
	// bases are those of the type and of the ones inside it.
	bases []declaredBase
	// scripts are those with a part of the type.
	scripts map[string]scriptLink
}

func (stored *storage) add(declared declaredType, script string, link scriptLink) {
	stored.bases = append(stored.bases, declared.declaredBases...)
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

// hasLeftAssets reports whether scenes and assets can have lost objects of the type, of one inside it, or of one that
// derives from them, as those of a removed component. Unity tells only which types assets can hold now, and the bases that
// are gone have to tell the rest.
func (graph *typeGraph) hasLeftAssets(index int) bool {
	node := &graph.types[index]
	lost := without(node.former.bases, node.current.bases)
	if node.hasLostScript() {
		// A script stands for the type itself, and for none inside it.
		isOfAnother := func(base declaredBase) bool { return base.owner != node.name }
		lost = append(lost, slices.DeleteFunc(slices.Clone(node.former.bases), isOfAnother)...)
	}
	return graph.couldBeStored(index, lost, map[int]bool{})
}

// without returns the bases that are left when each of the others takes away one.
func without(bases []declaredBase, others []declaredBase) []declaredBase {
	left := slices.Clone(bases)
	for _, other := range others {
		if index := slices.Index(left, other); index >= 0 {
			left = slices.Delete(left, index, index+1)
		}
	}
	return left
}

// couldBeStored reports whether one of the declared bases that a type had let scenes and assets hold objects.
// Why the bases of the types inside a base count like its own: a name does not show which of these it leads to, and
// too many tests are better than too few.
func (graph *typeGraph) couldBeStored(index int, declared []declaredBase, seen map[int]bool) bool {
	bases := graph.bases[index]
	return slices.ContainsFunc(declared, func(former declaredBase) bool {
		last := former.name[strings.LastIndexByte(former.name, '.')+1:]
		isInProject := slices.ContainsFunc(bases, func(base int) bool { return graph.types[base].name == last })
		if !isInProject && !isNeverStored(last) {
			return true
		}
		return slices.ContainsFunc(bases, func(base int) bool {
			node := &graph.types[base]
			if seen[base] || !hasPart(former.name, node.name) {
				return false
			}
			seen[base] = true
			return graph.referenced[base] || graph.couldBeStored(base, node.former.bases, seen)
		})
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
