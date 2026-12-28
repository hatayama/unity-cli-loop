using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Checks how statements of the running code are shown in a file that was edited since.
    /// </summary>
    public sealed class MeasuredSourceFileTests
    {
        private const string Built = "void Update()\n{\n    Move();\n    Find(\n        target);\n}\n";

        /// <summary>
        /// Verifies lines that moved are shown where they are now, with the code that runs.
        /// </summary>
        [Test]
        public void GetCurrentLine_AfterAnEditAbove_FollowsTheLine()
        {
            MeasuredSourceFile file = Open("// new\n" + Built);

            Assert.That(file.GetCurrentLine(3), Is.EqualTo(4));
            Assert.That(file.GetCode(3, 3), Is.EqualTo("Move();"));
            Assert.That(file.HasNewerText(3, 5), Is.False);
        }

        /// <summary>
        /// Verifies a statement over several lines is shown as one line, and a long one is shortened.
        /// </summary>
        [Test]
        public void GetCode_OfALongStatement_FitsInOneLine()
        {
            Assert.That(Open(Built).GetCode(4, 5), Is.EqualTo("Find( target);"));

            string longLine = new string('x', 150);
            string code = new MeasuredSourceFile("Assets/A.cs", longLine, longLine).GetCode(1, 1);
            Assert.That(code, Is.EqualTo(new string('x', 100) + "..."));
        }

        /// <summary>
        /// Verifies each kind of edit inside the measured lines counts as a newer source, but a comment does not.
        /// </summary>
        [TestCase("void Update()\n{\n    Jump();\n    Find(\n        target);\n}\n", true)]
        [TestCase("void Update()\n{\n    Move();\n    Jump();\n    Find(\n        target);\n}\n", true)]
        [TestCase("void Update()\n{\n    Move();\n}\n", true)]
        [TestCase("void Update()\n{\n    Move();\n    // now\n    Find(\n        target);\n}\n", false)]
        [TestCase("void Update()\r\n{\r\n    Move();\r\n    Find(\r\n        target);\r\n}\r\n", false)]
        [TestCase("void Update()\n{\n    Move();\n    Find(\n        target);\n}\n\nvoid Jump()\n{\n}\n", false)]
        public void HasNewerText_AfterAnEdit_LooksAtTheMeasuredLines(string current, bool expected)
        {
            Assert.That(Open(current).HasNewerText(3, 5), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies a file whose old or new text is unknown keeps the line numbers of the running code and counts as newer.
        /// </summary>
        [TestCase(null, "Move();\n", "")]
        [TestCase("Move();\n", null, "Move();")]
        public void GetCurrentLine_WithoutBothTexts_KeepsTheLine(string built, string current, string expectedCode)
        {
            MeasuredSourceFile file = new MeasuredSourceFile("Assets/A.cs", built, current);

            Assert.That(file.GetCurrentLine(1), Is.EqualTo(1));
            Assert.That(file.GetCode(1, 1), Is.EqualTo(expectedCode));
            Assert.That(file.HasNewerText(1, 1), Is.True);
        }

        private static MeasuredSourceFile Open(string current)
        {
            return new MeasuredSourceFile("Assets/A.cs", Built, current);
        }
    }
}
