package affectedtests

import (
	"regexp"
	"slices"
	"strings"
)

// usedNames are the names some code uses, by the way it writes them.
type usedNames struct {
	// plain names stand alone, as in "Name".
	plain map[string]bool
	// qualified names are "Qualifier.Name"; the qualifier of global::Name is "::".
	qualified map[string]bool
	// accessed names are extension methods called on something.
	accessed map[string]bool
	// quoted names are whole string literals that could be the full name of a type.
	quoted map[string]bool
	imports
	// marks are the names of the attributes that the code carries.
	marks map[string]bool
	// files are the changed files that a string names, as positions in the list of changed files.
	files map[int]bool
	// searchesTypes says that the code looks through the loaded types, and so can find some it does not name.
	searchesTypes bool
	// loadsAssets says that the code opens scenes or assets, and loadsScripts that some of them can hold scripts,
	// which the code then runs without naming them.
	loadsAssets  bool
	loadsScripts bool
}

func newUsedNames() *usedNames {
	return &usedNames{
		plain:     map[string]bool{},
		qualified: map[string]bool{},
		accessed:  map[string]bool{},
		quoted:    map[string]bool{},
		imports:   newImports(),
		marks:     map[string]bool{},
		files:     map[int]bool{},
	}
}

// imports are what using directives let code name in a shorter way.
type imports struct {
	// namespaces are those whose types the code can name without a qualifier.
	namespaces map[string]bool
	// aliases are the names given to a type or a namespace.
	aliases map[string]bool
}

func newImports() imports {
	return imports{namespaces: map[string]bool{}, aliases: map[string]bool{}}
}

func (opened imports) add(other imports) {
	addAll(opened.namespaces, other.namespaces)
	addAll(opened.aliases, other.aliases)
}

func (names *usedNames) add(other *usedNames) {
	addAll(names.plain, other.plain)
	addAll(names.qualified, other.qualified)
	addAll(names.accessed, other.accessed)
	addAll(names.quoted, other.quoted)
	names.imports.add(other.imports)
	addAll(names.marks, other.marks)
	addAll(names.files, other.files)
	names.searchesTypes = names.searchesTypes || other.searchesTypes
	names.loadsAssets = names.loadsAssets || other.loadsAssets
	names.loadsScripts = names.loadsScripts || other.loadsScripts
}

func addAll[Key comparable](set map[Key]bool, added map[Key]bool) {
	for key := range added {
		set[key] = true
	}
}

// interest says which names to keep.
// Why not keep them all: most names in code are variables and members, and the analysis reads every source that
// could depend on a change.
type interest struct {
	// types are the names of the types in the codebase.
	types map[string]bool
	// extensionMethods are the names of the extension methods in the codebase.
	extensionMethods map[string]bool
	// findNamedFiles returns the changed files that a string names; nil when nothing is looked for.
	findNamedFiles func(text string) []int
}

func (wanted interest) addType(declared declaredType) {
	wanted.types[declared.name] = true
	for _, method := range declared.extensionMethods {
		wanted.extensionMethods[method] = true
	}
}

// typeSearchNames are the ways to get at types without naming them.
var typeSearchNames = wordSet("TypeCache GetTypes GetExportedTypes DefinedTypes ExportedTypes")

// assetLoadingNames are the ways to open a scene or an asset.
var assetLoadingNames = wordSet(`LoadScene LoadSceneAsync LoadSceneInPlayMode LoadSceneAsyncInPlayMode OpenScene
OpenPreviewScene LoadAssetAtPath LoadMainAssetAtPath LoadAllAssetsAtPath LoadPrefabContents OpenPrefab Resources
Addressables AssetReference AssetBundle InstantiateAsync streamingAssetsPath`)

// scriptlessAssets are the types of assets that never hold a script.
var scriptlessAssets = wordSet(`AnimationClip AudioClip ComputeShader Cubemap Font GUISkin Material Mesh PhysicMaterial
PhysicsMaterial PhysicsMaterial2D RenderTexture Shader Sprite SpriteAtlas StyleSheet TextAsset Texture Texture2D
ThemeStyleSheet TMP_FontAsset VideoClip`)

// quotedTypeName matches a full type name with what reflection takes after it: the number of its type parameters, a
// type inside it, or its assembly.
var quotedTypeName = regexp.MustCompile("^((?:[\\p{L}_][\\p{L}\\p{Nd}_]*\\.)*([\\p{L}_][\\p{L}\\p{Nd}_]*))([`+,].*)?$")

