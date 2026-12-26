using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies Unity Console mode flags map to the public log severity.
    /// </summary>
    [TestFixture]
    public sealed class ConsoleLogModeClassifierTests
    {
        /// <summary>
        /// What: known scripting and assertion mode flags map to their Unity log types.
        /// </summary>
        [TestCase(0x804400, LogType.Log)]
        [TestCase(0x804200, LogType.Warning)]
        [TestCase(0x804100, LogType.Error)]
        [TestCase((1 << 21) | (1 << 19) | (1 << 18), LogType.Assert)]
        [TestCase(1 << 1, LogType.Assert)]
        public void Classify_WhenModeContainsKnownSeverity_ReturnsExpectedLogType(int mode, LogType expected)
        {
            ConsoleLogModeClassifier classifier = new ConsoleLogModeClassifier();

            LogType actual = classifier.Classify(mode);

            Assert.That(actual, Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies entries that Unity itself writes, without a scripting severity flag, keep the severity the Console
        /// window shows for them.
        /// </summary>
        [TestCase(1 << 0, LogType.Error, TestName = "Native error")]
        [TestCase(1 << 4, LogType.Error, TestName = "Fatal error")]
        [TestCase(1 << 6, LogType.Error, TestName = "Asset import error")]
        [TestCase(1 << 11, LogType.Error, TestName = "Script compile error")]
        [TestCase(1 << 17, LogType.Error, TestName = "Script exception")]
        [TestCase(1 << 20, LogType.Error, TestName = "Graph compile error")]
        [TestCase(1 << 7, LogType.Warning, TestName = "Asset import warning")]
        [TestCase(1 << 12, LogType.Warning, TestName = "Script compile warning")]
        [TestCase(1 << 2, LogType.Log, TestName = "Native log")]
        [TestCase(0, LogType.Log, TestName = "No severity flag")]
        public void Classify_WhenUnityWroteTheEntry_ReturnsTheSeverityOfTheConsoleWindow(int severityFlag, LogType expected)
        {
            ConsoleLogModeClassifier classifier = new ConsoleLogModeClassifier();
            // Flags that say nothing about the severity accompany the severity in real entries.
            int mode = severityFlag | (1 << 14) | (1 << 18) | (1 << 22) | (1 << 23);

            LogType actual = classifier.Classify(mode);

            Assert.That(actual, Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies an entry that carries both an error and a warning or log flag is an error, as in the Console window.
        /// </summary>
        [TestCase((1 << 0) | (1 << 9))]
        [TestCase((1 << 0) | (1 << 2))]
        public void Classify_WhenAnErrorFlagIsCombinedWithAWeakerOne_ReturnsError(int mode)
        {
            ConsoleLogModeClassifier classifier = new ConsoleLogModeClassifier();

            LogType actual = classifier.Classify(mode);

            Assert.That(actual, Is.EqualTo(LogType.Error));
        }

        /// <summary>
        /// What: only entries carrying the script compile error flag count as compile errors; a compile warning,
        /// a script error, and a graph compile error do not.
        /// </summary>
        [TestCase(1 << 11, true)]
        [TestCase((1 << 11) | (1 << 8), true)]
        [TestCase(1 << 12, false)]
        [TestCase(1 << 8, false)]
        [TestCase(1 << 20, false)]
        public void IsScriptCompileError_MatchesTheCompileErrorFlagOnly(int mode, bool expected)
        {
            ConsoleLogModeClassifier classifier = new ConsoleLogModeClassifier();

            Assert.That(classifier.IsScriptCompileError(mode), Is.EqualTo(expected));
        }
    }
}
