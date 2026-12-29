package affectedtests

import (
	"regexp"
	"slices"
	"strings"
)

// typeGraph knows which types can behave differently when another one changes, as far as the code names them.
type typeGraph struct {
	types []typeNode
	// users holds, for each type, the types whose behaviour can depend on it. The entries after the last type stand
	// for the assets of the project and for the scripts in them.
	users [][]int
	// bases holds, for each type, the types that it and the types inside it derive from.
	bases [][]int
	// referenced are the types with a serialized reference and those that they use. It can hold objects of any type derived
	// from one of them, or from a type inside one.
	referenced map[int]bool
}

// typeNode is one outermost type with all of its declarations, former ones included.
type typeNode struct {
	assembly         int
	namespace        string
	name             string
	uses             *usedNames
	bases            *usedNames
	baseNames        []string
	extensionMethods []string
	// isAssetType says that scenes and assets can hold objects of the type.
	isAssetType bool
	former      storage
	current     storage
}

// storage is what decides whether assets can hold objects of a type, before or after the change.
type storage struct {
	// baseNames are the bases of the type itself, without those of the types inside it.
	baseNames []string
	// scripts are those by which Unity stores the type.
	scripts []string
}

func (stored *storage) add(baseNames []string, script string, isScriptClass bool) {
	stored.baseNames = append(stored.baseNames, baseNames...)
	if isScriptClass {
		stored.scripts = append(stored.scripts, pathKey(script))
	}
}

func (node *typeNode) fullName() string {
	return joinName(node.namespace, node.name)
}

// addDeclaration adds what one text declares. isScriptClass says that Unity stores the type by the script.
func (node *typeNode) addDeclaration(declared declaredType, text sourceText, isScriptClass bool) {
	node.uses.add(declared.uses)
	node.bases.add(declared.bases)
	node.baseNames = append(node.baseNames, declared.baseNames...)
	node.extensionMethods = append(node.extensionMethods, declared.extensionMethods...)
	if text.version != currentText {
		node.former.add(declared.ownBaseNames, text.script, isScriptClass)
	}
	if text.version != formerText {
		node.current.add(declared.ownBaseNames, text.script, isScriptClass)
	}
}

// hasLostScript reports whether assets can no longer find the type by a script that they could find it by before.
// Why one is enough: assets name only one of the scripts with the parts of a type.
func (node *typeNode) hasLostScript() bool {
	return slices.ContainsFunc(node.former.scripts, func(script string) bool { return !slices.Contains(node.current.scripts, script) })
}

// assemblyNames is what the names in the code of one assembly can refer to.
type assemblyNames struct {
	// visible are the assemblies whose types the code can name, itself included.
	visible map[int]bool
	// imports are those of its global using directives, which count for all of its code.
	imports imports
	// uses are the names in the code that counts for the whole assembly, by file, because each has its own imports.
	uses []*usedNames
}

// assetNode is the position that stands for the content of all scenes and assets.
func (graph *typeGraph) assetNode() int {
	return len(graph.types)
}

// assetScriptNode is the position that stands for the scripts in all scenes and assets.
func (graph *typeGraph) assetScriptNode() int {
	return len(graph.types) + 1
}

// findAffected returns the positions from which a change at the given ones can be noticed, themselves included.
func (graph *typeGraph) findAffected(changed []int) map[int]bool {
	affected := map[int]bool{}
	pending := slices.Clone(changed)
	for len(pending) > 0 {
		next := pending[len(pending)-1]
		pending = pending[:len(pending)-1]
		if affected[next] {
			continue
		}
		affected[next] = true
		pending = append(pending, graph.users[next]...)
	}
	return affected
}

