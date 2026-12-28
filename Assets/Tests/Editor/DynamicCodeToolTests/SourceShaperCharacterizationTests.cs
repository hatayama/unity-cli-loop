using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Characterization tests that lock current outputs of the source shaper and the source preparer.
    /// </summary>
    [TestFixture]
    public class SourceShaperCharacterizationTests
    {
        /// <summary>
        /// Pins Analyze classification for a plain top-level return script.
        /// </summary>
        [Test]
        public void Analyze_WhenTopLevelReturn_ShouldMarkTopLevelStatementsOnly()
        {
            SourceShapeResult result = SourceShaper.Analyze("return 1;");

            Assert.That(result.HasTopLevelStatements, Is.True);
            Assert.That(result.HasTypeDeclaration, Is.False);
            Assert.That(result.HasNamespaceDeclaration, Is.False);
            Assert.That(result.UsingDirectives, Is.Empty);
            Assert.That(result.TopLevelBodyBuilder.ToString().TrimEnd(), Is.EqualTo("return 1;"));
        }

        /// <summary>
        /// Verifies the body keeps the line breaks of the snippet, whichever kind it uses: they can be part of
        /// a string, and every kind counts as one line for the compiler.
        /// </summary>
        [TestCase("int total = 1 +\r\n    2;\r\n\r\nreturn total;")]
        [TestCase("\r\rreturn 1;")]
        [TestCase("int total = 1;\n\r\nreturn total;")]
        public void Analyze_WithAnyLineBreaks_KeepsThem(string source)
        {
            SourceShapeResult result = SourceShaper.Analyze(source);

            Assert.That(result.TopLevelBodyBuilder.ToString(), Is.EqualTo(source));
        }

        /// <summary>
        /// Pins using-directive extraction and remaining body content.
        /// </summary>
        [Test]
        public void Analyze_WhenUsingDirectiveThenReturn_ShouldExtractUsingAndBody()
        {
            SourceShapeResult result = SourceShaper.Analyze(
                "using System.Text;\nreturn Encoding.UTF8;");

            Assert.That(result.HasTopLevelStatements, Is.True);
            Assert.That(result.UsingDirectives, Has.Count.EqualTo(1));
            Assert.That(result.UsingDirectives[0], Is.EqualTo("using System.Text;"));
            // The directive leaves blanks behind, so that the statement keeps its line and column.
            Assert.That(
                result.TopLevelBodyBuilder.ToString(),
                Is.EqualTo(new string(' ', "using System.Text;".Length) + "\nreturn Encoding.UTF8;"));
        }

        /// <summary>
        /// Pins type-only sources as raw declarations without top-level statements.
        /// </summary>
        [Test]
        public void Analyze_WhenTypeDeclarationOnly_ShouldMarkTypeDeclaration()
        {
            SourceShapeResult result = SourceShaper.Analyze("public class Example { }");

            Assert.That(result.HasTypeDeclaration, Is.True);
            Assert.That(result.HasTopLevelStatements, Is.False);
            Assert.That(result.HasNamespaceDeclaration, Is.False);
        }

        /// <summary>
        /// Pins namespace block sources as namespace declarations; nested types stay unmarked.
        /// </summary>
        [Test]
        public void Analyze_WhenNamespaceDeclarationOnly_ShouldMarkNamespaceDeclaration()
        {
            SourceShapeResult result = SourceShaper.Analyze("namespace Demo { public class Example { } }");

            Assert.That(result.HasNamespaceDeclaration, Is.True);
            // why: nested types inside a skipped namespace block are not separately flagged
            Assert.That(result.HasTypeDeclaration, Is.False);
            Assert.That(result.HasTopLevelStatements, Is.False);
        }

        /// <summary>
        /// Pins Prepare passthrough for raw type declarations.
        /// </summary>
        [Test]
        public void Prepare_WhenTypeDeclarationOnly_ShouldReturnOriginalSource()
        {
            string source = "public class Example { }";

            string wrapped = DynamicCodeSourcePreparer.PrepareWithoutLiteralHoisting(
                source,
                DynamicCodeConstants.DEFAULT_NAMESPACE,
                DynamicCodeConstants.DEFAULT_CLASS_NAME).PreparedSource;

            Assert.That(wrapped, Is.EqualTo(source));
        }

        /// <summary>
        /// Pins Prepare wrapping a script that already returns a value.
        /// </summary>
        [Test]
        public void Prepare_WhenTopLevelReturn_ShouldWrapWithUserBodyIntact()
        {
            string wrapped = DynamicCodeSourcePreparer.PrepareWithoutLiteralHoisting(
                "return 1;",
                DynamicCodeConstants.DEFAULT_NAMESPACE,
                DynamicCodeConstants.DEFAULT_CLASS_NAME).PreparedSource;

            Assert.That(wrapped, Is.Not.Null);
            Assert.That(wrapped, Does.Contain("namespace " + DynamicCodeConstants.DEFAULT_NAMESPACE));
            Assert.That(wrapped, Does.Contain("public class " + DynamicCodeConstants.DEFAULT_CLASS_NAME));
            Assert.That(wrapped, Does.Contain(WrapperTemplate.UserCodeStartMarker));
            Assert.That(wrapped, Does.Contain("\nreturn 1;"));
            Assert.That(wrapped, Does.Contain(WrapperTemplate.UserCodeEndMarker));
            Assert.That(wrapped, Does.Not.Contain("return null;"));
        }

        /// <summary>
        /// Pins Prepare injecting a trailing return null for scripts without an explicit return.
        /// </summary>
        [Test]
        public void Prepare_WhenNoReturn_ShouldAppendReturnNull()
        {
            string wrapped = DynamicCodeSourcePreparer.PrepareWithoutLiteralHoisting(
                "var x = 1;",
                DynamicCodeConstants.DEFAULT_NAMESPACE,
                DynamicCodeConstants.DEFAULT_CLASS_NAME).PreparedSource;

            Assert.That(wrapped, Is.Not.Null);
            Assert.That(wrapped, Does.Contain("\nvar x = 1;"));
            Assert.That(wrapped, Does.Contain("\nreturn null;"));
        }

        /// <summary>
        /// Pins Prepare wrapping an empty script as a null-returning method body.
        /// </summary>
        [Test]
        public void Prepare_WhenEmptySource_ShouldWrapReturnNullOnly()
        {
            string wrapped = DynamicCodeSourcePreparer.PrepareWithoutLiteralHoisting(
                "",
                DynamicCodeConstants.DEFAULT_NAMESPACE,
                DynamicCodeConstants.DEFAULT_CLASS_NAME).PreparedSource;

            Assert.That(wrapped, Is.Not.Null);
            Assert.That(wrapped, Does.Contain("\nreturn null;"));
        }

        /// <summary>
        /// Pins using-alias detection flowing into Prepare alias tracking.
        /// </summary>
        [Test]
        public void Prepare_WhenUsingAlias_ShouldPreserveAliasDirectiveInWrapper()
        {
            string wrapped = DynamicCodeSourcePreparer.PrepareWithoutLiteralHoisting(
                "using Object = System.Object;\nreturn new Object();",
                DynamicCodeConstants.DEFAULT_NAMESPACE,
                DynamicCodeConstants.DEFAULT_CLASS_NAME).PreparedSource;

            Assert.That(wrapped, Is.Not.Null);
            Assert.That(wrapped, Does.Contain("using Object = System.Object;"));
            Assert.That(wrapped, Does.Contain("\nreturn new Object();"));
        }
    }
}
