using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Verifies how the source shaper tells using directives, which move to the top of the file, from using
    /// declarations and using statements, which stay in the method body.
    /// </summary>
    public sealed class SourceShaperUsingFormTests
    {
        /// <summary>
        /// Verifies a using declaration stays in the body unchanged, whatever shape its type has and whatever
        /// comments or line breaks separate its tokens.
        /// </summary>
        [TestCase("using System.IO.Stream s = Open();")]
        [TestCase("using Stream s = Open();")]
        [TestCase("using var s = Open();")]
        [TestCase("using global::System.IO.Stream s = Open();")]
        [TestCase("using List<int>.Enumerator e = list.GetEnumerator();")]
        [TestCase("using Dictionary<string, List<int>>.Enumerator e = map.GetEnumerator();")]
        [TestCase("using List<(int a, int b)>.Enumerator e = list.GetEnumerator();")]
        [TestCase("using Stream? s = Open();")]
        [TestCase("using Stream @event = Open();")]
        [TestCase("using @event.Source s = Open();")]
        [TestCase("using Stream a = Open(), b = Open();")]
        [TestCase("using Stream s=Open();")]
        [TestCase("using/* = */System . IO /* ; */ . Stream/* a */s /* b */ = Open();")]
        [TestCase("using // = ;\nSystem.IO.Stream\n// note\ns\n= Open();")]
        [TestCase("using List< /* > */ int>.Enumerator e = list.GetEnumerator();")]
        public void Analyze_WithAUsingDeclaration_KeepsItInTheBody(string declaration)
        {
            SourceShapeResult result = SourceShaper.Analyze(declaration);

            Assert.That(result.UsingDirectives, Is.Empty);
            Assert.That(result.AliasedNames, Is.Empty);
            Assert.That(result.TopLevelBodyBuilder.ToString(), Is.EqualTo(declaration));
        }

        /// <summary>
        /// Verifies an unfinished or malformed declaration with var stays in the body, so its compile error names the
        /// line of the snippet.
        /// </summary>
        [TestCase("using var = Open();")]
        [TestCase("using var (a, b) = Open();")]
        [TestCase("using var")]
        [TestCase("using /* note */ var\n;")]
        public void Analyze_WithABrokenVarDeclaration_KeepsItInTheBody(string declaration)
        {
            SourceShapeResult result = SourceShaper.Analyze(declaration);

            Assert.That(result.UsingDirectives, Is.Empty);
            Assert.That(result.AliasedNames, Is.Empty);
            Assert.That(result.TopLevelBodyBuilder.ToString(), Is.EqualTo(declaration));
        }

        /// <summary>
        /// Verifies a using statement stays in the body unchanged.
        /// </summary>
        [TestCase("using (Stream s = Open()) { }")]
        [TestCase("using(Open()) { }")]
        [TestCase("using /* note */ (Open()) { }")]
        public void Analyze_WithAUsingStatement_KeepsItInTheBody(string statement)
        {
            SourceShapeResult result = SourceShaper.Analyze(statement);

            Assert.That(result.UsingDirectives, Is.Empty);
            Assert.That(result.TopLevelBodyBuilder.ToString(), Is.EqualTo(statement));
        }

        /// <summary>
        /// Verifies every form of a using directive leaves the body, and only an alias records its name.
        /// </summary>
        [TestCase("using System.IO;", null)]
        [TestCase("using global::System.IO;", null)]
        [TestCase("using /* a b = */ System . IO // note\n;", null)]
        [TestCase("global using System.IO;", null)]
        [TestCase("using static System.Math;", null)]
        [TestCase("using static Helper;", null)]
        [TestCase("global using static Helper;", null)]
        [TestCase("using Map = System.Collections.Generic.Dictionary<string, int>;", "Map")]
        [TestCase("using @Object = System.Object;", "Object")]
        [TestCase("global using Random = UnityEngine.Random;", "Random")]
        [TestCase("using Pair = System.ValueTuple<int, int>;", "Pair")]
        [TestCase("using Object // note\n= System.Object;", "Object")]
        [TestCase("using unsafe Pointer = int*;", "Pointer")]
        public void Analyze_WithAUsingDirective_MovesItOutOfTheBody(string directive, string aliasName)
        {
            string[] expectedAliases = aliasName == null ? System.Array.Empty<string>() : new[] { aliasName };

            SourceShapeResult result = SourceShaper.Analyze(directive);

            Assert.That(result.UsingDirectives, Is.EqualTo(new[] { directive }));
            Assert.That(result.AliasedNames, Is.EqualTo(expectedAliases));
            Assert.That(result.HasTopLevelStatements, Is.False);
        }

        /// <summary>
        /// Verifies declarations keep their order and their original lines between statements and directives,
        /// so the objects are disposed when the snippet ends and compile errors name the lines of the snippet.
        /// </summary>
        [Test]
        public void Analyze_WithDeclarationsAmongDirectivesAndStatements_KeepsOrderAndLines()
        {
            SourceShapeResult result = SourceShaper.Analyze(
                "using System.IO;\n"
                + "using Object = System.Object;\n"
                + "int x = 1;\n"
                + "using Stream a = Open(x);\n"
                + "using System.Text;\n"
                + "using Stream b = Open(x);\n"
                + "return x;");

            Assert.That(
                result.UsingDirectives,
                Is.EqualTo(new[] { "using System.IO;", "using Object = System.Object;", "using System.Text;" }));
            Assert.That(result.AliasedNames, Is.EqualTo(new[] { "Object" }));
            Assert.That(
                result.TopLevelBodyBuilder.ToString(),
                Is.EqualTo(
                    new string(' ', "using System.IO;".Length) + "\n"
                    + new string(' ', "using Object = System.Object;".Length) + "\n"
                    + "int x = 1;\nusing Stream a = Open(x);\n"
                    + new string(' ', "using System.Text;".Length) + "\n"
                    + "using Stream b = Open(x);\nreturn x;"));
        }
    }
}
