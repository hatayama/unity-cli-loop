package affectedtests

import (
	"fmt"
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
	return selectAfterEditIn(t, Project{Assemblies: testAssemblies}, before, edit)
}

// selectAfterEditIn adds the scripts to the assemblies of the project that compile them.
func selectAfterEditIn(t *testing.T, project Project, before files, edit files) Selection {
	t.Helper()
	changes := Changes{projectRoot: filepath.Join(resolveLinks(t.TempDir()), "Project")}
	after := maps.Clone(before)
	for _, name := range slices.Sorted(maps.Keys(edit)) {
		change := changedFile{name: name, path: filepath.Join(changes.projectRoot, filepath.FromSlash(name))}
		former, existed := before[name]
		if _, isSettings := cutScriptSettings(name); isSettings || isScript(name) {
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
	project.Assemblies = slices.Clone(project.Assemblies)
	for name, text := range after {
		path := filepath.Join(changes.projectRoot, filepath.FromSlash(name))
		if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(path, []byte(text), 0o644); err != nil {
			t.Fatal(err)
		}
		if index := findTestAssembly(project.Assemblies, name); isScript(name) && index >= 0 {
			sources := project.Assemblies[index].Sources
			project.Assemblies[index].Sources = append(slices.Clone(sources), name)
		}
	}
	if project.RemovedScriptAssemblies == nil {
		for _, script := range changes.RemovedScripts() {
			project.RemovedScriptAssemblies = append(project.RemovedScriptAssemblies, "")
			if index := findTestAssembly(project.Assemblies, script); index >= 0 {
				project.RemovedScriptAssemblies[len(project.RemovedScriptAssemblies)-1] = project.Assemblies[index].Name
			}
		}
	}
	selection, err := changes.Select(project)
	if err != nil {
		t.Fatal(err)
	}
	return selection
}

// findTestAssembly returns the position of the assembly named like a folder on the path, or -1.
func findTestAssembly(assemblies []Assembly, path string) int {
	return slices.IndexFunc(assemblies, func(assembly Assembly) bool {
		return strings.Contains(path, "/"+assembly.Name+"/")
	})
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

// Verifies that code of a whole assembly counts when it changed or is gone, and not when only a type next to it changed.
func TestSelectComparesCodeOfTheWholeAssembly(t *testing.T) {
	before := game()
	before["Assets/Game/Usings.cs"] = "global using Other; class Idle { }"
	for text, want := range map[string]string{
		"":                                  "EnemyTests PlayerTests",
		"global using More; class Idle { }": "EnemyTests PlayerTests",
		"global using Other; class Idle { int i; }": "",
	} {
		if got := classesOf(selectAfterEdit(t, before, files{"Assets/Game/Usings.cs": text})); got != want {
			t.Errorf("classes = %q, want %q after %q", got, want, text)
		}
	}
}

// Verifies that the parts of a type count together, whichever files they are in.
func TestSelectIgnoresPartsOfATypeThatChangePlaces(t *testing.T) {
	before := files{"Assets/Game.Tests/EnemyTests.cs": "class EnemyTests { Enemy enemy; }"}
	edit := files{}
	parts := []string{"int a;", "int b;", "int c;", "int d;", "int e;"}
	for index, part := range parts {
		before[fmt.Sprintf("Assets/Game/Enemy%d.cs", index)] = "partial class Enemy { " + part + " }"
		edit[fmt.Sprintf("Assets/Game/Enemy%d.cs", (index+1)%len(parts))] = "partial class Enemy { " + part + " }"
	}
	if got := classesOf(selectAfterEdit(t, before, edit)); got != "" {
		t.Fatalf("classes = %q, want none", got)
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
		{"through an alias and a double colon", "using G = Game; class T { G::Player p; }", "T"},
		{"in the global namespace", "namespace Game { class T { global::Loose l; } }", "Game.T"},
		{"through a using directive from the global namespace", "using global::Game; class T { Player p; }", "T"},
		{"through a using directive relative to its namespace", "namespace Game { using Parts; class T { Wheel w; } }", "Game.T"},
		{"through an alias of its assembly", "extern alias Lib; class T { Lib::Loose l; }", "T"},
		{"through a static using", "using static Game.Player; class T { int i = Make(); }", "T"},
		{"with a name that is a keyword", "using Game; class T { @event e; }", "T"},
		{"from a nested namespace", "namespace Game.Tests { class T { Player p; } }", "Game.Tests.T"},
		{"as a base", "using Game; class T : Player { }", "T"},
		{"as an attribute", "using Game; [Marker] class T { }", "T"},
		{"as an attribute with its namespace", "[Game.Marker] class T { }", "T"},
		{"as a generic attribute", "using Game; [Marker<int>] class T { }", "T"},
		{"as the target of an extension method", "using Game; class T { int i = 1.Twice(); }", "T"},
		{"as a string for reflection", `class T { object o = Type.GetType("Game.Player, Game"); }`, "T"},
		{"as a string for reflection on a generic type", "class T { object o = Type.GetType(\"Game.Player`1, Game\"); }", "T"},
		{"as a type argument in a string", "class T { object o = Type.GetType(\"Other.Box`1[[Game.Player, Game]], Other\"); }", "T"},
		{"inside an interpolated string", `using Game; class T { string s = $"{Player.Count}"; }`, "T"},
		{"without its namespace", "class T { Player p; }", ""},
		{"in another namespace", "class T { Other.Player p; }", ""},
		{"in the global namespace, where it is not", "using Game; class T { global::Player p; }", ""},
		{"in a namespace, where it is not", "class T { Other.Loose l; }", ""},
		{"as a method with the name of an extension method", "using Game; class T { int i = Twice(1); }", ""},
		{"through a using directive relative to another namespace", "namespace Other { using Parts; class T { Wheel w; } }", ""},
		{"in a comment", "using Game; class T { /* Player */ }", ""},
		{"as the name of a type inside", "using Game; class T { class Player { } }", ""},
	}
	edited := `namespace Game {
	public class Player { public static int Count = 1; }
	public class @event { int i = 1; }
	public class MarkerAttribute : Attribute { int i = 1; }
	public static class Extensions { public static int Twice(this int i) { return i + i; } }
	namespace Parts { public class Wheel { int i = 1; } }
}
public class Loose { int i = 1; }`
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

// Verifies that global using directives and attributes of an assembly count for all of its code, and for no other.
func TestSelectFollowsCodeOfTheWholeAssembly(t *testing.T) {
	for _, testCase := range []struct {
		name  string
		whole string
		test  string
		want  string
	}{
		{"a global namespace", "global using Game;", "class T { Player p; }", "T"},
		{"a global namespace with its root", "global using global::Game;", "class T { Player p; }", "T"},
		{"a global static class", "global using static Helper;", "class T { int i = Make(); }", "T"},
		{"a global alias of a type", "global using P = Game.Player;", "class T { P p; }", "T"},
		{"a global alias of a namespace", "global using G = Game;", "class T { G.Player p; }", "T"},
		{"an attribute", "using Game; [assembly: Marker]", "class T { }", "T"},
		{"a global namespace that did not change", "global using Other;", "class T { Player p; }", ""},
		{"a namespace opened for the attributes only", "using Game; [assembly: Other]", "class T { Player p; }", ""},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			code := "namespace Game { public class Player { int i = 1; } class MarkerAttribute { int i = 1; } } static class Helper { int i = 1; }"
			before := files{
				"Assets/Game/Code.cs":        code,
				"Assets/Game.Tests/Whole.cs": testCase.whole,
				"Assets/Game.Tests/T.cs":     testCase.test,
				"Assets/Shop.Tests/S.cs":     "class S { Player p; P q; G.Player r; int i = Make(); }",
			}
			edit := files{"Assets/Game/Code.cs": strings.ReplaceAll(code, "1", "2")}
			if got := classesOf(selectAfterEdit(t, before, edit)); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies that an equal name in an assembly that cannot use the changed one selects nothing, unless a string names
// the type for reflection, which needs no reference.
func TestSelectKeepsToTheReferencesOfAssemblies(t *testing.T) {
	before := files{
		"Assets/Shop/Price.cs":            "public class Price { }",
		"Assets/Shop.Tests/PriceTests.cs": "class PriceTests { Price p; }",
		"Assets/Game.Tests/OtherTests.cs": "class Price { } class OtherTests { Price p; }",
		"Assets/Game.Tests/NameTests.cs":  `class NameTests { object o = Type.GetType("Price, Shop"); }`,
	}
	if got := classesOf(selectAfterEdit(t, before, files{"Assets/Shop/Price.cs": "public class Price { int i; }"})); got != "NameTests PriceTests" {
		t.Fatalf("classes = %q, want NameTests PriceTests", got)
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
		"Assets/Game.Tests/BaseTests.cs":   "class BaseTests : AnyTests<ITool> { } class AnyTests<T> { object o = TypeCache.GetTypesDerivedFrom<T>(); }",
		"Assets/Game/Plugin.cs":            "public class Plugin { public object FindAll() { return TypeCache.GetTypesDerivedFrom<Plugin>(); } }",
		"Assets/Game/Sound.cs":             "class Sound : Plugin { }",
		"Assets/Game/Light.cs":             "class Light : Plugin { }",
		"Assets/Game.Tests/PluginTests.cs": "class PluginTests { object o = new Light().FindAll(); }",
		"Assets/Game/Box.cs":               "class Box { public class Part { } public class PartAttribute : Attribute { } }",
		"Assets/Game/Screw.cs":             "class Screw : Box.Part { }",
		"Assets/Game/Nail.cs":              "[Box.Part] class Nail { }",
		"Assets/Game.Tests/BoxTests.cs":    "class BoxTests { object o = TypeCache.GetTypesDerivedFrom<Box.Part>(); }",
		"Assets/Game/Wrench.cs":            "class Wrench : Tool { object o = TypeCache.GetTypesDerivedFrom<Other>(); }",
		"Assets/Game.Tests/WrenchTests.cs": "class WrenchTests { Wrench w; }",
	}
	for _, testCase := range []struct {
		name string
		edit files
		want string
	}{
		{"by a base", files{"Assets/Game/Hammer.cs": "class Hammer : Tool { int i; }"}, "BaseTests CacheTests HelperTests"},
		{"by an attribute", files{"Assets/Game/Saw.cs": "[Tool] class Saw { int i; }"}, "MarkTests"},
		{"by a base inside another type", files{"Assets/Game/Screw.cs": "class Screw : Box.Part { int i; }"}, "BoxTests"},
		{"by an attribute inside another type", files{"Assets/Game/Nail.cs": "[Box.Part] class Nail { int i; }"}, "BoxTests"},
		{"by a base that searches", files{"Assets/Game/Sound.cs": "class Sound : Plugin { int i; }"}, "PluginTests"},
		{"a new type", files{"Assets/Game/Drill.cs": "class Drill : ITool { }"}, "BaseTests CacheTests"},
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
	const door = "class Door : MonoBehaviour { Lock lockOf; }"
	before := files{
		"Assets/Game/Door.cs":                 door,
		"Assets/Game/Hatches.cs":              "enum Side { } class Hatch : MonoBehaviour { }",
		"Assets/Game/Hatches.cs.meta":         "guid: a1",
		"Assets/Game/Hooks.cs":                "partial class Hook : MonoBehaviour { }",
		"Assets/Game/Lamps.cs":                "class Lamps { interface ILight { } class Lamp : ScriptableObject { [SerializeReferenceAttribute] ILight light; } }",
		"Assets/Game/Glow.cs":                 "class Glow : Lamps.ILight { }",
		"Assets/Game/Rails.cs":                "class Rails { class Rail : MonoBehaviour { } class Siding : MonoBehaviour { } }",
		"Assets/Game/Fence.cs":                "class Fence : Rails.Rail { }",
		"Assets/Game/Panels.cs":               "class Panels { class Panel : VisualElement { } }",
		"Assets/Game/BrightLamps.cs":          "class BrightLamps : Lamps { }",
		"Assets/Game/Gleam.cs":                "class Gleam : BrightLamps.ILight { }",
		"Assets/Game/Latches.cs":              "class Latches { } class Latch : Door, ILatch { }",
		"Assets/Game/Sounds.cs":               "class Sounds { interface ILoud : IEffect { } }",
		"Assets/Game/Bang.cs":                 "class Bang : Sounds.ILoud { }",
		"Assets/Game/Boom.cs":                 "class Boom : Sounds, Sounds.ILoud { }",
		"Assets/Game/Sparks.cs":               "class Sparks { class Spark : IEffect { } }",
		"Assets/Game/Signals.cs":              "class Signals { class Signal : ScriptableObject { } class Signal<T> : ScriptableObject { } }",
		"Assets/Game/UI.cs":                   "class UI { }",
		"Assets/Game/Switch.cs":               "class Switch : UI.Button { }",
		"Assets/Game/Boards.cs":               "namespace UI { class Board { } }",
		"Assets/Game/Shelf.cs":                "class Shelf : UI.Board { }",
		"Assets/Game/Gate.cs.meta":            "guid: c1",
		"Assets/Game/Gate.cs":                 "partial class Gate : Door { }",
		"Assets/Game/Gate.More.cs":            "partial class Gate { }",
		"Assets/Game/Gate.More.cs.meta":       "guid: c2",
		"Assets/Game/Posts.cs":                "class Posts { } partial class Gate { }",
		"Assets/Game/Posts.cs.meta":           "guid: c3",
		"Assets/Game/Modes.cs":                "enum Mode { }",
		"Assets/Game/Portal.cs":               "class Portal : Gate { }",
		"Assets/Game/Lock.cs":                 "class Lock { }",
		"Assets/Game/Knob.cs":                 "class Knob : IKControl, ILatch { } interface ILatch { }",
		"Assets/Game/Plain.cs":                "class Plain { }",
		"Assets/Game/Tools.cs":                "class Tools : EditorWindow, IDisposable { } enum Size : byte { } class Oops : System.Exception { } partial class Small : Plain { } partial class Small { } class Store : ScriptableSingleton<Store> { }",
		"Assets/Game/Twins.cs":                "namespace One { using Two; class Twin : Other { } } namespace Two { using One; class Twin { } class Other : Twin { } }",
		"Assets/Game/Effects.cs":              "interface IEffect { } interface ISound : IEffect { } class Skill : ScriptableObject { [SerializeReference] IEffect effect; }",
		"Assets/Game/Fire.cs":                 "class Fire : ISound { }",
		"Assets/Game/Feed.cs":                 "partial class Feed : Stream { }",
		"Assets/Game/Feed.More.cs":            "partial class Feed { }",
		"Assets/Game/Lock.cs.meta":            "settings",
		"Assets/Game/Level.unity":             "scene",
		"Assets/Game.Tests/SceneTests.cs":     `class SceneTests { void Open() { SceneManager.LoadScene("Level"); } }`,
		"Assets/Game.Tests/PrefabTests.cs":    `class PrefabTests { object o = Resources.Load<UnityEngine.GameObject>("Door"); }`,
		"Assets/Game.Tests/LayoutTests.cs":    `class LayoutTests { object o = Resources.Load<VisualTreeAsset>("Door"); }`,
		"Assets/Game.Tests/ImageTests.cs":     `class ImageTests { object o = Resources.Load<UnityEngine.Texture2D>("Door"); }`,
		"Assets/Game.Tests/ListTests.cs":      `class ListTests { object o = AssetDatabase.FindAssets("t:Prefab"); }`,
		"Assets/Game.Tests/PlainTests.cs":     "class PlainTests { void Run() { } }",
		"Assets/Game.Tests/FakeTests.cs":      "class FakeTests { class Fake : MonoBehaviour { Plain plain; } }",
		"Assets/Game.Tests/FakeTests.cs.meta": "guid: d1",
		"Assets/Game.Tests/StubTests.cs":      "class StubTests { Stub stub; } class Stub : MonoBehaviour, IDisposable { }",
	}
	const withScripts = "LayoutTests PrefabTests SceneTests"
	const all = "ImageTests LayoutTests ListTests PrefabTests SceneTests"
	for _, testCase := range []struct {
		name string
		edit files
		// stored are the types that Unity says assets can hold after the edit.
		stored string
		want   string
	}{
		{"a component", files{"Assets/Game/Door.cs": "class Door : MonoBehaviour { Lock lockOf; int i; }"}, "Door Gate Portal", withScripts},
		{"a type that a component uses", files{"Assets/Game/Lock.cs": "class Lock { int i; }"}, "Door", withScripts},
		{"a component that only Unity recognizes", files{"Assets/Game/Knob.cs": "class Knob : Button { int i; }"}, "Knob", withScripts},
		{"a removed component", files{"Assets/Game/Door.cs": ""}, "", withScripts},
		{"a removed component with a base in the project", files{"Assets/Game/Portal.cs": ""}, "Door Gate", withScripts},
		{"a removed component whose base changed in a part without the base", files{"Assets/Game/Portal.cs": "", "Assets/Game/Gate.More.cs": "/* said */ partial class Gate { }"}, "Door", withScripts},
		{"a removed component with a base outside the project", files{"Assets/Game/Knob.cs": ""}, "Door", withScripts},
		{"removed classes with bases that are never stored", files{"Assets/Game/Tools.cs": ""}, "Door", ""},
		{"removed classes whose names look like a circle of bases", files{"Assets/Game/Twins.cs": ""}, "Door", ""},
		{"a removed class that a serialized reference could hold", files{"Assets/Game/Fire.cs": ""}, "Skill", withScripts},
		{"a class that a serialized reference can no longer hold", files{"Assets/Game/Fire.cs": "class Fire : IDisposable { }"}, "Skill", withScripts},
		{"a component that became a plain class", files{"Assets/Game/Door.cs": "class Door { Lock lockOf; }"}, "", withScripts},
		{"a component that gave its base to a class inside it", files{"Assets/Game/Door.cs": "class Door { Lock lockOf; class Frame : MonoBehaviour { } }"}, "", withScripts},
		{"a component that got a plain base", files{"Assets/Game/Door.cs": "class Door : List<int> { Lock lockOf; }"}, "", withScripts},
		{"a component in a file with another name", files{"Assets/Game/Door.cs": "", "Assets/Game/Renamed.cs": "class Door : MonoBehaviour { Lock lockOf; }"}, "", withScripts},
		{"a class that became a component in a file with another name", files{"Assets/Game/Plain.cs": "", "Assets/Game/Plains.cs": "class Plain : MonoBehaviour { }"}, "Door", "FakeTests"},
		{"a class with a base outside the project that changed in another part", files{"Assets/Game/Feed.More.cs": "partial class Feed { int i; }"}, "Door", ""},
		{"a component in another folder", files{"Assets/Game/Door.cs": "", "Assets/Game/Big/Door.cs": door}, "Door", ""},
		{"a component that left its script", files{"Assets/Game/Door.cs": "class Frame { }", "Assets/Game/Parts.cs": door}, "Door", withScripts},
		{"a component with a type parameter", files{"Assets/Game/Door.cs": "class Door<T> : MonoBehaviour { Lock lockOf; }"}, "", withScripts},
		{"a component in a script that is now that of another class", files{"Assets/Game/Hatches.cs": before["Assets/Game/Hatches.cs"] + " class Hatches { }"}, "Door", withScripts},
		{"a component in a script with a new struct before it", files{"Assets/Game/Hatches.cs": "struct Size { } class Hatch : MonoBehaviour { }"}, "Door", withScripts},
		{"a component in a script with a new interface before it", files{"Assets/Game/Hatches.cs": "interface ISize { } class Hatch : MonoBehaviour { }"}, "Door", withScripts},
		{"a component in a script with a new generic class before it", files{"Assets/Game/Hatches.cs": "class Size<T> { } class Hatch : MonoBehaviour { }"}, "Door", withScripts},
		{"a component in a script with new types before it that Unity passes over", files{"Assets/Game/Hatches.cs": "record Size { } delegate void Act(); class Hatch : MonoBehaviour { }"}, "Door Hatch", ""},
		{"a component in a script that now has the name of a generic class", files{"Assets/Game/Hatches.cs": before["Assets/Game/Hatches.cs"] + " class Hatches<T> { }"}, "Door Hatch", ""},
		{"a component with parts in two scripts with other names", files{"Assets/Game/Hatches.More.cs": "partial class Hatch { }", "Assets/Game/Hatches.cs": "partial class Hatch : MonoBehaviour { }"}, "Door", withScripts},
		{"a component with a new part in a script with another name than its own", files{"Assets/Game/Hooks.More.cs": "partial class Hook { }"}, "Door", withScripts},
		{"a component in a script with a new class behind it", files{"Assets/Game/Hatches.cs": before["Assets/Game/Hatches.cs"] + " class Handle { }"}, "Door Hatch", ""},
		{"a moved component with its .meta file", files{"Assets/Game/Hatches.cs": "", "Assets/Game/Hatches.cs.meta": "", "Assets/Game/Hatch.cs": before["Assets/Game/Hatches.cs"], "Assets/Game/Hatch.cs.meta": "guid: a1"}, "Door Hatch", ""},
		{"a moved component without its .meta file", files{"Assets/Game/Hatches.cs": "", "Assets/Game/Hatches.cs.meta": "", "Assets/Game/Parts/Hatches.cs": before["Assets/Game/Hatches.cs"], "Assets/Game/Parts/Hatches.cs.meta": "guid: b2"}, "Door Hatch", withScripts},
		{"a moved component without its .meta file whose other part stays", files{"Assets/Game/Gate.cs": "", "Assets/Game/Gate.cs.meta": "", "Assets/Game/Parts/Gate.cs": before["Assets/Game/Gate.cs"], "Assets/Game/Parts/Gate.cs.meta": "guid: b2"}, "Door Gate", withScripts},
		{"another part of a component moved without its .meta file", files{"Assets/Game/Gate.More.cs": "", "Assets/Game/Gate.More.cs.meta": "", "Assets/Game/Parts/Gate.More.cs": before["Assets/Game/Gate.More.cs"], "Assets/Game/Parts/Gate.More.cs.meta": "guid: b2"}, "Door Gate", ""},
		{"a component whose parts moved to one script without their .meta files", files{
			"Assets/Game/Gate.cs": "", "Assets/Game/Gate.cs.meta": "", "Assets/Game/Gate.More.cs": "", "Assets/Game/Gate.More.cs.meta": "", "Assets/Game/Posts.cs": "", "Assets/Game/Posts.cs.meta": "",
			"Assets/Game/Parts/Gate.cs": before["Assets/Game/Gate.cs"] + before["Assets/Game/Gate.More.cs"] + before["Assets/Game/Posts.cs"], "Assets/Game/Parts/Gate.cs.meta": "guid: b2",
		}, "Door Gate", withScripts},
		{"a component in a script renamed in other letters without its .meta file", files{"Assets/Game/Hatches.cs": "", "Assets/Game/Hatches.cs.meta": "", "Assets/Game/hatches.cs": before["Assets/Game/Hatches.cs"], "Assets/Game/hatches.cs.meta": "guid: b2"}, "Door Hatch", withScripts},
		{"a removed component with a base inside another type", files{"Assets/Game/Fence.cs": ""}, "Door", withScripts},
		{"a class that lost one of its bases, but not the one of a component", files{"Assets/Game/Latches.cs": "class Latches { } class Latch : Door { }"}, "Door", ""},
		{"a type with an inner class that lost the base of a component elsewhere", files{"Assets/Game/Rails.cs": "class Rails { class Rail { } class Siding : MonoBehaviour { } }"}, "Door", withScripts},
		{"a type with an inner class that changed and kept its base", files{"Assets/Game/Rails.cs": "class Rails { class Rail : MonoBehaviour { int i; } class Siding : MonoBehaviour { } }"}, "Door", ""},
		{"a removed UI element inside another type", files{"Assets/Game/Panels.cs": "class Panels { }"}, "Door", withScripts},
		{"a removed class with a base in a namespace named like a type", files{"Assets/Game/Shelf.cs": ""}, "Door", ""},
		{"a removed component with a base in a namespace named like a type", files{"Assets/Game/Switch.cs": ""}, "Door", withScripts},
		{"a removed class that a serialized reference could hold by a base inside another type", files{"Assets/Game/Bang.cs": ""}, "Door", withScripts},
		{"a removed class that a serialized reference could hold by a base inside its other base", files{"Assets/Game/Boom.cs": ""}, "Door", withScripts},
		{"a removed class that a serialized reference could hold by a base inside the base of another type", files{"Assets/Game/Gleam.cs": ""}, "Door", withScripts},
		{"a type whose inner interface lost the base of a serialized reference", files{"Assets/Game/Sounds.cs": "class Sounds { interface ILoud { } }"}, "Door", withScripts},
		{"a type whose inner class a serialized reference can no longer hold", files{"Assets/Game/Sparks.cs": "class Sparks { }"}, "Door", withScripts},
		{"a type with a renamed inner class that a serialized reference could hold", files{"Assets/Game/Sparks.cs": "class Sparks { class Flash : IEffect { } }"}, "Door", withScripts},
		{"a type with an inner class that lost the base which a generic one with its name keeps", files{"Assets/Game/Signals.cs": "class Signals { class Signal { } class Signal<T> : ScriptableObject { } }"}, "Door", withScripts},
		{"a moved class with a base outside the project", files{"Assets/Game/Feed.cs": "", "Assets/Game/Parts/Feed.cs": before["Assets/Game/Feed.cs"]}, "Door", ""},
		{"a removed class that a serialized reference inside another type could hold", files{"Assets/Game/Glow.cs": ""}, "Door", withScripts},
		{"a type that only a component inside a test uses", files{"Assets/Game/Plain.cs": "class Plain { int i; }"}, "Door", "FakeTests"},
		{"a test with a component inside", files{"Assets/Game.Tests/FakeTests.cs": "class FakeTests { class Fake : MonoBehaviour { } }"}, "Door", "FakeTests"},
		{"a moved test with a component inside without its .meta file", files{"Assets/Game.Tests/FakeTests.cs": "", "Assets/Game.Tests/FakeTests.cs.meta": "", "Assets/Game.Tests/Parts/FakeTests.cs": before["Assets/Game.Tests/FakeTests.cs"], "Assets/Game.Tests/Parts/FakeTests.cs.meta": "guid: d2"}, "Door", ""},
		{"a component without a script of its own", files{"Assets/Game.Tests/StubTests.cs": "class StubTests { Stub stub; } class Stub : MonoBehaviour { int i; }"}, "Door", "Stub StubTests"},
		{"a component without a script of its own in another file", files{"Assets/Game.Tests/StubTests.cs": "", "Assets/Game.Tests/Moved.cs": before["Assets/Game.Tests/StubTests.cs"]}, "Door", ""},
		{"an asset", files{"Assets/Game/Level.unity": "edited"}, "Door", all},
		{"the import settings of an asset", files{"Assets/Game/Door.png.meta": "edited"}, "Door", all},
		{"the import settings of a script", files{"Assets/Game/Lock.cs.meta": "edited"}, "Door", all},
		{"the import settings of a new script", files{"Assets/Game/New.cs.meta": "new"}, "Door", ""},
		{"the import settings of a folder", files{"Assets/Game.Tests.meta": "new"}, "Door", ""},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			assemblies := slices.Clone(testAssemblies)
			assemblies[0].AssetTypes = strings.Fields(testCase.stored)
			if got := classesOf(selectAfterEditIn(t, Project{Assemblies: assemblies}, before, testCase.edit)); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies that the ways to open a scene or an asset are recognized, and which of them can bring in scripts.
func TestSelectRecognizesHowCodeOpensAssets(t *testing.T) {
	const component, asset = "Assets/Game/Door.cs", "Assets/Game/Door.prefab"
	for code, want := range map[string]string{
		`SceneManager.LoadSceneAsync("Level")`:                          component + " " + asset,
		`EditorSceneManager.OpenScene("Assets/Level.unity")`:            component + " " + asset,
		`AssetDatabase.LoadAssetAtPath<GameObject>(path)`:               component + " " + asset,
		`AssetDatabase.LoadAssetByGUID<GameObject>(id)`:                 component + " " + asset,
		`AssetDatabase.LoadAllAssetRepresentationsAtPath(path)`:         component + " " + asset,
		`AssetDatabase.LoadObjectAsync(path, id)`:                       component + " " + asset,
		`AssetDatabase.LoadAssetAtPath<Texture2D>(path)`:                asset,
		`PrefabUtility.LoadPrefabContents(path)`:                        component + " " + asset,
		`PrefabUtility.LoadPrefabContentsIntoPreviewScene(path, scene)`: component + " " + asset,
		`InternalEditorUtility.LoadSerializedFileAndForget(path)`:       component + " " + asset,
		`Addressables.LoadAssetAsync<GameObject>("Door")`:               component + " " + asset,
		`bundle.LoadAssetAsync<GameObject>("Door")`:                     component + " " + asset,
		`bundle.LoadAssetAsync<Material>("Door")`:                       asset,
		`default(AssetReferenceGameObject)`:                             component + " " + asset,
		`default(AssetReferenceTexture2D)`:                              asset,
		`default(AssetReferenceT<GameObject>)`:                          component + " " + asset,
		`default(LazyLoadReference<GameObject>)`:                        component + " " + asset,
		`AssetDatabase.FindAssets("t:Prefab")`:                          asset,
		`AssetDatabase.GetAllAssetPaths()`:                              asset,
		`AssetDatabase.GetDependencies(path)`:                           asset,
		`AssetImporter.GetAtPath(path)`:                                 asset,
		`new GameObject("Door")`:                                        "",
	} {
		selecting := []string{}
		for _, changed := range []string{component, asset} {
			assemblies := slices.Clone(testAssemblies)
			assemblies[0].AssetTypes = []string{"Door"}
			before := files{component: "class Door : MonoBehaviour { }", asset: "before", "Assets/Game.Tests/T.cs": "class T { object o = " + code + "; }"}
			edit := files{changed: "class Door : MonoBehaviour { int i; }"}
			if classesOf(selectAfterEditIn(t, Project{Assemblies: assemblies}, before, edit)) == "T" {
				selecting = append(selecting, changed)
			}
		}
		if got := strings.Join(selecting, " "); got != want {
			t.Errorf("%s is affected by %q, want %q", code, got, want)
		}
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
		"Assets/Game.Tests/EndTests.cs":   `class EndTests { string s = "OldDocs/data.json"; string r = "ocs/data.json"; }`,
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
		{"Assets/Elsewhere/Elsewhere.asmdef", `{ "name": "Elsewhere" }`, "", true},
		{"Assets/Shop/Shop.asmdef", "{", "", true},
		{"Assets/Gone/Gone.asmdef", "", "", true},
		{"ProjectSettings/TagManager.asset", "edited", "", true},
		{"Packages/manifest.json", "edited", "", true},
		{"Packages/packages-lock.json", "edited", "", true},
		{"Assets/Plugins/Library.dll", "edited", "", true},
		{"Assets/Plugins/Library.dll.meta", "edited", "", true},
		{"Assets/Plugins/Other.DLL", "edited", "", true},
		{"Assets/Plugins/Native.bundle/Contents/MacOS/Native", "edited", "", true},
		{"Assets/Plugins/Native.bundle.meta", "edited", "", true},
		{"Assets/Sizes.Generator.additionalfile", "edited", "", true},
		{"Assets/csc.rsp", "edited", "", true},
		{"Assets/manifest.json", "edited", "", false},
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
// with tests, neither through its types nor by its name in a string. A script that Unity compiles into no assembly has
// no types to reach one.
func TestScriptsWithoutTests(t *testing.T) {
	before := game()
	before["Assets/Game/Sample.cs"] = "class Sample { }"
	before["Assets/Game.Tests/ReadTests.cs"] = `class ReadTests { object o = File.ReadAllText("Assets/Game/Sample.cs"); }`
	before["Assets/Game/Quiet.cs"] = "class Quiet { }"
	before["Assets/Game/Gone.cs"] = "class Gone { }"
	selection := selectAfterEdit(t, before, files{
		"Assets/Game/Player.cs": "namespace Game { public class Player { public int Max() { return 1; } } }",
		"Assets/Game/Enemy.cs":  "namespace Game { public partial class Enemy { int i; } }",
		"Assets/Game/New.cs":    "class New { }",
		"Assets/Game/Sample.cs": "class Sample { int i; }",
		"Assets/Game/Quiet.cs":  "// Said more\nclass Quiet { }",
		"Assets/Game/Gone.cs":   "",
		"Assets/iOS/Native.cs":  "class Native { }",
		"Assets/Old~/Hidden.cs": "class Hidden { }",
	})
	want := []string{"Assets/Game/Enemy.cs", "Assets/Game/New.cs", "Assets/iOS/Native.cs"}
	if got := selection.ScriptsWithoutTests([]string{"PlayerTests, Game.Tests", "ReadTests, Game.Tests"}); !slices.Equal(got, want) {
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
	selection, err := changes.Select(Project{Assemblies: []Assembly{
		{Name: "Shared", Sources: []string{"Packages/shared/SharedTests.cs"}, HasTests: true},
	}})
	if err != nil {
		t.Fatal(err)
	}
	if want := []string{"SharedTests, Shared"}; !slices.Equal(selection.Classes, want) {
		t.Fatalf("classes = %v, want %v", selection.Classes, want)
	}
}

// Verifies that a script is found when git spells its path in other letter case than the file system, and that scenes do
// not lose the component in it.
func TestSelectIgnoresTheLetterCaseOfPaths(t *testing.T) {
	root := resolveLinks(t.TempDir())
	sources := files{
		"Assets/Door.cs":       "class DoorTests { int i; }",
		"Assets/Hatch.cs":      "/* said */ class Hatch : MonoBehaviour { }",
		"Assets/SceneTests.cs": `class SceneTests { void Open() { SceneManager.LoadScene("Level"); } }`,
	}
	if err := os.MkdirAll(filepath.Join(root, "Assets"), 0o755); err != nil {
		t.Fatal(err)
	}
	for name, text := range sources {
		if err := os.WriteFile(filepath.Join(root, filepath.FromSlash(name)), []byte(text), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	changes := Changes{projectRoot: root, files: []changedFile{
		{name: "Assets/door.cs", path: filepath.Join(root, "Assets", "door.cs"), former: "class DoorTests { }"},
		{name: "Assets/hatch.cs", path: filepath.Join(root, "Assets", "hatch.cs"), former: "class Hatch : MonoBehaviour { }"},
	}}
	selection, err := changes.Select(Project{Assemblies: []Assembly{{Name: "Game", Sources: slices.Sorted(maps.Keys(sources)), HasTests: true}}})
	if err != nil {
		t.Fatal(err)
	}
	if want := []string{"DoorTests, Game"}; !slices.Equal(selection.Classes, want) {
		t.Fatalf("classes = %v, want %v", selection.Classes, want)
	}
}

// Verifies that a removed script counts for the assembly that Unity names, and for every test when Unity names none
// that it still compiles.
func TestSelectTakesTheAssemblyOfARemovedScriptFromUnity(t *testing.T) {
	before := game()
	before["Assets/Elsewhere/Another.cs"] = "class Another { }"
	before["Assets/Elsewhere/Player.More.cs"] = "namespace Game { partial class Player { } }"
	for _, testCase := range []struct {
		assembly  string
		want      string
		wantWhole bool
	}{
		{"Game", "PlayerTests", false},
		{"Shop", "", false},
		{"Gone", "", true},
		{"", "", true},
	} {
		t.Run(testCase.assembly, func(t *testing.T) {
			project := Project{Assemblies: testAssemblies, RemovedScriptAssemblies: []string{"Game", testCase.assembly}}
			selection := selectAfterEditIn(t, project, before, files{
				"Assets/Elsewhere/Another.cs":     "",
				"Assets/Elsewhere/Player.More.cs": "",
			})
			if got := classesOf(selection); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
			if isWhole := strings.Contains(selection.WholeSuiteReason, "Player.More.cs"); isWhole != testCase.wantWhole {
				t.Fatalf("whole suite reason = %q, want one: %v", selection.WholeSuiteReason, testCase.wantWhole)
			}
		})
	}
}

// Verifies that a removed script which Unity still lists, as it does until it looks at the files again, selects the tests
// of its types.
func TestSelectFollowsARemovedScriptThatUnityStillLists(t *testing.T) {
	assemblies := slices.Clone(testAssemblies)
	assemblies[0].Sources = []string{"Assets/Game/Player.cs"}
	selection := selectAfterEditIn(t, Project{Assemblies: assemblies}, game(), files{"Assets/Game/Player.cs": ""})
	if got := classesOf(selection); got != "PlayerTests" || selection.WholeSuiteReason != "" {
		t.Fatalf("classes = %q, want PlayerTests; whole suite: %q", got, selection.WholeSuiteReason)
	}
}

// Verifies which paths Unity is asked about, and how they are written.
func TestRemovedScriptsAreNamedTheWayUnityFindsThem(t *testing.T) {
	outside := filepath.Join(t.TempDir(), "Shared", "Old.cs")
	changes := Changes{files: []changedFile{
		{name: "Assets/Old.cs", path: "/project/Assets/Old.cs", status: fileDeleted},
		{name: "Assets/Old.png", path: "/project/Assets/Old.png", status: fileDeleted},
		{name: "Assets/New.cs", path: "/project/Assets/New.cs", status: fileAdded},
		{name: "../Shared/Old.cs", path: outside, status: fileDeleted},
	}}
	if got, want := changes.RemovedScripts(), []string{"Assets/Old.cs", filepath.ToSlash(outside)}; !slices.Equal(got, want) {
		t.Fatalf("removed scripts = %v, want %v", got, want)
	}
}

// Verifies that the files of a package in a folder outside the project count like those below Packages, and those
// beside the package do not.
func TestSelectFollowsThePackagesOfTheProject(t *testing.T) {
	project := Project{
		Assemblies: []Assembly{{Name: "Shared"}, {Name: "Game.Tests", References: []string{"Shared"}, HasTests: true}},
		Packages:   []Package{{Name: "com.example.shared", Folder: "../Shared"}, {Name: "com.example.own", Folder: "Packages/own"}},
	}
	before := files{
		"../Shared/Tool.cs":                    "public class Tool { }",
		"../Shared/Old.cs":                     "public class Old : MonoBehaviour { }",
		"Packages/own/Data/sizes.json":         "before",
		"Assets/Game.Tests/ToolTests.cs":       "class ToolTests { Tool tool; }",
		"Assets/Game.Tests/SceneTests.cs":      `class SceneTests { void Open() { SceneManager.LoadScene("Level"); } }`,
		"Assets/Game.Tests/SharedDataTests.cs": `class SharedDataTests { string s = "Packages/com.example.shared/Data/sizes.json"; }`,
		"Assets/Game.Tests/OwnDataTests.cs":    `class OwnDataTests { string s = "Packages/com.example.own/Data/sizes.json"; }`,
		"Assets/Game.Tests/FolderTests.cs":     `class FolderTests { string s = "Packages/own/Data/sizes.json"; }`,
	}
	for _, testCase := range []struct {
		file      string
		text      string
		want      string
		wantWhole bool
	}{
		{"../Shared/Tool.cs", "public class Tool { int i; }", "ToolTests", false},
		{"../Shared/Shared.asmdef", `{ "name": "Shared" }`, "ToolTests", false},
		{"../Shared/Old.cs", "", "SceneTests", false},
		{"../Shared/Library.dll", "new", "", true},
		{"../Shared/package.json", "new", "", true},
		{"Packages/own/package.json", "new", "", true},
		{"Packages/own/Data/package.json", "new", "SceneTests", false},
		{"../Shared/Level.unity", "new", "SceneTests", false},
		{"../Shared/Data/sizes.json", "new", "SceneTests SharedDataTests", false},
		{"../Shared/Samples~/Level.unity", "new", "", false},
		{"../Shared2/Level.unity", "new", "", false},
		{"Packages/own/Data/sizes.json", "after", "FolderTests OwnDataTests SceneTests", false},
	} {
		t.Run(testCase.file, func(t *testing.T) {
			selection := selectAfterEditIn(t, project, before, files{testCase.file: testCase.text})
			if got := classesOf(selection); got != testCase.want {
				t.Fatalf("classes = %q, want %q", got, testCase.want)
			}
			if isWhole := selection.WholeSuiteReason != ""; isWhole != testCase.wantWhole {
				t.Fatalf("whole suite reason = %q, want one: %v", selection.WholeSuiteReason, testCase.wantWhole)
			}
		})
	}
}
