package affectedtests

import "strings"

// nameResolver finds the types that the names in some code can mean.
// Why several: only a compiler can tell which one is meant, and one too many costs a few more tests, while one too
// few hides an affected test.
type nameResolver struct {
	types            []typeNode
	assemblies       []assemblyNames
	byName           map[string][]int
	byFullName       map[string][]int
	extensionMethods map[string][]int
}

func newNameResolver(types []typeNode, assemblies []assemblyNames) *nameResolver {
	resolver := &nameResolver{
		types:            types,
		assemblies:       assemblies,
		byName:           map[string][]int{},
		byFullName:       map[string][]int{},
		extensionMethods: map[string][]int{},
	}
	for index := range types {
		node := &types[index]
		resolver.byName[node.name] = append(resolver.byName[node.name], index)
		resolver.byFullName[node.fullName()] = append(resolver.byFullName[node.fullName()], index)
		for _, method := range node.extensionMethods {
			resolver.extensionMethods[method] = append(resolver.extensionMethods[method], index)
		}
	}
	return resolver
}

// resolve returns the types that names in the code of an assembly can mean.
func (resolver *nameResolver) resolve(user int, names *usedNames) map[int]bool {
	assembly := resolver.assemblies[user]
	found := map[int]bool{}
	add := func(candidates []int, matches func(namespace string) bool) {
		for _, candidate := range candidates {
			node := &resolver.types[candidate]
			if assembly.visible[node.assembly] && matches(node.namespace) {
				found[candidate] = true
			}
		}
	}
	isImported := func(namespace string) bool {
		return names.namespaces[namespace] || assembly.imports.namespaces[namespace]
	}
	for name := range names.plain {
		add(resolver.byName[name], isImported)
	}
	for name := range names.accessed {
		add(resolver.extensionMethods[name], isImported)
	}
	for written := range names.qualified {
		qualifier, name, _ := strings.Cut(written, ".")
		isAlias := names.aliases[qualifier] || assembly.imports.aliases[qualifier]
		add(resolver.byName[name], func(namespace string) bool {
			return isAlias || endsWithNamespace(namespace, qualifier)
		})
	}
	for name := range names.quoted {
		// Reflection also finds types in assemblies that the code does not reference.
		for _, candidate := range resolver.byFullName[name] {
			found[candidate] = true
		}
	}
	return found
}

// endsWithNamespace reports whether a qualifier can be the last part of the namespace.
func endsWithNamespace(namespace string, qualifier string) bool {
	if namespace == "" {
		return qualifier == "::"
	}
	return namespace[strings.LastIndexByte(namespace, '.')+1:] == qualifier
}
