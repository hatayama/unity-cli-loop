using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that every measurement ends, gives back what it holds, and leaves its answer once, with a simulated Editor.
    /// </summary>
    public class ProfileSessionHostTests
    {
        private FakeEditor _editor;
        private FakeAnswerStore _answers;
        private FakeRecording _recording;
        private ProfileSessionHost _host;

        [SetUp]
        public void SetUp()
        {
            _editor = new FakeEditor();
            _answers = new FakeAnswerStore();
            _recording = new FakeRecording();
            _host = new ProfileSessionHost(_editor, _answers);
        }

        /// <summary>
        /// Verifies a stopped measurement answers with its length after the last frames arrived, and holds nothing afterwards.
        /// </summary>
        [Test]
        public void End_AnswersOnceTheRecordingIsSettled()
        {
            _host.Start(() => _recording);
            _editor.Seconds += 5.0;
            _recording.UpdatesUntilSettled = 2;

            _host.End(ProfileEndReason.StopCommand);
            _host.OnEditorUpdate();
            Assert.That(_host.IsBusy, Is.True);
            _host.OnEditorUpdate();

            Assert.That(_host.IsBusy, Is.False);
            Assert.That(_answers.Take().Message, Is.EqualTo("5"));
            AssertNothingHeld();
        }

        /// <summary>
        /// Verifies a measurement that was cut short still answers but is not kept for a later comparison, and any other is.
        /// </summary>
        [TestCase(nameof(ProfileEndReason.Interrupted), false)]
        [TestCase(nameof(ProfileEndReason.StopCommand), true)]
        [TestCase(nameof(ProfileEndReason.PlayModeExit), true)]
        public void End_KeepsOnlyAWholeMeasurementForAComparison(string reason, bool isKept)
        {
            _host.Start(() => _recording);

            _host.End((ProfileEndReason)Enum.Parse(typeof(ProfileEndReason), reason));
            _host.OnEditorUpdate();

            Assert.That(_answers.Take(), Is.Not.Null);
            Assert.That(_recording.IsKeptForComparison, Is.EqualTo(isKept));
        }

        /// <summary>
        /// Verifies a measurement nobody stops ends after 60 seconds and says so, and not before.
        /// </summary>
        [Test]
        public void OnEditorUpdate_AfterTheTimeLimit_EndsTheMeasurement()
        {
            _host.Start(() => _recording);
            _editor.Seconds += 59.9;
            _host.OnEditorUpdate();
            Assert.That(_recording.IsEnded, Is.False);

            _editor.Seconds += 0.1;
            _host.OnEditorUpdate();

            Assert.That(_answers.Take().Message, Does.Contain("ended by itself after 60 s"));
            AssertNothingHeld();
        }

        /// <summary>
        /// Verifies a measurement that has taken all the memory it may ends, says so, and still answers.
        /// </summary>
        [Test]
        public void OnEditorUpdate_WhenTheRecordingIsFull_EndsTheMeasurement()
        {
            _host.Start(() => _recording);
            _host.OnEditorUpdate();
            Assert.That(_recording.IsEnded, Is.False);

            _recording.IsFull = true;
            _host.OnEditorUpdate();

            Assert.That(_answers.Take().Message, Does.Contain("too much memory"));
            AssertNothingHeld();
        }

        /// <summary>
        /// Verifies the end of Play Mode ends the measurement and is named in the answer.
        /// </summary>
        [Test]
        public void OnPlayModeExit_EndsTheMeasurement()
        {
            _host.Start(() => _recording);

            _host.OnPlayModeExit();
            _host.OnEditorUpdate();

            Assert.That(_answers.Take().Message, Does.Contain("Play Mode ended"));
            AssertNothingHeld();
        }

        /// <summary>
        /// Verifies the answer is written before the scripts are reloaded, without waiting for frames that cannot come any more.
        /// </summary>
        [Test]
        public void OnDomainEnd_WritesTheAnswerAtOnce()
        {
            _recording.UpdatesUntilSettled = 100;
            _host.Start(() => _recording);

            _host.OnDomainEnd(ProfileEndReason.ScriptReload);

            Assert.That(_host.IsBusy, Is.False);
            Assert.That(_answers.Take().Message, Does.Contain("compiled and reloaded"));
            AssertNothingHeld();
        }

        /// <summary>
        /// Verifies a pause and a hit pause point are named, also when both are over at the end, and hits from before are not.
        /// </summary>
        [Test]
        public void Answer_NamesAPauseAndAHitPausePoint()
        {
            _editor.Hits["old"] = 3;
            _host.Start(() => _recording);
            _editor.IsPaused = true;
            _host.OnEditorUpdate();
            _editor.IsPaused = false;
            _editor.Hits["new"] = 1;

            _host.End(ProfileEndReason.StopCommand);
            _host.OnEditorUpdate();

            string message = _answers.Take().Message;
            Assert.That(message, Does.Contain("Play Mode was paused"));
            Assert.That(message, Does.Contain("'new'").And.Not.Contain("'old'"));
        }

        /// <summary>
        /// Verifies the settings are given back when starting, ending or evaluating fails, and the next measurement can start.
        /// </summary>
        [TestCase("start")]
        [TestCase("end")]
        [TestCase("answer")]
        public void Failure_GivesEverythingBack(string failingStep)
        {
            _recording.FailingStep = failingStep;

            Assert.That(
                () =>
                {
                    _host.Start(() => failingStep == "start" ? throw new InvalidOperationException() : _recording);
                    _host.End(ProfileEndReason.StopCommand);
                    _host.OnEditorUpdate();
                },
                Throws.InvalidOperationException);

            Assert.That(_host.IsBusy, Is.False);
            Assert.That(_editor.AwakeHandles, Is.Zero);
            Assert.That(_recording.IsDisposed, Is.EqualTo(failingStep != "start"));
        }

        /// <summary>
        /// Verifies a new measurement discards an answer nobody took, so a later stop cannot return the wrong one.
        /// </summary>
        [Test]
        public void Start_DiscardsAnAnswerNobodyTook()
        {
            _answers.Save(new ProfileResponse { Message = "old" });

            _host.Start(() => _recording);

            Assert.That(_answers.Take(), Is.Null);
        }

        private void AssertNothingHeld()
        {
            Assert.That(_recording.IsDisposed, Is.True);
            Assert.That(_editor.AwakeHandles, Is.Zero);
        }

        private sealed class FakeEditor : IProfileEditor
        {
            public double Seconds { get; set; } = 100.0;

            public bool IsPaused { get; set; }

            internal Dictionary<string, int> Hits { get; } = new Dictionary<string, int>();

            internal int AwakeHandles { get; private set; }

            public IDisposable KeepAwake()
            {
                AwakeHandles++;
                return new Handle(() => AwakeHandles--);
            }

            public IReadOnlyDictionary<string, int> ReadPausePointHits() => new Dictionary<string, int>(Hits);
        }

        private sealed class Handle : IDisposable
        {
            private Action _release;

            internal Handle(Action release)
            {
                _release = release;
            }

            public void Dispose()
            {
                _release?.Invoke();
                _release = null;
            }
        }

        private sealed class FakeRecording : IProfileRecording
        {
            public bool IsFull { get; set; }

            internal string FailingStep { get; set; }

            internal int UpdatesUntilSettled { get; set; } = 1;

            internal bool IsEnded { get; private set; }

            internal bool IsDisposed { get; private set; }

            internal bool? IsKeptForComparison { get; private set; }

            public void End()
            {
                FailAt("end");
                IsEnded = true;
            }

            public bool IsSettled() => --UpdatesUntilSettled <= 0;

            public ProfileResponse WriteAnswer(
                double measuredSeconds, IReadOnlyList<string> notes, bool keepForComparison)
            {
                FailAt("answer");
                IsKeptForComparison = keepForComparison;
                return new ProfileResponse { Message = string.Join(" ", notes.Prepend(measuredSeconds.ToString("0"))) };
            }

            public void Dispose()
            {
                IsDisposed = true;
            }

            private void FailAt(string step)
            {
                if (FailingStep == step)
                {
                    throw new InvalidOperationException(step);
                }
            }
        }

        private sealed class FakeAnswerStore : IProfileAnswerStore
        {
            private ProfileResponse _answer;

            public void Save(ProfileResponse answer) => _answer = answer;

            public ProfileResponse Take()
            {
                ProfileResponse answer = _answer;
                _answer = null;
                return answer;
            }

            public void Clear() => _answer = null;
        }
    }
}