func newTypeGraph(types []typeNode, assemblies []assemblyNames) *typeGraph {
	graph := &typeGraph{
		types:      types,
		users:      make([][]int, len(types)+2),
		bases:      make([][]int, len(types)),
		referenced: map[int]bool{},
	}
	resolver := newNameResolver(types, assemblies)
	marks := make([][]int, len(types))
	callers := make([][]int, len(types))
	usedByAll := make([]map[int]bool, len(assemblies))
	for index, assembly := range assemblies {
		usedByAll[index] = map[int]bool{}
		for _, names := range assembly.uses {
			addAll(usedByAll[index], resolver.resolve(index, names))
		}
	}
	for user := range types {
		used := resolver.resolve(types[user].assembly, types[user].uses)
		addAll(used, usedByAll[types[user].assembly])
		for index := range used {
			callers[index] = append(callers[index], user)
			graph.addUser(index, user)
		}
		if types[user].uses.storesReferences {
			addAll(graph.referenced, used)
			graph.referenced[user] = true
		}
		marks[user] = findMarks(types, user, used)
		for index := range resolver.resolve(types[user].assembly, types[user].bases) {
			graph.addUser(index, user)
			isBase := func(name string) bool { return hasPart(name, types[index].name) }
			if slices.ContainsFunc(types[user].baseNames, isBase) {
				graph.bases[user] = append(graph.bases[user], index)
				continue
			}
			// A type argument, which can be what a generic base looks for.
			callers[index] = append(callers[index], user)
		}
	}
	graph.connectSearches(marks, callers)
	graph.connectAssets()
	return graph
}

func (graph *typeGraph) addUser(used int, user int) {
	graph.users[used] = append(graph.users[used], user)
}

// findMarks returns the attribute types among used that the type carries.
func findMarks(types []typeNode, user int, used map[int]bool) []int {
	marks := []int{}
	for index := range used {
		if types[user].uses.marks[types[index].name] {
			marks = append(marks, index)
		}
	}
	return marks
}

// connectSearches lets code that looks for types by a base or an attribute depend on the types it can find.
// Why not every caller of a base: most of them are handed a known type, and counting them all would select a large
// part of the tests for a change in one of many implementations.
func (graph *typeGraph) connectSearches(marks [][]int, callers [][]int) {
	searches := graph.findSearchingTypes()
	for found := range graph.types {
		seen := map[int]bool{}
		pending := slices.Concat(graph.bases[found], marks[found])
		for len(pending) > 0 {
			sought := pending[0]
			pending = pending[1:]
			if seen[sought] {
				continue
			}
			seen[sought] = true
			for _, caller := range callers[sought] {
				if searches[caller] {
					graph.addUser(found, caller)
				}
			}
			pending = append(pending, graph.bases[sought]...)
		}
	}
}

// findSearchingTypes returns the types that look through the loaded types, on their own or by calling one that does.
func (graph *typeGraph) findSearchingTypes() map[int]bool {
	searches := map[int]bool{}
	for index := range graph.types {
		if !graph.types[index].uses.searchesTypes {
			continue
		}
		searches[index] = true
		for _, user := range graph.users[index] {
			searches[user] = true
		}
	}
	return searches
}

// connectAssets lets code that opens scenes or assets depend on every type that can be part of one, because no
// code says which types are.
func (graph *typeGraph) connectAssets() {
	for index := range graph.types {
		if graph.types[index].uses.loadsAssets {
			graph.addUser(graph.assetNode(), index)
		}
		if graph.types[index].uses.loadsScripts {
			graph.addUser(graph.assetScriptNode(), index)
		}
		if graph.types[index].isAssetType {
			graph.addUser(index, graph.assetScriptNode())
		}
	}
}

// hasLeftAssets reports whether scenes and assets that hold objects of the type can have lost them, as those of a removed
// component. Unity tells only which types assets can hold now, and what the type lost has to tell the rest.
func (graph *typeGraph) hasLeftAssets(index int) bool {
	node := &graph.types[index]
	lost := slices.Clone(node.former.baseNames)
	if !node.hasLostScript() {
		lost = slices.DeleteFunc(lost, func(name string) bool { return slices.Contains(node.current.baseNames, name) })
	}
	return graph.couldBeStored(index, lost, map[int]bool{})
}

// couldBeStored reports whether one of the bases that a type had let scenes and assets hold its objects.
func (graph *typeGraph) couldBeStored(index int, formerBases []string, seen map[int]bool) bool {
	return slices.ContainsFunc(formerBases, func(name string) bool {
		last := name[strings.LastIndexByte(name, '.')+1:]
		isInProject := false
		for _, base := range graph.bases[index] {
			node := &graph.types[base]
			if !hasPart(name, node.name) {
				continue
			}
			inherited := node.former.baseNames
			if node.name == last {
				isInProject = true
			} else {
				// The base is one of the types inside this one, whose bases are among these.
				inherited = node.baseNames
			}
			if seen[base] {
				continue
			}
			seen[base] = true
			if graph.referenced[base] || graph.couldBeStored(base, inherited, seen) {
				return true
			}
		}
		return !isInProject && !isNeverStored(last)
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
