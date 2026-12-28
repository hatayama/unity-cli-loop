using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies what the profile tool refuses, what a stop returns without a measurement, and how measured lines are shown.
    /// </summary>
    public class ProfileUseCaseTests
    {
        private SessionProfileAnswerStore _answers;

        [SetUp]
        public void SetUp()
        {
            _answers = new SessionProfileAnswerStore();
            _answers.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            _answers.Clear();
        }

        /// <summary>
        /// Verifies options that do not fit together are refused by name, before anything is measured.
        /// </summary>
        [TestCaseSource(nameof(Refusals))]
        public async Task ExecuteAsync_RefusesOptionsThatDoNotFit(ProfileSchema parameters, string named)
        {
            ProfileResponse response = await ExecuteAsync(parameters);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain(named));
        }

        private static IEnumerable<TestCaseData> Refusals()
        {
            yield return new TestCaseData(new ProfileSchema { Lines = "A.B", Compare = true }, "--compare")
                .SetName("LinesWithCompare");
            yield return new TestCaseData(new ProfileSchema { Lines = "A.B", Allocations = true }, "--allocations")
                .SetName("LinesWithAllocations");
            yield return new TestCaseData(new ProfileSchema { Lines = "A.B", SlowFrameMs = 20f }, "--slow-frame-ms")
                .SetName("LinesWithSlowFrameMs");
            yield return new TestCaseData(new ProfileSchema { SlowFrameMs = 0f }, "--slow-frame-ms must be greater than 0")
                .SetName("SlowFrameMsZero");
            yield return new TestCaseData(
                new ProfileSchema { Action = ProfileAction.stop, Compare = true }, "belong to the start")
                .SetName("StopWithCompare");
        }

        /// <summary>
        /// Verifies a measurement outside Play Mode is refused as the other Play Mode commands do.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_OutsidePlayMode_Refuses()
        {
            ProfileResponse response = await ExecuteAsync(new ProfileSchema());

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Is.EqualTo(PlayModeToolPreflightService.PlayModeNotActiveMessage));
        }

        /// <summary>
        /// Verifies a stop returns the answer of a measurement that ended by itself once, and after that says that there is
        /// nothing to stop.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StopReturnsAWaitingAnswerOnce()
        {
            _answers.Save(new ProfileResponse
            {
                Message = "ended by itself",
                SlowFrames = new List<SlowFrameEntry> { new SlowFrameEntry { Cause = "Spiker.Update()", Frames = 2 } }
            });

            ProfileResponse first = await ExecuteAsync(new ProfileSchema { Action = ProfileAction.stop });
            ProfileResponse second = await ExecuteAsync(new ProfileSchema { Action = ProfileAction.stop });

            Assert.That(first.Message, Is.EqualTo("ended by itself"));
            Assert.That(first.SlowFrames.Single().Cause, Is.EqualTo("Spiker.Update()"));
            Assert.That(second.Success, Is.False);
            Assert.That(second.Message, Does.Contain("No measurement is running"));
        }

        /// <summary>
        /// Verifies measured lines are shown with their place and share, at most eight, and the message has the calls, the
        /// time, what happened and the report's note.
        /// </summary>
        [Test]
        public void LineAnswer_ShowsTheSlowestLines()
        {
            LineTime[] lines = Enumerable.Range(1, 10)
                .Select(index => Line(20 + index, index == 1 ? 910.0 : 10.0))
                .ToArray();

            ProfileResponse answer = LineAnswer.Write(Report(1364, 1234.56, lines, "A note."), 5.0, new[] { "It was paused." });

            Assert.That(answer.Message, Is.EqualTo(
                "Spiker.Update() ran 1364 times in 5.0 s of Play Mode and took 1234.6 ms. It was paused. A note."));
            Assert.That(answer.Lines.Count, Is.EqualTo(8));
            Assert.That(answer.Lines[0].At, Is.EqualTo("Assets/Spiker.cs:21"));
            Assert.That(answer.Lines[0].Share, Is.EqualTo(91.0));
            Assert.That(answer.SlowFrames, Is.Null);
        }

        /// <summary>
        /// Verifies a method that never ran is a failure and not an empty list.
        /// </summary>
        [Test]
        public void LineAnswer_WhenTheMethodDidNotRun_Fails()
        {
            ProfileResponse answer = LineAnswer.Write(Report(0, 0.0, new LineTime[0], null), 5.0, new string[0]);

            Assert.That(answer.Success, Is.False);
            Assert.That(answer.Message, Does.StartWith("Spiker.Update() did not run in 5.0 s of Play Mode"));
        }

        private async Task<ProfileResponse> ExecuteAsync(ProfileSchema parameters)
        {
            ProfileSessionHost host = new ProfileSessionHost(new UnusedEditor(), _answers);
            try
            {
                return await new ProfileUseCase(host, _answers).ExecuteAsync(parameters, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                Assert.Fail("Unity counts a canceled test as passed.");
                throw;
            }
        }

        // The line timing creates its reports itself, so their constructors are not visible here.
        private static LineTimingReport Report(long calls, double totalMs, IReadOnlyList<LineTime> lines, string note)
        {
            return Create<LineTimingReport>("Spiker.Update()", calls, totalMs, lines, note);
        }

        private static LineTime Line(int line, double milliseconds)
        {
            return Create<LineTime>("Assets/Spiker.cs", line, "Work();", "Spiker.Update()", milliseconds, 5L);
        }

        private static T Create<T>(params object[] arguments)
        {
            ConstructorInfo constructor =
                typeof(T).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
            return (T)constructor.Invoke(arguments);
        }

        private sealed class UnusedEditor : IProfileEditor
        {
            public double Seconds => throw new InvalidOperationException("Nothing may be measured.");

            public bool IsPaused => throw new InvalidOperationException("Nothing may be measured.");

            public IDisposable KeepAwake() => throw new InvalidOperationException("Nothing may be measured.");

            public IReadOnlyDictionary<string, int> ReadPausePointHits() =>
                throw new InvalidOperationException("Nothing may be measured.");
        }
    }
}
