package affectedtests

import (
	"maps"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
)

// files holds texts by the name of their file.
type files map[string]string

// testAssemblies compile the scripts in the folder of the same name.
var testAssemblies = []Assembly{
	{Name: "Game"},
	{Name: "Shop", References: []string{"Game"}},
	{Name: "Game.Tests", References: []string{"Game"}, HasTests: true},
	{Name: "Shop.Tests", References: []string{"Game", "Shop"}, HasTests: true},
}

// selectAfterEdit returns what an edit of a project can affect. A file with an empty text after it is removed.
func selectAfterEdit(t *testing.T, before files, edit files) Selection {
	t.Helper()
	return selectAfterEditIn(t, testAssemblies, before, edit)
}

func selectAfterEditIn(t *testing.T, layout []Assembly, before files, edit files) Selection {
	t.Helper()
	changes := Changes{projectRoot: resolveLinks(t.TempDir())}
	after := maps.Clone(before)
	for _, name := range slices.Sorted(maps.Keys(edit)) {
		change := changedFile{name: name, path: filepath.Join(changes.projectRoot, filepath.FromSlash(name))}
		former, existed := before[name]
		if isScript(name) {
			change.former = former
		}
		after[name] = edit[name]
		switch {
		case !existed:
			change.status = fileAdded
		case edit[name] == "":
			change.status = fileDeleted
			delete(after, name)
		}
		changes.files = append(changes.files, change)
	}
	assemblies := slices.Clone(layout)
	for name, text := range after {
		path := filepath.Join(changes.projectRoot, filepath.FromSlash(name))
		if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(path, []byte(text), 0o644); err != nil {
			t.Fatal(err)
		}
		for index, assembly := range assemblies {
			if isScript(name) && strings.HasPrefix(name, "Assets/"+assembly.Name+"/") {
				assemblies[index].Sources = append(slices.Clone(assembly.Sources), name)
			}
		}
	}
	selection, err := changes.Select(assemblies)
	if err != nil {
		t.Fatal(err)
	}
	return selection
}

// classesOf returns the selected classes without their assemblies.
func classesOf(selection Selection) string {
	names := []string{}
	for _, class := range selection.Classes {
		name, _, _ := strings.Cut(class, ",")
		names = append(names, name)
	}
	return strings.Join(names, " ")
}

// game is a project in which a test uses Player, which uses Rules, and another test uses Enemy.
func game() files {
	return files{
		"Assets/Game/Player.cs":            "namespace Game { public class Player { public int Max() { return Rules.Max; } } }",
		"Assets/Game/Rules.cs":             "namespace Game { static class Rules { public const int Max = 3; } class Unused { } }",
		"Assets/Game/Enemy.cs":             "namespace Game { public partial class Enemy { } }",
		"Assets/Game.Tests/PlayerTests.cs": "using Game; class PlayerTests { [Test] public void Runs() { new Player().Max(); } }",
		"Assets/Game.Tests/EnemyTests.cs":  "using Game; class EnemyTests { [Test] public void Runs() { new Enemy(); } }",
	}
}

