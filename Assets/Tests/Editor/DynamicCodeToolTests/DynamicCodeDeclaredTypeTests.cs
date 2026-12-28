using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Verifies how a snippet that declares types next to its statements is prepared: the types leave the
    /// generated method, everything else stays in it, and both keep the line numbers of the snippet.
    /// </summary>
    public sealed class DynamicCodeDeclaredTypeTests
    {
        /// <summary>
        /// Verifies every kind of type declaration leaves the method, wherever it stands among the statements.
        /// </summary>
        [TestCase("class A { }")]
        [TestCase("class A { };")]
        [TestCase("struct A { public int X; }")]
        [TestCase("interface IA { void Run(); }")]
        [TestCase("enum E { None, One = 1 }")]
        [TestCase("enum E : byte { None }")]
        [TestCase("delegate void D();")]
        [TestCase("delegate (int, (int, int)) D();")]
        [TestCase("delegate (int, int) D<T>(T value) where T : new();")]
        [TestCase("record P(int X, int Y);")]
        [TestCase("record P { public int X; }")]
        [TestCase("record P<T>(T X) where T : class;")]
        [TestCase("record P;")]
        [TestCase("record struct P(int X);")]
        [TestCase("record P(int[] X) : Q(new[] { 1 }) { public int Y; }")]
        [TestCase("public class A { }")]
        [TestCase("internal sealed class A : B<int>, IA { }")]
        [TestCase("public abstract partial class A { }")]
        [TestCase("static class A { public static int Twice(this int x) => x * 2; }")]
        [TestCase("public readonly struct A { }")]
        [TestCase("readonly ref struct A { }")]
        [TestCase("ref partial struct A { }")]
        [TestCase("unsafe struct A { public fixed byte Data[4]; }")]
        [TestCase("sealed record P(int X);")]
        [TestCase("partial record P { }")]
        [TestCase("internal delegate int D(int x);")]
        [TestCase("[System.Serializable] class A { }")]
        [TestCase("[System.Serializable] /* ] */ [B(new[] { 1 })] public class A { }")]
        [TestCase("public /* struct */ class /* { */ A { }")]
        [TestCase("class A<T, U> where T : class where U : struct { class Nested { enum Deep { X } } }")]
        [TestCase("class A { string s = \"} class B {\"; char c = '}'; /* } */ }")]
        public void Prepare_WithATypeDeclaration_MovesItOutOfTheMethod(string declaration)
        {
            string[] sources = { declaration + "\nreturn 1;", "return 1;\n" + declaration };
            foreach (string source in sources)
            {
                List<string[]> regions = UserRegions(Prepare(source));

                Assert.That(regions, Has.Count.EqualTo(2), source);
                Assert.That(NonEmpty(regions[0]), Is.EqualTo(new[] { "return 1;" }), source);
                Assert.That(NonEmpty(regions[1]), Is.EqualTo(new[] { declaration }), source);
            }
        }

        /// <summary>
        /// Verifies statements that contain, or start with, the words of a type declaration stay in the method.
        /// </summary>
        [TestCase("record = record + a;")]
        [TestCase("record.Run();")]
        [TestCase("record(a);")]
        [TestCase("record[a] = b;")]
        [TestCase("record r = null;")]
        [TestCase("partial = partial + a;")]
        [TestCase("partial.Run();")]
        [TestCase("partial record = null;")]
        [TestCase("@class.Run();")]
        [TestCase("ref int x = ref y;")]
        [TestCase("ref readonly int x = ref y;")]
        [TestCase("unsafe { Run(); }")]
        [TestCase("delegate*<int, void> p = null;")]
        [TestCase("static int Twice(int x) => x * x;")]
        [TestCase("static T Make<T>() where T : class { return null; }")]
        [TestCase("[System.Obsolete] void Helper() { }")]
        [TestCase("Run(x => { return x; });")]
        [TestCase("D d = delegate { return a; };")]
        [TestCase("A made = new A { X = a, Y = { b } };")]
        [TestCase("object s = a switch { A => b, _ => c };")]
        [TestCase("string s = $\"class A {{ }} {a}\";")]
        [TestCase("string s = @\"class A { }\";")]
        [TestCase("Run(/* class A { } */ a);")]
        public void Prepare_WithAStatementThatLooksLikeADeclaration_KeepsItInTheMethod(string statement)
        {
            PreparedDynamicCode prepared = Prepare(statement + "\nreturn a;");
            List<string[]> regions = UserRegions(prepared);

            Assert.That(regions, Has.Count.EqualTo(1));
            Assert.That(WithoutSpaces(regions[0]), Is.EqualTo(WithoutSpaces(new[] { statement, "return a;" })));
        }

        /// <summary>
        /// Verifies statements and types keep the line numbers of the snippet when they alternate, share a
        /// line, or use CRLF line breaks.
        /// </summary>
        [TestCase("\n")]
        [TestCase("\r\n")]
        public void Prepare_WithTypesBetweenStatements_KeepsTheLinesOfTheSnippet(string lineBreak)
        {
            string source = string.Join(lineBreak,
                "using System.IO;",
                "A a = null;",
                "class A",
                "{",
                "} struct B { } a = b;",
                "// class Hidden { }",
                "enum E { X }",
                "return a;");

            List<string[]> regions = UserRegions(Prepare(source));

            Assert.That(regions[0], Is.EqualTo(new[] { "", "A a = null;", "", "", "a = b;", "", "", "return a;" }));
            Assert.That(regions[1], Is.EqualTo(new[] { "", "", "class A", "{", "} struct B { }", "", "enum E { X }" }));
        }

        /// <summary>
        /// Verifies preprocessor directives stay balanced around types and around the statements next to them.
        /// </summary>
        [Test]
        public void Prepare_WithDirectivesAroundTypes_KeepsThemInBothParts()
        {
            string source = string.Join("\n",
                "#region Player's types",
                "#if A",
                "class A { }",
                "#else",
                "class A { int x; }",
                "#endif",
                "#endregion",
                "#if B",
                "Run();",
                "#endif",
                "return a;");

            List<string[]> regions = UserRegions(Prepare(source));

            Assert.That(regions[0], Is.EqualTo(new[]
            {
                "#region Player's types", "#if A", "", "#else", "", "#endif", "#endregion",
                "#if B", "Run();", "#endif", "return a;"
            }));
            Assert.That(regions[1], Is.EqualTo(new[]
            {
                "#region Player's types", "#if A", "class A { }", "#else", "class A { int x; }", "#endif", "#endregion",
                "#if B", "", "#endif"
            }));
        }

        /// <summary>
        /// Verifies a using directive keeps the condition around it, whether a type or a statement follows, and
        /// that a condition without a using directive adds nothing to the top of the file.
        /// </summary>
        [TestCase("class A { }\nreturn 1;")]
        [TestCase("return 1;\nclass A { }")]
        [TestCase("return 1;")]
        [TestCase("#if B\nclass A { }\n#endif\nreturn 1;")]
        public void Prepare_WithAUsingDirectiveUnderACondition_KeepsTheCondition(string rest)
        {
            string[] directives = { "#if A", "using X = Missing.One;", "#else", "using X = System.Text.StringBuilder;", "#endif" };

            string prepared = Prepare(string.Join("\n", directives) + "\n" + rest).PreparedSource;

            Assert.That(prepared.Replace("\r\n", "\n"), Does.Contain("\n" + string.Join("\n", directives) + "\n"));
            Assert.That(FileTop(Prepare("#if A\nclass A { }\n#endif\nreturn 1;")), Does.Not.Contain("#if"));
        }

        /// <summary>
        /// Verifies a condition that starts before a type and ends inside its header stays a pair in the method.
        /// </summary>
        [Test]
        public void Prepare_WithAConditionEndingInsideAType_KeepsItPairedInTheMethod()
        {
            List<string[]> regions = UserRegions(Prepare(
                "#if X\nclass A\n#else\nclass A : B\n#endif\n{ }\nreturn 1;"));

            Assert.That(NonEmpty(regions[0]), Is.EqualTo(new[] { "#if X", "#else", "#endif", "return 1;" }));
            Assert.That(NonEmpty(regions[1]), Is.EqualTo(new[] { "#if X", "class A", "#else", "class A : B", "#endif", "{ }" }));
        }

        /// <summary>
        /// Verifies a number sign inside an interpolated string is text, so the type after it is still found.
        /// </summary>
        [TestCase("string s = $@\"<color={(ok ? \"#0f0\" : \"#f00\")}>x</color>\";")]
        [TestCase("string s = @$\"<color={(ok ? \"#0f0\" : \"#f00\")}>x</color>\";")]
        [TestCase("string s = $\"\"\"<color=\"#0f0\">{x}</color>\"\"\";")]
        [TestCase("string s = $\"\"\"\n  a \"b\n  # c; class D { }\"\n  \"\"\";")]
        public void Prepare_WithANumberSignInsideAString_StillFindsTheTypeAfterIt(string statement)
        {
            List<string[]> regions = UserRegions(Prepare(statement + "\nclass A { }\nreturn s;"));

            Assert.That(regions, Has.Count.EqualTo(2));
            Assert.That(regions[0], Does.Not.Contain("class A { }"));
            Assert.That(NonEmpty(regions[1]), Is.EqualTo(new[] { "class A { }" }));
        }

        /// <summary>
        /// Verifies a source that only declares types is passed on unchanged, also with an optional semicolon
        /// after a type or with directives around it, which are no statements.
        /// </summary>
        [TestCase("public class A { public object Execute() { return 1; } }")]
        [TestCase("public class A { public object Execute() { return 1; } };")]
        [TestCase("delegate void D();\npublic class A { }")]
        [TestCase("#pragma warning disable 0649\n#region A\npublic class A { }\n#endregion")]
        [TestCase("#pragma warning disable 0649\nnamespace N { public class A { } }")]
        [TestCase("#if !NEVER\nusing System;\nnamespace N { public class A { } }\n#endif")]
        [TestCase("#if NEVER\nusing Missing;\n#endif\npublic class A { }")]
        public void Prepare_WithOnlyTypes_ReturnsTheSourceUnchanged(string source)
        {
            PreparedDynamicCode prepared = Prepare(source);

            Assert.That(prepared.IsScriptMode, Is.False);
            Assert.That(prepared.PreparedSource, Is.EqualTo(source));
        }

        /// <summary>
        /// Verifies a namespace next to statements is still refused.
        /// </summary>
        [TestCase("namespace N { class A { } }\nreturn 1;")]
        [TestCase("class B { }\nreturn 1;\nnamespace N { }")]
        [TestCase("#region Types\nnamespace N { class A { } }\n#endregion\nreturn 1;")]
        public void Prepare_WithANamespaceAndStatements_ReturnsNoSource(string source)
        {
            Assert.That(Prepare(source).PreparedSource, Is.Null);
        }

        /// <summary>
        /// Verifies only literals of statements become parameters, so two snippets that differ in a value
        /// inside a declared type do not share a compiled assembly.
        /// </summary>
        [Test]
        public void Prepare_WithLiteralsInATypeAndInAStatement_HoistsOnlyTheStatement()
        {
            PreparedDynamicCode first = DynamicCodeSourcePreparer.Prepare(
                "class A { public int X = 7; }\nreturn 5;", "TestNs", "TestClass");
            PreparedDynamicCode second = DynamicCodeSourcePreparer.Prepare(
                "class A { public int X = 8; }\nreturn 5;", "TestNs", "TestClass");

            Assert.That(first.HoistedLiteralBindings.Select(binding => binding.Value), Is.EqualTo(new object[] { 5 }));
            Assert.That(first.PreparedSource, Does.Contain("class A { public int X = 7; }"));
            Assert.That(first.PreparedSource, Is.Not.EqualTo(second.PreparedSource));
        }

        /// <summary>
        /// Verifies a snippet with types gets what records need and what keeps Mono from inlining a method that
        /// throws, which would move the reported line, and that a snippet of statements gets neither.
        /// </summary>
        [TestCase("return 1;", false)]
        [TestCase("class A { }\nreturn 1;", true)]
        public void Prepare_WithOrWithoutTypes_AddsCompilerSupportOnlyForTypes(string source, bool expected)
        {
            string prepared = Prepare(source).PreparedSource;

            Assert.That(prepared.Contains("class IsExternalInit"), Is.EqualTo(expected));
            Assert.That(prepared.Contains("[assembly: System.Diagnostics.Debuggable(false, true)]"), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies names inside a declared type are not guessed at before the first compilation, because most
        /// of them are its own members, and a declared type is not mistaken for an unknown one.
        /// </summary>
        [Test]
        public void Resolve_WithADeclaredType_LeavesItsNameAndItsMembersAlone()
        {
            PreparedDynamicCode prepared = Prepare(
                "class StringBuilder { public int Regex() { return 1; } }\nreturn new StringBuilder();");

            PreUsingResult result = PreUsingResolver.Resolve(prepared.PreparedSource, AssemblyTypeIndex.Instance);

            Assert.That(result.AddedNamespaces, Is.Empty);
        }

        /// <summary>
        /// Verifies a fully qualified name inside a declared type gets the assembly that holds it.
        /// </summary>
        [Test]
        public void Resolve_WithAQualifiedNameInADeclaredType_AddsItsAssembly()
        {
            PreparedDynamicCode prepared = Prepare(
                "class A { System.Text.RegularExpressions.Regex r; }\nreturn null;");

            PreUsingResult result = PreUsingResolver.Resolve(prepared.PreparedSource, AssemblyTypeIndex.Instance);

            Assert.That(result.AddedAssemblyReferences, Is.Not.Empty);
        }

        private static PreparedDynamicCode Prepare(string source)
        {
            return DynamicCodeSourcePreparer.PrepareWithoutLiteralHoisting(source, "TestNs", "TestClass");
        }

        // The parts of the generated file that the compiler attributes to the snippet; index 0 of each part is
        // line 1 of the snippet.
        private static List<string[]> UserRegions(PreparedDynamicCode prepared)
        {
            Assert.That(prepared.PreparedSource, Is.Not.Null);
            string[] parts = prepared.PreparedSource.Replace("\r\n", "\n").Split(new[] { "#line 1 \"user-snippet.cs\"\n" }, System.StringSplitOptions.None);
            List<string[]> regions = new();
            foreach (string part in parts.Skip(1))
            {
                string region = part.Substring(0, part.IndexOf("\n#line default", System.StringComparison.Ordinal));
                regions.Add(region.Split('\n').Select(line => line.Trim()).ToArray());
            }

            return regions;
        }

        private static string FileTop(PreparedDynamicCode prepared)
        {
            return prepared.PreparedSource.Substring(0, prepared.PreparedSource.IndexOf("namespace TestNs", System.StringComparison.Ordinal));
        }

        private static string[] NonEmpty(string[] lines)
        {
            return lines.Where(line => line.Length > 0).ToArray();
        }

        private static string WithoutSpaces(string[] lines)
        {
            return string.Concat(lines).Replace(" ", string.Empty);
        }
    }
}
