using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Tests.Editor.LineTimingFixtures;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Runs every shape of code while it is measured.
    /// </summary>
    public sealed class LineTimingCodeShapeTests
    {
        private static IEnumerable<string> ShapeNames()
        {
            return typeof(CodeShapes)
                .GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => method.IsAssembly && method.ReturnType == typeof(string) && method.GetParameters().Length == 0)
                .Select(method => method.Name);
        }

        /// <summary>
        /// Verifies measured code does the same as before, and does it again when the measurement is over.
        /// </summary>
        [TestCaseSource(nameof(ShapeNames))]
        public void Start_ForEachShapeOfCode_KeepsWhatItDoes(string shapeName)
        {
            MethodInfo shape = typeof(CodeShapes).GetMethod(shapeName, BindingFlags.Static | BindingFlags.NonPublic);
            string expected = (string)shape.Invoke(null, null);

            LineTimingStart start = LineTimingSession.Start("CodeShapes." + shapeName);
            Assert.That(start.Refusal, Is.Null);
            using LineTimingSession session = start.Session;
            string measured = (string)shape.Invoke(null, null);
            LineTimingReport report = session.Stop();

            Assert.That(measured, Is.EqualTo(expected));
            Assert.That(report.Calls, Is.EqualTo(1));
            Assert.That(report.Lines, Is.Not.Empty);
            Assert.That(report.Note, Is.Null);
            Assert.That(shape.Invoke(null, null), Is.EqualTo(expected));
        }
    }
}
