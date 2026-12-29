package affectedtests

import "slices"

// typeGraph knows which types can behave differently when another one changes, as far as the code names them.
type typeGraph struct {
	types []typeNode
	// users holds, for each type, the types whose behaviour can depend on it. The entries after the last type stand
	// for the assets of the project and for the scripts in them.
	users [][]int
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
}

func (node *typeNode) fullName() string {
	return joinName(node.namespace, node.name)
}

func (node *typeNode) addDeclaration(declared declaredType) {
	node.uses.add(declared.uses)
	node.bases.add(declared.bases)
	node.baseNames = append(node.baseNames, declared.baseNames...)
	node.extensionMethods = append(node.extensionMethods, declared.extensionMethods...)
}

// assemblyNames is what the names in the code of one assembly can refer to.
type assemblyNames struct {
	// visible are the assemblies whose types the code can name, itself included.
	visible map[int]bool
	// shared are the names that count for all of its code.
	shared *usedNames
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
	graph := &typeGraph{types: types, users: make([][]int, len(types)+2)}
	resolver := newNameResolver(types, assemblies)
	bases := make([][]int, len(types))
	marks := make([][]int, len(types))
	callers := make([][]int, len(types))
	for user := range types {
		used := resolver.resolve(user, types[user].uses)
		for index := range used {
			callers[index] = append(callers[index], user)
			graph.addUser(index, user)
		}
		marks[user] = findMarks(types, user, used)
		for base := range resolver.resolve(user, types[user].bases) {
			graph.addUser(base, user)
			if slices.Contains(types[user].baseNames, types[base].name) {
				bases[user] = append(bases[user], base)
			}
		}
	}
	graph.connectSearches(bases, marks, callers)
	graph.connectAssets(bases)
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
func (graph *typeGraph) connectSearches(bases [][]int, marks [][]int, callers [][]int) {
	searches := graph.findSearchingTypes()
	for found := range graph.types {
		seen := map[int]bool{found: true}
		pending := slices.Concat(bases[found], marks[found])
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
			pending = append(pending, bases[sought]...)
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
func (graph *typeGraph) connectAssets(bases [][]int) {
	for index := range graph.types {
		if graph.types[index].uses.loadsAssets {
			graph.addUser(graph.assetNode(), index)
		}
		if graph.types[index].uses.loadsScripts {
			graph.addUser(graph.assetScriptNode(), index)
		}
		if graph.canBeInAsset(index, bases, map[int]bool{}) {
			graph.addUser(index, graph.assetScriptNode())
		}
	}
}

// canBeInAsset reports whether scenes and assets can hold objects of the type. Unity does not know the ones that a
// change removed, so their bases tell.
func (graph *typeGraph) canBeInAsset(index int, bases [][]int, seen map[int]bool) bool {
	if seen[index] {
		return false
	}
	seen[index] = true
	node := &graph.types[index]
	if node.isAssetType || slices.Contains(node.baseNames, "MonoBehaviour") || slices.Contains(node.baseNames, "ScriptableObject") {
		return true
	}
	return slices.ContainsFunc(bases[index], func(base int) bool { return graph.canBeInAsset(base, bases, seen) })
}
