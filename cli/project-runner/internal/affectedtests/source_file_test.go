package affectedtests

import (
	"fmt"
	"slices"
	"strings"
	"testing"
)

func typeNames(file sourceFile) string {
	names := []string{}
	for _, declared := range file.types {
		names = append(names, declared.fullName())
	}
	return strings.Join(names, " ")
}

func readTypes(source string) sourceFile {
	return readSourceFile(source, interest{})
}

// Verifies that a file yields its outermost types under the names reflection gives them.
func TestReadSourceFileFindsTheOutermostTypes(t *testing.T) {
	cases := []struct {
		name   string
		source string
		want   string
	}{
		{"every kind", "class A {} struct B {} interface C {} enum D { X } record E(int F); record struct G { } delegate void H(int i);", "A B C D E G H"},
		{"modifiers and attributes", "[J] public static partial class A {} [K(typeof(L))] internal readonly ref struct B {}", "A B"},
		{"namespace", "namespace N.M { class A {} } class B {}", "N.M.A B"},
		{"namespace of the whole file", "using X; namespace N.M; class A {} class B {}", "N.M.A N.M.B"},
		{"namespace in a namespace", "namespace N { namespace M { class A {} } class B {} }", "N.M.A N.B"},
		{"nested types stay inside", "class A { class B { enum C { } } struct D { } } class E { }", "A E"},
		{"constraints name no type", "class A<T> where T : class where U : struct { } class B<T> : C<T> where T : class, new() { }", "A B"},
		{"delegate that returns a reference", "delegate ref readonly (int, int) A(int i); delegate ref int B(); class C { }", "A B C"},
		{"generic delegate", "delegate T A<T, U>(U u) where T : class; delegate (int, int) B(int i); delegate List<int> C(); class D { }", "A B C D"},
		{"assembly attributes", "[assembly: InternalsVisibleTo(\"X\")] [module: Y] class A { }", "A"},
		{"one body for two conditional headers", "#if A\nclass B : C {\n#else\nclass B {\n#endif\n int i; } class D { }", "B D"},
		{"conditional block inside a body", "class A { void F() {\n#if B\n if (c) {\n#else\n {\n#endif\n } } } class D { }", "A D"},
		{"conditions without a space", "class A { void F() {\n#if(B)\n if (c) {\n#elif!C\n {\n#endif\n } } } class D { }", "A D"},
		{"conditional lines without their beginning", "#endif\n#else\nclass A { }", "A"},
		{"a condition in the name of a namespace", "namespace N\n#if A\n.M\n#endif\n{ class B { } } class C { }", "N.M.B C"},
		{"conditional types", "#if A\nclass B { }\n#elif C\nclass D { }\n#else\nclass E { }\n#endif\nclass F { }", "B D E F"},
		{"braces and colons in the header of a record", "record A([field: B] int i) : C(new[] { i }), D; record E(int[] i = default) { } class F { }", "A E F"},
		{"words that are no keywords there", "class A { void record(int record) { } int @class; } class B { }", "A B"},
		{"braces that are text", `class A { string s = $"{a}" + $"b{{" + "{" + '{' + $@"{c}{{"; } class B { }`, "A B"},
		{"a namespace for each branch", "#if A\nnamespace N.M {\n#elif B\nnamespace O {\n#else\nnamespace P {\n#endif\nclass C { } namespace Q { class D { } } } class E { }", "N.M.C O.C P.C N.M.Q.D O.Q.D P.Q.D E"},
		{"a namespace of the whole file for each branch", "#if A\nnamespace N;\n#else\nnamespace M;\n#endif\nclass B { }", "N.B M.B"},
		{"a namespace in one branch", "#if A\nnamespace N {\n#endif\nclass B { }\n#if A\n}\n#endif\nclass C { }", "N.B B C"},
		{"a namespace in one branch and types in later ones", "#if A\nnamespace N {\n#endif\n#if A\nclass B { }\n#else\nclass C { }\n#endif\nclass D { }\n#if A\n}\n#endif", "N.B C N.D D"},
		{"a namespace under two conditions", "#if A\n#if B\nnamespace N {\n#endif\n#endif\n#if B\nclass C { }\n#endif", "N.C C"},
		{"a branch that ends a namespace", "namespace N {\n#if A\n}\nnamespace M {\n#endif\nclass B { } }", "M.B N.B"},
		{"a branch with two namespaces", "#if A\nnamespace N {\n#else\nnamespace M { }\nnamespace O {\n#endif\nclass B { } }", "N.B O.B"},
		{"two blocks with the same condition", "#if A\n#endif\n#if A\n#else\nclass B { }\n#endif", "B"},
		{"a symbol defined between two blocks with the same condition", "#if A\n#else\n#define A\n#if A\nclass B { }\n#endif\n#endif", "B"},
		{"a symbol removed between two blocks with the same condition", "#if A\n#undef A\n#if A\n#else\nclass B { }\n#endif\n#endif", "B"},
		{"a namespace in one branch around another block", "#if A\nnamespace N {\n#if B\n#endif\n#else\nnamespace M {\n#endif\nclass C { } }", "N.C M.C"},
		{"a type that ends another conditional block", "#if A\nclass B {\n#else\nclass B : C {\n#endif\n}\n#if A\nnamespace N {\n#else\nnamespace M {\n#endif\nclass D { } }", "B N.D M.D"},
		{"unfinished type", "class A { void F() {", "A"},
		{"no code", "// nothing", ""},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			if got := typeNames(readTypes(testCase.source)); got != testCase.want {
				t.Fatalf("types = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies which wanted names a type uses, and how the code writes them.
func TestReadSourceFileCollectsTheNamesATypeUses(t *testing.T) {
	wanted := interest{
		types:            wordSet("MarkedAttribute MarkerAttribute Holder InAttribute Base Argument Inner Outer Parameter Log R T H G Y name Constraint"),
		extensionMethods: wordSet("Method Next"),
	}
	declared := readSourceFile(`
using System;
using Static = Q.R;
using static S.T;
namespace N.M {
	using U.V;
	[Marked(typeof(InAttribute)), Q.Holder.Marker]
	class A<P> : B.Base<Argument>, Outer where P : class where P : Constraint {
		Outer.Inner field;
		void F(Parameter p) { p.Method().Next().Create(); global::G.H.Create(); Log("X.Y"); Log("X.Y, Assembly"); Log("not a name"); }
	}
}`, wanted).types[0]
	for title, sets := range map[string]struct {
		got  map[string]bool
		want string
	}{
		"plain":           {declared.uses.plain, "MarkedAttribute InAttribute Outer Parameter Log Constraint"},
		"qualified":       {declared.uses.qualified, "Outer.Inner Q.R S.T G.H ::.G Q.Holder Holder.MarkerAttribute"},
		"accessed":        {declared.uses.accessed, "Method Next"},
		"quoted":          {declared.uses.quoted, "X.Y"},
		"marks":           {declared.uses.marks, "MarkedAttribute MarkerAttribute Holder"},
		"aliases":         {declared.uses.aliases, "Static"},
		"plain bases":     {declared.bases.plain, "Argument Outer"},
		"qualified bases": {declared.bases.qualified, "B.Base"},
	} {
		if got, want := sortedNames(sets.got), sortedNames(wordSet(sets.want)); got != want {
			t.Errorf("%s names = %q, want %q", title, got, want)
		}
	}
	if want := []declaredBase{{"A", "B.Base"}, {"A", "Outer"}}; !slices.Equal(declared.declaredBases, want) {
		t.Errorf("bases = %v, want %v", declared.declaredBases, want)
	}
	// The empty namespace holds the types declared outside any other one, and a using directive inside a namespace can
	// name one relative to it.
	if got := sortedNames(declared.uses.namespaces); got != " N N.M N.M.U.V N.U.V System U.V" {
		t.Errorf("visible namespaces = %q", got)
	}
}

// Verifies that only the names in attribute lists count as attributes, also one inside another type.
func TestReadSourceFileFindsAttributes(t *testing.T) {
	wanted := interest{types: wordSet("A BAttribute C D E")}
	for source, want := range map[string]string{
		"[A] class T { }":                                                                       "A",
		"[A, B(1, C.One)] class T { }":                                                          "A BAttribute",
		"[A] [B] class T { }":                                                                   "A BAttribute",
		"class T { [field: A] int i; [return: B] int F() { } }":                                 "A BAttribute",
		"class T { [C.Mark] int i; [C.Mark(1)] int j; }":                                        "C",
		"class T { void F([A] int i, [B] int j) { } }":                                          "A BAttribute",
		"class T<[A] U> { }":                                                                    "A",
		"enum T { One, [A] Two }":                                                               "A",
		"class T {\n#if X\n[A]\n#endif\nint i; }":                                               "A",
		"class T { void F() { Run(1, C.Make(2), D(3)); } }":                                     "",
		"[C.X.Mark] class T { }":                                                                "C",
		"class T { void F([A] [B] int i) { } }":                                                 "A BAttribute",
		"class T { int i = all[0][C.Size]; }":                                                   "",
		"class T { int i = all[C.Size](1) + all![C.Size](1) + all[0][C.Size](1); }":             "",
		"class T { int[] all = [C.Size]; object o = new[] { [C.One], [C.Two] }; }":              "",
		"class T { int i = all switch { [C.One] when true => 1, [C.Two] => 2 }; }":              "",
		"class T { Func<int> f = [A] () => 1; object F() { return [B] static (int i) => i; } }": "A BAttribute",
		"class T { object o = i > 0 ? [A] () => 1 : (Func<int>)[B] () => 2; }":                  "A BAttribute",
		"class T { [A] ~T() { } [B] (int, int) F() { } }":                                       "A BAttribute",
		"class T { [A] @is i; [B] @is F() { } }":                                                "A BAttribute",
		"class T { object o = new Map { [C.One] = 1, [D.Two(1, E.Three)] = 2 }; }":              "",
		"class T { int i = all[C.Make(1)] + Find()[D(2)] + all?[E(3)]; }":                       "",
		"class T { int[] all = new int[C.Size(1)]; string s = i > 0 ? D(1) : E(2); }":           "",
	} {
		if got := sortedNames(readSourceFile(source, wanted).types[0].uses.marks); got != want {
			t.Errorf("attributes = %q, want %q in %s", got, want, source)
		}
	}
}

func sortedNames(set map[string]bool) string {
	names := []string{}
	for name := range set {
		names = append(names, name)
	}
	slices.Sort(names)
	return strings.Join(names, " ")
}

// Verifies that code which does not compile, as in an earlier version, is read to its end.
func TestReadSourceFileTakesBrokenCode(t *testing.T) {
	const code = "using static ((A)); using static = B; using static { A, B }; using static ) { A, B }; using static A { A, B }; " +
		"using static > { A, B }; [.A, ::B] class T : .B, C { void F(this .C c) { [.D] (1, 2) = is (3); foreach ((4)) { } switch { (5) => 6 } } } class U { }"
	wanted := interest{types: wordSet("A B C D"), extensionMethods: wordSet("Deconstruct Add")}
	for cut := range code {
		readSourceFile(code[:cut], wanted)
		readSourceFile(code[cut:], wanted)
	}
	if got := typeNames(readSourceFile(code, wanted)); got != "T U" {
		t.Fatalf("types = %s", got)
	}
}

// Verifies that each base is known with the type that has it, also inside another type and after a broken list.
func TestReadSourceFileKnowsTheOwnersOfBases(t *testing.T) {
	want := []declaredBase{{"A", "Game.Base"}, {"A", "IOther"}, {"B", "Inner"}}
	for _, source := range []string{
		"[Mark(new[] { 1 })] class A<T> : Game.Base<T>, IOther where T : Limit { class B : Inner { } }",
		"record A([field: Mark] int i) : Game.Base(new[] { i }, where: 1), IOther { record class @B : Inner { } }",
		"class A : Game.Base, IOther< { class B : .Inner { } }",
	} {
		if got := readSourceFile(source, interest{}).types[0].declaredBases; !slices.Equal(got, want) {
			t.Errorf("bases = %v, want %v in %s", got, want, source)
		}
	}
}

// Verifies that only the bases themselves count as bases: neither what a type passes to one, nor what follows a colon
// after a variable named record.
func TestReadSourceFileKeepsOtherCodeOutOfTheBases(t *testing.T) {
	wanted := interest{types: wordSet("B C D E F G")}
	for _, source := range []string{
		"class A(int i) : B<C>(new D(i), i > 0 ? E.One : E.Two) { }",
		"class A : B<C> { object Make(object record) => record is D ? null : new E(); }",
		"class A : B<C> { void Run(object o) { switch (o) { case { Id: 1 } record when record.Any: new D(); new E(); break; } } }",
		"class A : B<C> { object[] all = { record is D ? null : new E(), record switch { D => 1 } }; }",
		"class A : B<C> { void Run(object o) { switch (o) { case D record when record.Any: new E(); break; } } }",
		"class A : B<C> { object o = from record in D.All group record by record.Key into g select true ? null : new E(); }",
	} {
		declared := readSourceFile(source, wanted).types[0]
		if got := sortedNames(declared.bases.plain); got != "B C" {
			t.Errorf("names in the bases = %q in %s", got, source)
		}
		if got := sortedNames(declared.uses.plain); got != "D E" {
			t.Errorf("names in the rest = %q in %s", got, source)
		}
	}
	for _, source := range []string{
		"record A : B { }",
		"class A { record X : B { } }",
		"class A { int i; [E] record X : B { } }",
		"class A { int F() { } public sealed record X(int I) : B { } }",
		"class A { void F() { } record X : B { } }",
		"class A {\n#if X\n record X : B { }\n#endif\n }",
		"class A { readonly record struct X : B { } }",
	} {
		if got := sortedNames(readSourceFile(source, wanted).types[0].bases.plain); got != "B" {
			t.Errorf("names in the bases = %q in %s", got, source)
		}
	}
}

// Verifies that what a type passes to a base stays together, brackets included, outside the bases.
func TestSplitBaseListsKeepsBracketsTogether(t *testing.T) {
	rest, baseLists := splitBaseLists(scanTokens("record A(int i) : B(i), C { }"))
	if got := joinedText(rest); got != "record A ( int i ) ( i ) { }" {
		t.Errorf("rest = %q", got)
	}
	if got := joinedText(baseLists); got != ": B , C" {
		t.Errorf("base lists = %q", got)
	}
}

func joinedText(tokens []token) string {
	texts := []string{}
	for _, next := range tokens {
		texts = append(texts, next.text)
	}
	return strings.Join(texts, " ")
}

// Verifies that blocks whose conditions and braces do not match each other are read in a short time.
func TestReadSourceFileReadsManyConditionalNamespaces(t *testing.T) {
	source := strings.Builder{}
	for index := range 40 {
		fmt.Fprintf(&source, "#if A%d\nnamespace N%d {\n#endif\n#if B%d\n}\n#endif\n", index, index, index)
	}
	source.WriteString("class Last { }")
	if got := typeNames(readTypes(source.String())); !strings.Contains(got, "Last") {
		t.Fatalf("types = %q", got)
	}
}

// Verifies which extension methods code calls without naming them.
func TestReadSourceFileFindsImplicitCalls(t *testing.T) {
	wanted := interest{extensionMethods: wordSet("Add GetAwaiter GetEnumerator GetAsyncEnumerator Deconstruct Select SelectMany Cast Where Join GroupJoin OrderBy OrderByDescending ThenBy ThenByDescending GroupBy")}
	for source, want := range map[string]string{
		"await operation;":                          "GetAsyncEnumerator GetAwaiter",
		"foreach (int i in range) { }":              "GetEnumerator",
		"var (x, y) = point;":                       "Deconstruct",
		"(int x, int y) = point;":                   "Deconstruct",
		"foreach (var (x, y) in points) { }":        "Deconstruct GetEnumerator",
		"foreach (int i in Find((1, 2))) { }":       "GetEnumerator",
		"if ((x) == y) { Run((a, b) => a); }":       "",
		"var x = point; int @await = @foreach;":     "",
		"o = from x in a from int y in b select x;": "Cast Select SelectMany",
		"o = from x in a where x join y in b on x equals y orderby x descending group x by y;": "Cast GroupBy GroupJoin Join OrderBy OrderByDescending SelectMany ThenBy ThenByDescending Where",
		"o = from x in a let y = x;":                                          "Cast Select SelectMany",
		"(int, int) F(int i = 1) { return i; } ":                              "",
		"await foreach (int i in range) { }":                                  "GetAsyncEnumerator GetAwaiter GetEnumerator",
		"foreach ((int x, int y) in points) { }":                              "Deconstruct GetEnumerator",
		"b = point is (1, 2);":                                                "Deconstruct",
		"b = point is not Game.Point(1, _);":                                  "Deconstruct",
		"switch (o) { case (1, 2): break; }":                                  "Deconstruct",
		"i = point switch { (1, 2) => 1 };":                                   "Deconstruct",
		"i = point switch { null => 0, (1, 2) => 1 };":                        "Deconstruct",
		"i = point switch { null => Run(1, 2), Point(1, 2) => 1 };":           "Deconstruct",
		"i = point switch { 1 => Run(1, 2), 2 => b ? c : (3) };":              "",
		"b = o is { Start: (1, 2) };":                                         "Deconstruct",
		"b = o is Game.Line { Sum: 3, Start: (1, 2) };":                       "Deconstruct",
		"b = all is [(1, 2), ..];":                                            "Deconstruct",
		"b = o is Game.Box<int, Set<int>>.Part<int>(1, 2);":                   "Deconstruct",
		"b = o is Game.Box<(int?, global::Game.Part<int*[]>)>(1, 2);":         "Deconstruct",
		"b = o is 1 or (2, 3);":                                               "Deconstruct",
		"b = o is var (x, y);":                                                "Deconstruct",
		"i = o switch { null => 0, var (x, y) => 1 };":                        "Deconstruct",
		"b = all is [0, .. (1, 2)];":                                          "Deconstruct",
		"b = all is [0, .. { Length: (1, 2) }];":                              "Deconstruct",
		"b = o is Line { Sum: 3 } line && Run(line, (1, 2));":                 "",
		"b = all is [1, (2, 3)];":                                             "Deconstruct",
		"b = o is not null and (2, 3);":                                       "Deconstruct",
		"switch (x, (y, z)) { default: break; }":                              "",
		"Func<int, bool> @is = Run(a => (a, 1), b < c, d > (3)); b = @is(1);": "",
		"o = new List<int> { 1, 2 };":                                         "Add",
		"o = new Game.Map<int, Set<int>>(3) { { 1, null } };":                 "Add",
		"Map map = new() { { 1, 2 } };":                                       "Add",
		"o = new List<bool> { a == b };":                                      "Add",
		"o = new Box { Items = { 1, 2 } };":                                   "Add",
		"o = new Map { [1] = { 1, 2 } };":                                     "Add",
		"o = new List<int[]> { [1, 2], [3] };":                                "Add",
		"o = new List<Func<int, int>> { a => a };":                            "Add",
		"o = new Box { Size = 3 }; o = new Map { [1] = 2 }; o = new Box { };": "",
		"o = new[] { 1, 2 }; o = new int[] { 1, 2 }; o = new { a, b };":       "",
		"Run(new Box(), () => { Run(1); }); if (new Box().Any) { Run(1); }":   "",
		"b = o is Point && Check(1, 2);":                                      "",
		"b = o is not < 1 && x > (1);":                                        "",
		"b = o is not < 1; Run(x => (x, 1));":                                 "",
		"o = new List<\n#if A\nint\n#else\nlong\n#endif\n> { 1, 2 };":         "Add",
		"switch (o) { case 1: Run(1, 2); break; }":                            "",
		"i = all switch { [(1, 2)] => 1 };":                                   "Deconstruct",
		"o = $\"select{o}await\";":                                            "",
	} {
		declared := readSourceFile("class A { void F() { "+source+" } }", wanted).types[0]
		if got := sortedNames(declared.uses.accessed); got != want {
			t.Errorf("implicit calls = %q, want %q in %s", got, want, source)
		}
	}
}

// Verifies that names in a type header, such as those of its attributes, count for that type alone.
func TestReadSourceFileKeepsTheNamesOfEachTypeApart(t *testing.T) {
	wanted := interest{types: wordSet("InA B InC D")}
	file := readSourceFile("[InA] class A { B b; } [InC] class C { D d; }", wanted)
	if got := sortedNames(file.types[0].uses.plain); got != "B InA" {
		t.Errorf("names of A = %q", got)
	}
	if got := sortedNames(file.types[1].uses.plain); got != "D InC" {
		t.Errorf("names of C = %q", got)
	}
}

// Verifies that the declaration of an extension method is told from a call that passes this.
func TestReadSourceFileFindsExtensionMethods(t *testing.T) {
	declared := readTypes(`static class A {
	static void First(this B b) { }
	static T Second<T, U>(this IList<T> list, U u) { }
	static void Third([NotNull] this B b) { }
	static void Fourth(this ref int i) { }
	static void Fifth(this (int, int) pair) { }
	static void Sixth(ref this B b) { }
	static void Seventh<T>([NotNull] in this T t) { }
	static void Eighth(scoped ref readonly this B b) { }
	void NotOne() { Call(this); Call(this, 1); Call(this.x); Call(this as B); Call(this is B); }
}`).types[0]
	want := []string{"First", "Second", "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth"}
	if !slices.Equal(declared.extensionMethods, want) {
		t.Fatalf("extension methods = %v, want %v", declared.extensionMethods, want)
	}
}

// Verifies that a type counts as changed for its own code and its using directives, not for its neighbours.
func TestReadSourceFileDigestsEachTypeOnItsOwn(t *testing.T) {
	before := readTypes("using X; class A { int i = 1; } class B { int i = 1; }")
	after := readTypes("using X; class A { int i = 2; } /* note */ class B { int i = 1; }")
	if before.types[0].digest == after.types[0].digest {
		t.Error("A changed, and its digest did not")
	}
	if before.types[1].digest != after.types[1].digest {
		t.Error("B did not change, and its digest did")
	}
	if imported := readTypes("using Y; class A { int i = 1; }"); imported.types[0].digest == before.types[0].digest {
		t.Error("another using directive can bind the names of A to other types")
	}
	if marked := readTypes("using X; [assembly: Y] class A { int i = 1; }"); marked.types[0].digest != before.types[0].digest {
		t.Error("an attribute of the assembly is no code of A")
	}
}

// Verifies that a type counts as changed when a preprocessor line outside it decides otherwise whether it, or a using
// directive, is compiled, and not for the lines around its neighbours.
func TestReadSourceFileDigestsTheConditionsOfAType(t *testing.T) {
	for _, testCase := range []struct {
		name   string
		before string
		after  string
		want   string
	}{
		{"a symbol of the file", "#define X\nclass A { }\nclass B { }", "class A { }\nclass B { }", "A B"},
		{"a removed symbol", "class A { }", "#undef X\nclass A { }", "A"},
		{"a condition around a symbol", "#if X\n#define Y\n#endif\nclass A { }", "#if Z\n#define Y\n#endif\nclass A { }", "A"},
		{"a condition around some types", "#if X\nclass A { }\nclass B { }\n#endif\nclass C { }", "#if Y\nclass A { }\nclass B { }\n#endif\nclass C { }", "A B"},
		{"a condition around a namespace", "#if X\nnamespace N { class A { } }\n#endif", "#if Y\nnamespace N { class A { } }\n#endif", "N.A"},
		{"a condition moved over types", "class A { }\nclass B { }\n#if X\nclass C { }\n#endif", "#if X\nclass A { }\nclass B { }\nclass C { }\n#endif", "A B"},
		{"another branch", "#if X\nclass A { }\nclass B { }\n#endif", "#if X\nclass A { }\n#else\nclass B { }\n#endif", "B"},
		{"a condition around a using directive", "#if X\nusing N;\n#endif\nclass A { }", "#if Y\nusing N;\n#endif\nclass A { }", "A"},
		{"a condition that a type closes", "#if X\nclass A { \n#endif\n }\nclass B { }", "#if Y\nclass A { \n#endif\n }\nclass B { }", "A"},
		{"a conditional neighbour", "#if X\nclass A { }\n#endif\nclass B { }", "class B { }", "A"},
		{"a using directive of an inner namespace", "namespace N { class A { } namespace M { using X; class B { } } }", "namespace N { class A { } namespace M { using Y; class B { } } }", "N.M.B"},
		{"a condition around the beginning of a namespace", "#if X\nnamespace N {\n#else\nnamespace M {\n#endif\nclass A { } }", "#if Y\nnamespace N {\n#else\nnamespace M {\n#endif\nclass A { } }", "N.A M.A"},
		{"a using directive moved to another namespace", "namespace N { using X; class A { } } namespace M { class B { } } class C { }", "namespace N { class A { } } namespace M { using X; class B { } } class C { }", "N.A M.B"},
		{"an alias of an assembly", "class A { }", "extern alias X; class A { }", "A"},
		{"a line for the compiler only", "#pragma warning disable\nclass A { }", "class A { }", ""},
	} {
		t.Run(testCase.name, func(t *testing.T) {
			after := map[string]uint64{}
			for _, declared := range readTypes(testCase.after).types {
				after[declared.fullName()] = declared.digest
			}
			changed := []string{}
			for _, declared := range readTypes(testCase.before).types {
				if after[declared.fullName()] != declared.digest {
					changed = append(changed, declared.fullName())
				}
			}
			if got := strings.Join(changed, " "); got != testCase.want {
				t.Fatalf("changed types = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies what counts as code of the whole assembly.
func TestReadSourceFileSeparatesTheCodeOfTheAssembly(t *testing.T) {
	cases := []struct {
		name     string
		first    string
		second   string
		wantSame bool
	}{
		{"attribute", "[assembly: A(1)] class B { }", "[assembly: A(2)] class B { }", false},
		{"global import", "global using A; class B { }", "global using C; class B { }", false},
		{"condition of an attribute", "#if X\n[assembly: A]\n#endif", "#if Y\n[assembly: A]\n#endif", false},
		{"condition of a global import", "#if X\nglobal using A;\n#endif", "global using A;", false},
		{"friend assembly", `[assembly: InternalsVisibleTo("A")]`, `[assembly: InternalsVisibleTo("A")] [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("C")]`, true},
		{"type", "[assembly: A] class B { }", "[assembly: A] class C { }", true},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			first, second := readTypes(testCase.first), readTypes(testCase.second)
			if same := first.assemblyDigest == second.assemblyDigest; same != testCase.wantSame {
				t.Fatalf("same = %v, want %v", same, testCase.wantSame)
			}
		})
	}
}

// Verifies that a global import counts for the assembly and not only for the types of its file.
func TestReadSourceFileKeepsGlobalImports(t *testing.T) {
	file := readSourceFile("global using A.B; global using static C.D; class E { }", interest{types: wordSet("D")})
	if !file.globalImports.namespaces["A.B"] || !file.assemblyUses.qualified["C.D"] {
		t.Fatalf("assembly names = %+v", file.assemblyUses)
	}
}