// Verifies which tests an edit of code selects.
func TestSelectFollowsWhichTypesUseTheChangedOnes(t *testing.T) {
	cases := []struct {
		name string
		edit files
		want string
	}{
		{"a type that a test uses", files{"Assets/Game/Player.cs": "namespace Game { public class Player { public int Max() { return 1; } } }"}, "PlayerTests"},
		{"a type that a tested one uses", files{"Assets/Game/Rules.cs": "namespace Game { static class Rules { public const int Max = 4; } class Unused { } }"}, "PlayerTests"},
		{"a test", files{"Assets/Game.Tests/EnemyTests.cs": "using Game; class EnemyTests { [Test] public void Other() { new Enemy(); } }"}, "EnemyTests"},
		{"a comment", files{"Assets/Game/Player.cs": "namespace Game { /* said */ public class Player { public int Max() { return Rules.Max; } } }"}, ""},
		{"a neighbour in the same file", files{"Assets/Game/Rules.cs": "namespace Game { static class Rules { public const int Max = 3; } class Unused { int i; } }"}, ""},
		{"a type moved to another file", files{"Assets/Game/Player.cs": "", "Assets/Game/Moved.cs": game()["Assets/Game/Player.cs"]}, ""},
		{"a new part of a type", files{"Assets/Game/Enemy.More.cs": "namespace Game { partial class Enemy { static Enemy() { } } }"}, "EnemyTests"},
		{"a using directive", files{"Assets/Game/Enemy.cs": "using Other; namespace Game { public partial class Enemy { } }"}, "EnemyTests"},
		{"a global using directive", files{"Assets/Game/Usings.cs": "global using Other;"}, "EnemyTests PlayerTests"},
		{"an attribute of the assembly", files{"Assets/Game.Tests/Info.cs": "[assembly: Category(\"Slow\")]"}, "EnemyTests PlayerTests"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			selection := selectAfterEdit(t, game(), testCase.edit)
			if got := classesOf(selection); got != testCase.want || selection.WholeSuiteReason != "" {
				t.Fatalf("classes = %q, want %q; whole suite: %q", got, testCase.want, selection.WholeSuiteReason)
			}
		})
	}
}

