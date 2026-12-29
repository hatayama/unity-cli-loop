package affectedtests

import (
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
		types:            wordSet("MarkedAttribute InAttribute Base Argument Inner Outer Parameter Log R T H G Y name Constraint"),
		extensionMethods: wordSet("Method Next"),
	}
	declared := readSourceFile(`
using System;
using Static = Q.R;
using static S.T;
namespace N.M {
	using U.V;
	[Marked(typeof(InAttribute))]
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
		"qualified":       {declared.uses.qualified, "Outer.Inner Q.R S.T G.H ::.G"},
		"accessed":        {declared.uses.accessed, "Method Next"},
		"quoted":          {declared.uses.quoted, "X.Y"},
		"marks":           {declared.uses.marks, "MarkedAttribute"},
		"aliases":         {declared.uses.aliases, "Static"},
		"plain bases":     {declared.bases.plain, "Argument Outer"},
		"qualified bases": {declared.bases.qualified, "B.Base"},
	} {
		if got, want := sortedNames(sets.got), sortedNames(wordSet(sets.want)); got != want {
			t.Errorf("%s names = %q, want %q", title, got, want)
		}
	}
	if want := []string{"Base", "Outer"}; !slices.Equal(declared.baseNames, want) {
		t.Errorf("base names = %v, want %v", declared.baseNames, want)
	}
	// The empty namespace holds the types declared outside any other one, and a using directive inside a namespace can
	// name one relative to it.
	if got := sortedNames(declared.uses.namespaces); got != " N N.M N.M.U.V N.U.V System U.V" {
		t.Errorf("visible namespaces = %q", got)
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

// Verifies that the bases of a type are told apart from those of the types inside it.
func TestReadSourceFileKeepsTheOwnBasesApart(t *testing.T) {
	for _, source := range []string{
		"[Mark(new[] { 1 })] class A<T> : Game.Base<T>, IOther where T : Limit { class B : Inner { } }",
		"record A([field: Mark] int i) : Game.Base(new[] { i }, where: 1), IOther { class B : Inner { } }",
	} {
		declared := readSourceFile(source, interest{}).types[0]
		if got := strings.Join(declared.ownBaseNames, " "); got != "Base IOther" {
			t.Errorf("own bases = %q in %s", got, source)
		}
		if got := strings.Join(declared.baseNames, " "); got != "Base IOther Inner" {
			t.Errorf("all bases = %q in %s", got, source)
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
	void NotOne() { Call(this); Call(this, 1); Call(this.x); Call(this as B); Call(this is B); }
}`).types[0]
	want := []string{"First", "Second", "Third", "Fourth", "Fifth"}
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
