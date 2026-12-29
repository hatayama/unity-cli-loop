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
	// namespaces are those whose types the code can name without a qualifier.
	namespaces map[string]bool
	// aliases are the names that using directives give to a type or a namespace.
	aliases map[string]bool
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
		plain:      map[string]bool{},
		qualified:  map[string]bool{},
		accessed:   map[string]bool{},
		quoted:     map[string]bool{},
		namespaces: map[string]bool{},
		aliases:    map[string]bool{},
		marks:      map[string]bool{},
		files:      map[int]bool{},
	}
}

func (names *usedNames) add(other *usedNames) {
	addAll(names.plain, other.plain)
	addAll(names.qualified, other.qualified)
	addAll(names.accessed, other.accessed)
	addAll(names.quoted, other.quoted)
	names.addImports(other)
	addAll(names.marks, other.marks)
	addAll(names.files, other.files)
	names.searchesTypes = names.searchesTypes || other.searchesTypes
	names.loadsAssets = names.loadsAssets || other.loadsAssets
	names.loadsScripts = names.loadsScripts || other.loadsScripts
}

// addImports makes the names resolve the way the other ones do.
func (names *usedNames) addImports(other *usedNames) {
	addAll(names.namespaces, other.namespaces)
	addAll(names.aliases, other.aliases)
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
ThemeStyleSheet TMP_FontAsset VideoClip VisualTreeAsset`)

// quotedTypeName matches a full type name, optionally with the assembly that reflection takes after it.
var quotedTypeName = regexp.MustCompile(`^((?:[\p{L}_][\p{L}\p{Nd}_]*\.)*([\p{L}_][\p{L}\p{Nd}_]*))([+,].*)?$`)

// findQuotedType returns the full name and the last part of the type that a string names.
// Why not a single word: a tag or the name of an object often equals the name of a type.
func findQuotedType(text string) (fullName string, name string, found bool) {
	matched := quotedTypeName.FindStringSubmatch(text)
	if matched == nil || matched[1] == matched[2] && matched[3] == "" {
		return "", "", false
	}
	return matched[1], matched[2], true
}

// collect adds the wanted names in tokens.
func (names *usedNames) collect(tokens []token, wanted interest) {
	for index, used := range tokens {
		switch used.kind {
		case tokenWord:
			names.addWord(tokens, index, wanted)
		case tokenString:
			if fullName, name, found := findQuotedType(used.text); found && wanted.types[name] {
				names.quoted[fullName] = true
			}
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
	if !word.escaped && reservedWords[word.text] {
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
	case isMark(tokens[index-1], "::"):
		names.qualified["::."+name] = true
	case index >= 2 && tokens[index-2].kind == tokenWord:
		names.qualified[tokens[index-2].text+"."+name] = true
	}
}

const attributeSuffix = "Attribute"

// isAttributeUse reports whether the word at index can be the name of an attribute in brackets.
func isAttributeUse(tokens []token, index int) bool {
	if index+1 >= len(tokens) || !isAnyMark(tokens[index+1], "]", "(", ",") {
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
