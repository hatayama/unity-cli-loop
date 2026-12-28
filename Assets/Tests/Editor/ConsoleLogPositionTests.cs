using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests when a Console position still separates old logs from new ones, against a Console the tests can log to and clear.
    /// </summary>
    public class ConsoleLogPositionTests
    {
        /// <summary>
        /// Verifies the logs before a position stay old when only new ones came
        /// </summary>
        [Test]
        public void IsStillIn_AfterMoreLogs_IsTrue()
        {
            FakeConsole console = new("a", "b");
            ConsoleLogPosition position = console.GetEnd();

            console.Log("b");

            Assert.That(console.StillHas(position), Is.True);
            Assert.That(position.EntryCount, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies a position stays valid when nothing was logged since
        /// </summary>
        [Test]
        public void IsStillIn_WithoutNewLogs_IsTrue()
        {
            FakeConsole console = new("a");
            ConsoleLogPosition position = console.GetEnd();

            Assert.That(console.StillHas(position), Is.True);
        }

        /// <summary>
        /// Verifies every log is new behind the position of an empty Console
        /// </summary>
        [Test]
        public void IsStillIn_FromAnEmptyConsole_IsTrue()
        {
            FakeConsole console = new();
            ConsoleLogPosition position = console.GetEnd();

            console.Log("a");

            Assert.That(console.StillHas(position), Is.True);
            Assert.That(position.EntryCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies a cleared Console is noticed however many logs came since
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void IsStillIn_AfterAClear_IsFalse(int newLogs)
        {
            FakeConsole console = new("a", "b");
            ConsoleLogPosition position = console.GetEnd();

            console.Clear();
            for (int i = 0; i < newLogs; i++)
            {
                console.Log("new");
            }

            Assert.That(console.StillHas(position), Is.False);
        }

        /// <summary>
        /// Verifies a clear is noticed when the same logs came again within the same second, so that only their number tells
        /// </summary>
        [Test]
        public void IsStillIn_AfterAClearAndTheSameLogsAtOnce_IsFalse()
        {
            FakeConsole console = new("a", "b");
            ConsoleLogPosition position = console.GetEnd();

            console.Clear();
            console.Log("a");
            console.Log("b");

            Assert.That(console.StillHas(position), Is.False);
        }

        /// <summary>
        /// Verifies a clear is noticed when Unity reported none of the same logs that came again, so that only their time tells
        /// </summary>
        [Test]
        public void IsStillIn_AfterAClearAndTheSameLogsUnreported_IsFalse()
        {
            FakeConsole console = new("a", "b");
            ConsoleLogPosition position = console.GetEnd();

            console.Clear();
            console.PassASecond();
            console.LogUnreported("a");
            console.LogUnreported("b");

            Assert.That(console.StillHas(position), Is.False);
        }

        /// <summary>
        /// Verifies logs that Unity does not report are new logs and not a sign of a clear
        /// </summary>
        [Test]
        public void IsStillIn_AfterUnreportedLogs_IsTrue()
        {
            FakeConsole console = new("a");
            ConsoleLogPosition position = console.GetEnd();

            console.LogUnreported("b");
            console.Log("c");

            Assert.That(console.StillHas(position), Is.True);
        }

        /// <summary>
        /// Verifies a removed older entry is noticed, because it moves new logs to places in front of the position
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(5)]
        public void IsStillIn_AfterAnOlderEntryWent_IsFalse(int newLogs)
        {
            FakeConsole console = new("a", "compile error", "same");
            ConsoleLogPosition position = console.GetEnd();

            console.Remove(1);
            for (int i = 0; i < newLogs; i++)
            {
                console.Log("same");
            }

            Assert.That(console.StillHas(position), Is.False);
        }

        /// <summary>
        /// Verifies a position of an earlier Editor run is noticed, also when that Console was empty or held more logs
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void IsStillIn_AfterAnEditorRestart_IsFalse(int earlierLogs)
        {
            FakeConsole console = new();
            for (int i = 0; i < earlierLogs; i++)
            {
                console.Log("a");
            }

            ConsoleLogPosition position = console.GetEnd();

            console.RestartEditor();
            console.Log("a");

            Assert.That(console.StillHas(position), Is.False);
        }

        /// <summary>
        /// Verifies a position is given up when fewer logs were reported than before it, which happens only in another
        /// Editor run, although the end looks the same
        /// </summary>
        [Test]
        public void IsStillIn_WithFewerReportedLogsThanBefore_IsFalse()
        {
            ConsoleLogPosition position = ConsoleLogPosition.AtEndOf(1, 2, _ => "the same end");

            Assert.That(position.IsStillIn(3, 1, _ => "the same end"), Is.False);
        }

        /// <summary>
        /// Verifies a position of an empty Console is given up when what came after it was cleared, so that the loss is told
        /// </summary>
        [Test]
        public void IsStillIn_FromAnEmptyConsoleClearedLater_IsFalse()
        {
            FakeConsole console = new();
            ConsoleLogPosition position = console.GetEnd();

            console.Log("lost");
            console.Clear();
            console.Log("a");

            Assert.That(console.StillHas(position), Is.False);
        }

        /// <summary>
        /// Verifies a position read back from its text separates the same logs as before
        /// </summary>
        [Test]
        public void TryParse_WithTheTextOfAPosition_GivesTheSamePosition()
        {
            FakeConsole console = new("a", "b");
            string text = console.GetEnd().ToString();

            bool isPosition = ConsoleLogPosition.TryParse(text, out ConsoleLogPosition position);
            console.Log("c");

            Assert.That(isPosition, Is.True);
            Assert.That(position.EntryCount, Is.EqualTo(2));
            Assert.That(position.ToString(), Is.EqualTo(text));
            Assert.That(console.StillHas(position), Is.True);
            console.Clear();
            Assert.That(console.StillHas(position), Is.False);
        }

        /// <summary>
        /// Verifies text that no answer gave is not read as a position
        /// </summary>
        [TestCase(null)]
        [TestCase("")]
        [TestCase("5")]
        [TestCase("latest")]
        [TestCase("1-2")]
        [TestCase("1-2-abc")]
        [TestCase("1-2-ghij")]
        [TestCase("1-2-abcd-5")]
        [TestCase("-1-2-abcd")]
        [TestCase(" 1-2-abcd")]
        [TestCase("1-2-abcd\n")]
        [TestCase("99999999999-2-abcd")]
        public void TryParse_WithOtherText_IsFalse(string text)
        {
            Assert.That(ConsoleLogPosition.TryParse(text, out ConsoleLogPosition _), Is.False);
        }

        /// <summary>
        /// A Console with a clock that stands still unless a test moves it.
        /// </summary>
        private sealed class FakeConsole
        {
            private readonly List<string> _entries = new();
            private int _reportedLogCount;
            private int _second;
            private int _editorRun;

            public FakeConsole(params string[] logs)
            {
                foreach (string log in logs)
                {
                    Log(log);
                }
            }

            public void Log(string text)
            {
                _reportedLogCount++;
                LogUnreported(text);
            }

            public void LogUnreported(string text)
            {
                _entries.Add($"[{_second}] {text}");
            }

            public void Clear()
            {
                _entries.Clear();
            }

            public void Remove(int index)
            {
                _entries.RemoveAt(index);
            }

            public void PassASecond()
            {
                _second++;
            }

            public void RestartEditor()
            {
                Clear();
                _reportedLogCount = 0;
                _editorRun++;
            }

            public ConsoleLogPosition GetEnd()
            {
                return ConsoleLogPosition.AtEndOf(_entries.Count, _reportedLogCount, IdentifyEnd);
            }

            public bool StillHas(ConsoleLogPosition position)
            {
                return position.IsStillIn(_entries.Count, _reportedLogCount, IdentifyEnd);
            }

            private string IdentifyEnd(int entryCount)
            {
                return _editorRun + (entryCount == 0 ? "" : _entries[entryCount - 1]);
            }
        }
    }
}