// addQuotedTypes adds the wanted types that a string names, also those in the brackets around type arguments.
// Why not a single word: a tag or the name of an object often equals the name of a type.
func (names *usedNames) addQuotedTypes(text string, wanted interest) {
	for _, part := range strings.FieldsFunc(text, func(mark rune) bool { return mark == '[' || mark == ']' }) {
		matched := quotedTypeName.FindStringSubmatch(part)
		if matched == nil || !wanted.types[matched[2]] || matched[1] == matched[2] && matched[3] == "" {
			continue
		}
		names.quoted[matched[1]] = true
	}
}

// collect adds the wanted names in tokens.
func (names *usedNames) collect(tokens []token, wanted interest) {
	for index, used := range tokens {
		switch used.kind {
		case tokenWord:
			names.addWord(tokens, index, wanted)
		case tokenString:
			names.addQuotedTypes(used.text, wanted)
			names.addNamedFiles(used.text, wanted)
		case tokenText:
			names.addNamedFiles(used.text, wanted)
		}
	}
}

func (names *usedNames) addNamedFiles(text string, wanted interest) {
	if wanted.findNamedFiles == nil {
		return
	}
	for _, file := range wanted.findNamedFiles(text) {
		names.files[file] = true
	}
}

func (names *usedNames) addWord(tokens []token, index int, wanted interest) {
	word := tokens[index]
	if !word.escaped && reservedWords[word.text] || index > 0 && isTypeKeyword(tokens[index-1]) {
		return
	}
	names.searchesTypes = names.searchesTypes || typeSearchNames[word.text]
	if assetLoadingNames[word.text] {
		names.loadsAssets = true
		names.loadsScripts = names.loadsScripts || !scriptlessAssets[findLoadedType(tokens, index)]
	}
	if index > 0 && isQualifierMark(tokens[index-1]) && wanted.extensionMethods[word.text] {
		names.accessed[word.text] = true
	}
	if wanted.types[word.text] {
		names.addTypeName(tokens, index, word.text)
	}
	if !isAttributeUse(tokens, index) {
		return
	}
	if fullName := word.text + attributeSuffix; wanted.types[fullName] {
		names.marks[fullName] = true
		names.addTypeName(tokens, index, fullName)
	} else if wanted.types[word.text] {
		names.marks[word.text] = true
	}
}

// addTypeName adds the name of a type that the word at index stands for.
func (names *usedNames) addTypeName(tokens []token, index int, name string) {
	switch {
	case index == 0 || !isQualifierMark(tokens[index-1]):
		names.plain[name] = true
	case index < 2 || tokens[index-2].kind != tokenWord:
	case isMark(tokens[index-1], ".") || !isKeyword(tokens[index-2], "global"):
		names.qualified[tokens[index-2].text+"."+name] = true
	default:
		names.qualified["::."+name] = true
	}
}

const attributeSuffix = "Attribute"

// isAttributeUse reports whether the word at index can be the name of an attribute in brackets.
func isAttributeUse(tokens []token, index int) bool {
	if index+1 >= len(tokens) || !isAnyMark(tokens[index+1], "]", "(", ",", "<") {
		return false
	}
	for index >= 2 && isQualifierMark(tokens[index-1]) {
		index -= 2
	}
	return index > 0 && isAnyMark(tokens[index-1], "[", ",", ":")
}

func isAnyMark(tested token, texts ...string) bool {
	return tested.kind == tokenMark && slices.Contains(texts, tested.text)
}

// findLoadedType returns the name of the type that a loading call asks for, as in "Load<Name>" and
// "Resources.Load<Name>"; "" when it names none there.
func findLoadedType(tokens []token, index int) string {
	if index+2 < len(tokens) && isQualifierMark(tokens[index+1]) {
		index += 2
	}
	if index+2 >= len(tokens) || !isMark(tokens[index+1], "<") {
		return ""
	}
	index += 2
	for index+2 < len(tokens) && isQualifierMark(tokens[index+1]) {
		index += 2
	}
	return tokens[index].text
}

func isQualifierMark(mark token) bool {
	return isMark(mark, ".") || isMark(mark, "::")
}

// isTypeKeyword reports whether the name of a new type follows, which is no use of another one with that name.
func isTypeKeyword(tested token) bool {
	return tested.kind == tokenWord && !tested.escaped && typeKeywords[tested.text]
}

var typeKeywords = wordSet("class struct interface enum record")

// reservedWords are the keywords that can never name a type.
var reservedWords = wordSet(`abstract as base bool break byte case catch char checked class const continue decimal
default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in
int interface internal is lock long namespace new null object operator out override params private protected public
readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint
ulong unchecked unsafe ushort using virtual void volatile while var get set where partial async await yield`)

func wordSet(words string) map[string]bool {
	set := map[string]bool{}
	for _, word := range strings.Fields(words) {
		set[word] = true
	}
	return set
}
