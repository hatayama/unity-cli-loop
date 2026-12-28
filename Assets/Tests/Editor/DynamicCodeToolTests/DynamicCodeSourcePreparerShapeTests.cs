using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Verifies how the source preparer handles snippets without a return, and that the text of the
    /// caller reaches the compiler unchanged and at the position it has in the snippet.
    /// </summary>
    public sealed class DynamicCodeSourcePreparerShapeTests
    {
        /// <summary>
        /// Verifies statements without a return get a trailing return null.
        /// </summary>
        [Test]
        public void Prepare_WithoutAReturn_AppendsReturnNull()
        {
            PreparedDynamicCode prepared = DynamicCodeSourcePreparer.PrepareWithoutLiteralHoisting(
                "int x = 1;",
                DynamicCodeConstants.DEFAULT_NAMESPACE,
                DynamicCodeConstants.DEFAULT_CLASS_NAME);

            Assert.That(prepared.IsScriptMode, Is.True);
            Assert.That(UserSnippetLines(prepared), Is.EqualTo(new[] { "int x = 1;", "return null;" }));
        }

        /// <summary>
        /// Verifies a snippet with only using directives gets a body of just return null.
        /// </summary>
        [Test]
        public void Prepare_WithOnlyUsingDirectives_UsesReturnNullAsTheBody()
        {
            PreparedDynamicCode prepared = Prepare("using System.Text;");

            Assert.That(prepared.IsScriptMode, Is.True);
            Assert.That(UserSnippetLines(prepared), Is.EqualTo(new[] { "return null;" }));
            Assert.That(prepared.PreparedSource, Does.Contain("using System.Text;"));
        }

        /// <summary>
        /// Verifies a string over several lines keeps every character, with its line breaks and its leading and
        /// trailing spaces, wherever it stands in the snippet and with every kind of line break.
        /// </summary>
        [TestCase("return {0};")]
        [TestCase("using System.Text;\n  string s = {0};\n  return s + \"a\" + 5;")]
        [TestCase("if (a) {{\n    b = {0};\n}}\nreturn b;")]
        [TestCase("return T.V;\nstatic class T {{\n    public static string V = {0};\n}}")]
        [TestCase("public class T {{\n    public object Execute() {{ return {0}; }}\n}}")]
        public void Prepare_WithAStringOverSeveralLines_KeepsItsCharacters(string snippetFormat)
        {
            string[] literals =
            {
                "@\"a\n   b  \n\tc \"\"d\"\" ;\n\"",
                "$@\"a\n   b {1 + 1}  \n\tc ;\n\"",
                "$@\"a {F(\"b;c // d\")} \n   \\\"",
                "@$\"a \\\" + 1 + @\"\n   b;c  \""
            };
            foreach (string literal in literals)
            {
                foreach (string lineBreak in new[] { "\n", "\r\n", "\r" })
                {
                    string source = string.Format(snippetFormat, literal).Replace("\n", lineBreak);

                    Assert.That(Prepare(source).PreparedSource, Does.Contain(literal.Replace("\n", lineBreak)), source);
                }
            }
        }

        /// <summary>
        /// Verifies statements and types stay on their line and column, so that the positions the compiler
        /// reports are the positions in the snippet; the text between them is blank.
        /// </summary>
        [Test]
        public void Prepare_WithIndentedParts_KeepsTheirLinesAndColumns()
        {
            PreparedDynamicCode prepared = Prepare(
                "using A;  int a = b;\r\n\t int c = d;   class T { }\n  /* e */ return a;");

            Assert.That(prepared.PreparedSource, Does.Contain(
                WrapperTemplate.UserCodeStartMarker + System.Environment.NewLine
                + "          int a = b;\r\n\t int c = d;              \n          return a;" + System.Environment.NewLine));
            Assert.That(prepared.PreparedSource, Does.Contain(
                WrapperTemplate.UserCodeStartMarker + System.Environment.NewLine
                + "                    \r\n\t              class T { }" + System.Environment.NewLine));
        }

        private static string[] UserSnippetLines(PreparedDynamicCode prepared)
        {
            Assert.That(WrappedDynamicCodeUserSnippetExtractor.TryExtract(prepared.PreparedSource, out string snippet), Is.True);
            return WrappedDynamicCodeUserSnippetExtractor.SplitNormalizedLines(snippet);
        }

        private static PreparedDynamicCode Prepare(string source)
        {
            return DynamicCodeSourcePreparer.Prepare(
                source,
                DynamicCodeConstants.DEFAULT_NAMESPACE,
                DynamicCodeConstants.DEFAULT_CLASS_NAME);
        }
    }
}
