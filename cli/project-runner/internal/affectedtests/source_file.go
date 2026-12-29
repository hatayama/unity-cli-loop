package affectedtests

// sourceFile is what one C# file contributes to the analysis.
type sourceFile struct {
	// types are the outermost types; everything inside one belongs to it.
	types []declaredType
	// assemblyDigest and assemblyUses describe the code that counts for the whole assembly: its attributes and
	// the global using directives. globalImports are what these directives open to all of its code.
	assemblyDigest uint64
	assemblyUses   *usedNames
	globalImports  imports
}

// declaredType is one declaration of an outermost type. A partial type has several.
type declaredType struct {
	namespace string
	name      string
	// digest is equal for two versions of the declaration only when the code is the same.
	digest uint64
	// uses are the names in the whole declaration but its base lists.
	uses *usedNames
	// bases are the names in the base lists of the type and of those inside it. baseNames are those of the bases themselves,
	// the way the code writes them, without type arguments, and ownBaseNames those of the type without the ones inside it.
	bases        *usedNames
	baseNames    []string
	ownBaseNames []string
	role         scriptRole
	// extensionMethods are the names of those the type declares.
	extensionMethods []string
}

// fullName is the name reflection gives the type, without the number of its type parameters.
func (declared declaredType) fullName() string {
	return joinName(declared.namespace, declared.name)
}

func joinName(namespace string, name string) string {
	if namespace == "" {
		return name
	}
	return namespace + "." + name
}

// readSourceFile finds the types in C# source and the wanted names that each one uses.
func readSourceFile(source string, wanted interest) sourceFile {
	return newDeclarationReader(scanTokens(source), wanted).read()
}