// Verifies that a type is recognized in every way code can name it, and only in those.
func TestSelectRecognizesHowCodeNamesAType(t *testing.T) {
	cases := []struct {
		name string
		test string
		want string
	}{
		{"through its namespace", "class T { Game.Player p; }", "T"},
		{"through the global namespace", "class T { global::Game.Player p; }", "T"},
		{"through an alias of the type", "using P = Game.Player; class T { P p; }", "T"},
		{"through an alias of the namespace", "using G = Game; class T { G.Player p; }", "T"},
		{"through a static using", "using static Game.Player; class T { int i = Make(); }", "T"},
		{"from a nested namespace", "namespace Game.Tests { class T { Player p; } }", "Game.Tests.T"},
		{"as a base", "using Game; class T : Player { }", "T"},
		{"as an attribute", "using Game; [Marker] class T { }", "T"},
		{"as the target of an extension method", "using Game; class T { int i = 1.Twice(); }", "T"},
		{"as a string for reflection", `class T { object o = Type.GetType("Game.Player, Game"); }`, "T"},
		{"inside an interpolated string", `using Game; class T { string s = $"{Player.Count}"; }`, "T"},
		{"without its namespace", "class T { Player p; }", ""},
		{"in another namespace", "class T { Other.Player p; }", ""},
		{"in a comment", "using Game; class T { /* Player */ }", ""},
	}
	edited := `namespace Game {
	public class Player { public static int Count = 1; }
	public class MarkerAttribute : Attribute { int i = 1; }
	public static class Extensions { public static int Twice(this int i) { return i + i; } }
}`
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			before := files{"Assets/Game/Code.cs": strings.ReplaceAll(edited, "1", "2"), "Assets/Game.Tests/T.cs": testCase.test}
			before["Assets/Game/Code.cs"] = strings.ReplaceAll(before["Assets/Game/Code.cs"], "i + i", "2 * i")
			if got := classesOf(selectAfterEdit(t, before, files{"Assets/Game/Code.cs": edited})); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies that an equal name in an assembly that cannot use the changed one selects nothing.
func TestSelectKeepsToTheReferencesOfAssemblies(t *testing.T) {
	before := files{
		"Assets/Shop/Price.cs":            "public class Price { }",
		"Assets/Shop.Tests/PriceTests.cs": "class PriceTests { Price p; }",
		"Assets/Game.Tests/OtherTests.cs": "class Price { } class OtherTests { Price p; }",
	}
	if got := classesOf(selectAfterEdit(t, before, files{"Assets/Shop/Price.cs": "public class Price { int i; }"})); got != "PriceTests" {
		t.Fatalf("classes = %q, want PriceTests", got)
	}
}

// Verifies that a type found by a search through the loaded types selects the tests of the search, and not those of
// every caller of its base.
func TestSelectFollowsSearchesThroughLoadedTypes(t *testing.T) {
	before := files{
		"Assets/Game/Tool.cs":              "public interface ITool { } public abstract class Tool : ITool { } class ToolAttribute : Attribute { }",
		"Assets/Game/Hammer.cs":            "class Hammer : Tool { }",
		"Assets/Game/Saw.cs":               "[Tool] class Saw { }",
		"Assets/Game/Search.cs":            "static class Search { static Type[] Of<T>() { return typeof(T).Assembly.GetTypes(); } }",
		"Assets/Game.Tests/CacheTests.cs":  "class CacheTests { object o = TypeCache.GetTypesDerivedFrom<ITool>(); }",
		"Assets/Game.Tests/MarkTests.cs":   "class MarkTests { object o = TypeCache.GetTypesWithAttribute<ToolAttribute>(); }",
		"Assets/Game.Tests/HelperTests.cs": "class HelperTests { object o = Search.Of<Tool>(); }",
		"Assets/Game.Tests/CallerTests.cs": "class CallerTests { void Use(ITool tool) { } }",
		"Assets/Game.Tests/SearchTests.cs": "class SearchTests { object o = TypeCache.GetTypesDerivedFrom<Other>(); }",
	}
	for _, testCase := range []struct {
		name string
		edit files
		want string
	}{
		{"by a base", files{"Assets/Game/Hammer.cs": "class Hammer : Tool { int i; }"}, "CacheTests HelperTests"},
		{"by an attribute", files{"Assets/Game/Saw.cs": "[Tool] class Saw { int i; }"}, "MarkTests"},
		{"a new type", files{"Assets/Game/Drill.cs": "class Drill : ITool { }"}, "CacheTests"},
		{"a removed type", files{"Assets/Game/Saw.cs": ""}, "MarkTests"},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			if got := classesOf(selectAfterEdit(t, before, testCase.edit)); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies that a test that opens scenes or assets is selected when something they can hold changed.
func TestSelectFollowsScenesAndAssets(t *testing.T) {
	before := files{
		"Assets/Game/Door.cs":              "class Door : MonoBehaviour { Lock lockOf; }",
		"Assets/Game/Gate.cs":              "class Gate : Door { }",
		"Assets/Game/Lock.cs":              "class Lock { }",
		"Assets/Game/Knob.cs":              "class Knob : IKControl, ILatch { } interface ILatch { }",
		"Assets/Game/Plain.cs":             "class Plain { }",
		"Assets/Game/Tools.cs":             "class Tools : EditorWindow, IDisposable { } enum Size : byte { } class Oops : System.Exception { } class Small : Plain { } class Store : ScriptableSingleton<Store> { }",
		"Assets/Game/Twins.cs":             "namespace One { using Two; class Twin : Other { } } namespace Two { using One; class Twin { } class Other : Twin { } }",
		"Assets/Game/Lock.cs.meta":         "settings",
		"Assets/Game/Level.unity":          "scene",
		"Assets/Game.Tests/SceneTests.cs":  `class SceneTests { void Open() { SceneManager.LoadScene("Level"); } }`,
		"Assets/Game.Tests/PrefabTests.cs": `class PrefabTests { object o = Resources.Load<UnityEngine.GameObject>("Door"); }`,
		"Assets/Game.Tests/ImageTests.cs":  `class ImageTests { object o = Resources.Load<UnityEngine.Texture2D>("Door"); }`,
		"Assets/Game.Tests/PlainTests.cs":  "class PlainTests { void Run() { } }",
		"Assets/Game.Tests/FakeTests.cs":   "class FakeTests { class Fake : MonoBehaviour { Plain plain; } }",
		"Assets/Game.Tests/StubTests.cs":   "class StubTests { Stub stub; } class Stub : MonoBehaviour { }",
	}
	for _, testCase := range []struct {
		name string
		edit files
		want string
	}{
		{"a component", files{"Assets/Game/Door.cs": "class Door : MonoBehaviour { Lock lockOf; int i; }"}, "PrefabTests SceneTests"},
		{"a type that a component uses", files{"Assets/Game/Lock.cs": "class Lock { int i; }"}, "PrefabTests SceneTests"},
		{"a component that only Unity recognizes", files{"Assets/Game/Knob.cs": "class Knob : Button { int i; }"}, "PrefabTests SceneTests"},
		{"a removed component", files{"Assets/Game/Door.cs": ""}, "PrefabTests SceneTests"},
		{"a removed component with a base in the project", files{"Assets/Game/Gate.cs": ""}, "PrefabTests SceneTests"},
		{"a removed component with a base outside the project", files{"Assets/Game/Knob.cs": ""}, "PrefabTests SceneTests"},
		{"removed classes with bases that are never stored", files{"Assets/Game/Tools.cs": ""}, ""},
		{"removed classes whose names look like a circle of bases", files{"Assets/Game/Twins.cs": ""}, ""},
		{"a component that became a plain class", files{"Assets/Game/Door.cs": "class Door { Lock lockOf; }"}, "PrefabTests SceneTests"},
		{"a type that only a component inside a test uses", files{"Assets/Game/Plain.cs": "class Plain { int i; }"}, "FakeTests"},
		{"a test with a component inside", files{"Assets/Game.Tests/FakeTests.cs": "class FakeTests { class Fake : MonoBehaviour { } }"}, "FakeTests"},
		{"a component without a script of its own", files{"Assets/Game.Tests/StubTests.cs": "class StubTests { Stub stub; } class Stub : MonoBehaviour { int i; }"}, "Stub StubTests"},
		{"an asset", files{"Assets/Game/Level.unity": "edited"}, "ImageTests PrefabTests SceneTests"},
		{"the import settings of an asset", files{"Assets/Game/Door.png.meta": "edited"}, "ImageTests PrefabTests SceneTests"},
		{"the import settings of a script", files{"Assets/Game/Lock.cs.meta": "edited"}, "ImageTests PrefabTests SceneTests"},
		{"the import settings of a new script", files{"Assets/Game/New.cs.meta": "new"}, ""},
		{"the import settings of a folder", files{"Assets/Game.Tests.meta": "new"}, ""},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			layout := slices.Clone(testAssemblies)
			if knob, isEdited := testCase.edit["Assets/Game/Knob.cs"]; !isEdited || knob != "" {
				layout[0].AssetTypes = []string{"Knob"}
			}
			if door, isEdited := testCase.edit["Assets/Game/Door.cs"]; !isEdited || strings.Contains(door, "MonoBehaviour") {
				layout[0].AssetTypes = append(layout[0].AssetTypes, "Door")
			}
			if got := classesOf(selectAfterEditIn(t, layout, before, testCase.edit)); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies that code with a string that names a changed file is affected, wherever the file is.
func TestSelectFollowsStringsThatNameAFile(t *testing.T) {
	before := files{
		"Docs/data.json":                  "before",
		"Assets/Game.Tests/NameTests.cs":  `class NameTests { string s = "data.json"; }`,
		"Assets/Game.Tests/PathTests.cs":  `class PathTests { string s = @"..\..\Docs\data.json"; }`,
		"Assets/Game.Tests/PartTests.cs":  `class PartTests { string s = $"{Root}/Docs/data.json"; }`,
		"Assets/Game.Tests/OtherTests.cs": `class OtherTests { string s = "Other/data.json"; string r = "data"; }`,
	}
	if got := classesOf(selectAfterEdit(t, before, files{"Docs/data.json": "after"})); got != "NameTests PartTests PathTests" {
		t.Fatalf("classes = %q", got)
	}
}

// Verifies what a file selects that is neither a script nor an asset.
func TestSelectKnowsWhatOtherFilesMean(t *testing.T) {
	before := game()
	before["Assets/Shop.Tests/ShopTests.cs"] = "class ShopTests { }"
	before["Assets/Gone/Gone.asmdef"] = `{ "name": "Gone" }`
	for _, testCase := range []struct {
		file      string
		text      string
		want      string
		wantWhole bool
	}{
		{"Assets/Shop.Tests/Shop.Tests.asmdef", "\ufeff{ \"name\": \"Shop.Tests\" }", "ShopTests", false},
		{"Assets/Elsewhere/Elsewhere.asmdef", `{ "name": "Elsewhere" }`, "", false},
		{"Assets/Gone/Gone.asmdef", "", "", true},
		{"ProjectSettings/TagManager.asset", "edited", "", true},
		{"Packages/manifest.json", "edited", "", true},
		{"Packages/packages-lock.json", "edited", "", true},
		{"Assets/Plugins/Library.dll", "edited", "", true},
		{"Assets/csc.rsp", "edited", "", true},
		{"Assets/Samples~/Player.cs", "class Player { }", "", false},
		{"Assets/iOS/Native.cs", "class Player { }", "", false},
		{"README.md", "edited", "", false},
	} {
		t.Run(testCase.file, func(t *testing.T) {
			selection := selectAfterEdit(t, before, files{testCase.file: testCase.text})
			if got := classesOf(selection); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
			if isWhole := strings.Contains(selection.WholeSuiteReason, testCase.file); isWhole != testCase.wantWhole {
				t.Fatalf("whole suite reason = %q, want one: %v", selection.WholeSuiteReason, testCase.wantWhole)
			}
		})
	}
}

// Verifies that a changed script counts as untested only when it still exists, its code changed, and it reaches no class
// with tests. A script that Unity compiles into no assembly reaches none.
func TestScriptsWithoutTests(t *testing.T) {
	before := game()
	before["Assets/Game/Quiet.cs"] = "class Quiet { }"
	before["Assets/Game/Gone.cs"] = "class Gone { }"
	selection := selectAfterEdit(t, before, files{
		"Assets/Game/Player.cs": "namespace Game { public class Player { public int Max() { return 1; } } }",
		"Assets/Game/Enemy.cs":  "namespace Game { public partial class Enemy { int i; } }",
		"Assets/Game/New.cs":    "class New { }",
		"Assets/Game/Quiet.cs":  "// Said more\nclass Quiet { }",
		"Assets/Game/Gone.cs":   "",
		"Assets/iOS/Native.cs":  "class Native { }",
		"Assets/Old~/Hidden.cs": "class Hidden { }",
	})
	want := []string{"Assets/Game/Enemy.cs", "Assets/Game/New.cs", "Assets/iOS/Native.cs"}
	if got := selection.ScriptsWithoutTests([]string{"PlayerTests, Game.Tests"}); !slices.Equal(got, want) {
		t.Fatalf("scripts without tests = %v", got)
	}
}

// Verifies that scripts of a package reached through a link are matched with the files git reports for it.
func TestSelectFindsScriptsBehindALink(t *testing.T) {
	root := resolveLinks(t.TempDir())
	target := filepath.Join(root, "Shared")
	project := filepath.Join(root, "Project")
	for _, folder := range []string{target, filepath.Join(project, "Packages")} {
		if err := os.MkdirAll(folder, 0o755); err != nil {
			t.Fatal(err)
		}
	}
	if err := os.WriteFile(filepath.Join(target, "SharedTests.cs"), []byte("class SharedTests { int i; }"), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := os.Symlink(target, filepath.Join(project, "Packages", "shared")); err != nil {
		t.Skipf("no links here: %v", err)
	}
	changes := Changes{projectRoot: project, files: []changedFile{{
		name:   "../Shared/SharedTests.cs",
		path:   filepath.Join(target, "SharedTests.cs"),
		former: "class SharedTests { }",
	}}}
	selection, err := changes.Select([]Assembly{{Name: "Shared", Sources: []string{"Packages/shared/SharedTests.cs"}, HasTests: true}})
	if err != nil {
		t.Fatal(err)
	}
	if want := []string{"SharedTests, Shared"}; !slices.Equal(selection.Classes, want) {
		t.Fatalf("classes = %v, want %v", selection.Classes, want)
	}
}

// Verifies that a script is found when git spells its path in other letter case than the file system.
func TestScriptLocatorIgnoresLetterCase(t *testing.T) {
	locator := newScriptLocator([][]string{{"/project/Assets/Game/Door.cs"}}, []Assembly{{Name: "Game"}})
	if _, isFound := locator.findSource("/project/Assets/game/door.cs"); !isFound {
		t.Fatal("the script must be found")
	}
}
