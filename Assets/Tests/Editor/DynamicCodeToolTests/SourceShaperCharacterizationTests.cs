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
        /// Verifies CRLF input to a multi-line top-level statement is emitted with LF only,
        /// so the shaped body is identical across Windows and macOS clients.
        /// </summary>
        [Test]
        public void Analyze_WhenMultiLineStatementUsesCrlf_ShouldEmitLfOnlyBody()
        {
            string source = "int total = 1 +\r\n    2;\r\nreturn total;";

            SourceShapeResult result = SourceShaper.Analyze(source);

            string body = result.TopLevelBodyBuilder.ToString();
            Assert.That(body, Does.Not.Contain("\r"));
            Assert.That(body, Does.Contain("int total = 1 +\n    2;"));
        }

        /// <summary>
        /// Verifies CR-only line breaks are counted when padding the body to original line numbers,
        /// so diagnostics keep pointing at the right source line for CR-only input.
        /// </summary>
        [Test]
        public void Analyze_WhenCrOnlyBlankLinePrecedesStatement_ShouldPadToOriginalLine()
        {
            string source = "\r\rreturn 1;";

            SourceShapeResult result = SourceShaper.Analyze(source);

            string body = result.TopLevelBodyBuilder.ToString();
            Assert.That(body, Does.Not.Contain("\r"));
            Assert.That(body, Does.StartWith("\n\nreturn 1;"));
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
            // why: Analyze keeps the newline that followed the using directive in TopLevelBodyBuilder
            Assert.That(result.TopLevelBodyBuilder.ToString().TrimEnd(), Is.EqualTo("\nreturn Encoding.UTF8;"));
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
            Assert.That(wrapped, Does.Contain("            return 1;"));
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
            Assert.That(wrapped, Does.Contain("            var x = 1;"));
            Assert.That(wrapped, Does.Contain("            return null;"));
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
            Assert.That(wrapped, Does.Contain("            return null;"));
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
            Assert.That(wrapped, Does.Contain("            return new Object();"));
        }
    }
}
