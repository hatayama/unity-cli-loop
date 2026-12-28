using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Threading.Tasks;

using HarmonyLib;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Tests.Editor.LineTimingFixtures;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Measures real methods of this assembly the way the profile command does.
    /// </summary>
    public sealed class LineTimingSessionTests
    {
        private const string FixturePath = "Assets/Tests/Editor/LineTiming/Fixtures/LineTimingFixture.cs";
        private const double SleptMilliseconds = 20d;

        private LineTimingFixture _fixture;

        [SetUp]
        public void SetUp()
        {
            _fixture = new LineTimingFixture();
        }

        /// <summary>
        /// Verifies the slowest line comes first, with its place in the file, its code, its time and its runs.
        /// </summary>
        [Test]
        public void Stop_AfterASlowLine_ListsItFirst()
        {
            LineTimingReport report = Measure("LineTimingFixture.SleepBetweenTwoSteps", () =>
            {
                _fixture.SleepBetweenTwoSteps();
                _fixture.SleepBetweenTwoSteps();
            });

            LineTime slowest = report.Lines[0];
            Assert.That(slowest.Code, Is.EqualTo("Thread.Sleep(20);"));
            Assert.That(slowest.File, Is.EqualTo(FixturePath));
            Assert.That(slowest.Line, Is.EqualTo(FindLine("Thread.Sleep(20);")));
            Assert.That(slowest.Runs, Is.EqualTo(2));
            Assert.That(slowest.Milliseconds, Is.GreaterThan(2 * SleptMilliseconds * 0.9d));
            Assert.That(report.TotalMilliseconds, Is.GreaterThanOrEqualTo(slowest.Milliseconds).And.LessThan(slowest.Milliseconds * 2d));
            Assert.That(report.Calls, Is.EqualTo(2));
            Assert.That(report.MethodName, Does.EndWith("LineTimingFixture.SleepBetweenTwoSteps()"));
            Assert.That(report.Note, Is.Null);
            Assert.That(_fixture.Steps, Is.EqualTo(4));
        }

        /// <summary>
        /// Verifies a line that runs very often does not look slow only because it is measured very often.
        /// </summary>
        [Test]
        public void Stop_AfterACheapLoop_LeavesOutTheCostOfMeasuring()
        {
            LineTimingReport report = Measure("LineTimingFixture.AddUp", () =>
                Assert.That(_fixture.AddUp(200_000), Is.EqualTo(Enumerable.Range(0, 200_000).Aggregate(0, (sum, i) => unchecked(sum + i)))));

            Assert.That(report.Lines[0].Code, Is.EqualTo("Thread.Sleep(20);"));
            Assert.That(LineOf(report, "sum += i;").Runs, Is.EqualTo(200_000));
        }

        /// <summary>
        /// Verifies the time of a used project method is listed at its own lines, and not again at the line that calls it.
        /// </summary>
        [Test]
        public void Stop_AfterACallOfAProjectMethod_ListsTheLinesOfThatMethod()
        {
            LineTimingReport report = Measure("LineTimingFixture.CallHelper", () => _fixture.CallHelper());

            Assert.That(report.Calls, Is.EqualTo(1));
            Assert.That(report.Lines[0].Code, Is.EqualTo("Thread.Sleep(milliseconds);"));
            Assert.That(LineOf(report, "SleepInHelper(20);").Milliseconds, Is.LessThan(SleptMilliseconds / 2d));
        }

        /// <summary>
        /// Verifies the time of a used method that cannot be measured stays at the line that calls it.
        /// </summary>
        [Test]
        public void Stop_AfterACallOfAMethodThatCannotBeMeasured_KeepsItsTimeAtTheCall()
        {
            int result = 0;
            LineTimingReport report = Measure(
                "LineTimingFixture.CallCatchWithFilter",
                () => result = _fixture.CallCatchWithFilter());

            Assert.That(result, Is.EqualTo(101));
            Assert.That(report.Lines[0].Code, Is.EqualTo("int caught = CatchWithFilter();"));
            Assert.That(report.Lines[0].Milliseconds, Is.GreaterThan(SleptMilliseconds * 0.9d));
            Assert.That(report.Note, Is.Null);
        }

        /// <summary>
        /// Verifies a used method is not counted when something else calls it.
        /// </summary>
        [Test]
        public void Stop_WhenAUsedMethodRunsOnItsOwn_DoesNotCountIt()
        {
            LineTimingReport report = Measure("LineTimingFixture.CallHelper", () => _fixture.SleepInHelper(1));

            Assert.That(report.Calls, Is.Zero);
            Assert.That(report.Lines, Is.Empty);
            Assert.That(report.TotalMilliseconds, Is.Zero);
        }

        /// <summary>
        /// Verifies an exception that leaves a used method keeps the behavior and the counting of the caller right.
        /// </summary>
        [Test]
        public void Stop_AfterAnExceptionLeftACall_GoesOnCounting()
        {
            int result = 0;
            LineTimingReport report = Measure("LineTimingFixture.CatchFromHelper", () => result = _fixture.CatchFromHelper());

            Assert.That(result, Is.EqualTo(101));
            Assert.That(report.Lines[0].Code, Is.EqualTo("Thread.Sleep(20);"));
            Assert.That(LineOf(report, "_steps = 100;").Runs, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies an exception that leaves the measured method itself still reaches its caller, and that later calls count.
        /// </summary>
        [Test]
        public void Stop_AfterAnExceptionLeftTheNamedMethod_CountsTheNextCall()
        {
            LineTimingReport report = Measure("LineTimingFixture.Add", () =>
            {
                Assert.Throws<FormatException>(() => _fixture.Add("no number"));
                _fixture.Add("3");
            });

            Assert.That(report.Calls, Is.EqualTo(2));
            Assert.That(_fixture.Steps, Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies a loop back to the first statement counts as runs of that line, and not as calls of the method.
        /// </summary>
        [Test]
        public void Stop_AfterALoopToTheFirstStatement_CountsOneCall()
        {
            LineTimingReport report = Measure(
                "LineTimingFixture.RepeatFromTheFirstStatement",
                () => _fixture.RepeatFromTheFirstStatement());

            Assert.That(report.Calls, Is.EqualTo(1));
            Assert.That(LineOf(report, "_steps++;").Runs, Is.EqualTo(5));
        }

        /// <summary>
        /// Verifies a method that calls itself is counted once for each call and keeps its result.
        /// </summary>
        [Test]
        public void Stop_AfterRecursion_CountsEachCall()
        {
            int result = 0;
            LineTimingReport report = Measure("LineTimingFixture.CountDown", () => result = _fixture.CountDown(10));

            Assert.That(result, Is.EqualTo(10));
            Assert.That(report.Calls, Is.EqualTo(11));
            Assert.That(LineOf(report, "return CountDown(number - 1) + 1;").Runs, Is.EqualTo(10));
        }

        /// <summary>
        /// Verifies the lines of a lambda are told apart from the line that passes it on.
        /// </summary>
        [Test]
        public void Stop_AfterALambda_ListsItsLines()
        {
            LineTimingReport report = Measure("LineTimingFixture.RunLambda", () => _fixture.RunLambda());

            Assert.That(report.Lines[0].Code, Is.EqualTo("Thread.Sleep(milliseconds);"));
            Assert.That(report.Lines[0].Line, Is.GreaterThan(FindLine("internal void RunLambda()")));
        }

        /// <summary>
        /// Verifies a coroutine is measured in the code it runs, where each time it goes on is a call.
        /// </summary>
        [Test]
        public void Stop_AfterACoroutine_CountsEachTimeItGoesOn()
        {
            LineTimingReport report = Measure("LineTimingFixture.WaitTwice", () =>
            {
                IEnumerator coroutine = _fixture.WaitTwice();
                while (coroutine.MoveNext())
                {
                }
            });

            Assert.That(report.Calls, Is.EqualTo(3));
            Assert.That(report.Lines[0].Code, Is.EqualTo("Thread.Sleep(20);"));
            Assert.That(report.Note, Does.Contain("each time it goes on counts as a call"));
            Assert.That(_fixture.Steps, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies an async method is measured in the code it runs and keeps its result.
        /// </summary>
        [Test]
        public void Stop_AfterAnAsyncMethod_ListsItsLines()
        {
            Task<int> task = null;
            LineTimingReport report = Measure("LineTimingFixture.SleepAfterAwait", () => task = _fixture.SleepAfterAwait());

            Assert.That(task.IsCompleted, Is.True);
            Assert.That(task.GetAwaiter().GetResult(), Is.EqualTo(1));
            Assert.That(report.Lines[0].Code, Is.EqualTo("Thread.Sleep(20);"));
        }

        /// <summary>
        /// Verifies a method of a nested struct is measured and still changes that struct.
        /// </summary>
        [Test]
        public void Stop_AfterAStructMethod_KeepsWhatItChanged()
        {
            LineTimingFixture.Counter counter = default;
            LineTimingReport report = Measure("LineTimingFixture.Counter.CountTo", () => counter.CountTo(4));

            Assert.That(counter.Count, Is.EqualTo(4));
            Assert.That(LineOf(report, "Count++;").Runs, Is.EqualTo(4));
        }

        /// <summary>
        /// Verifies all overloads of a method are measured together.
        /// </summary>
        [Test]
        public void Stop_AfterTwoOverloads_ListsTheLinesOfBoth()
        {
            LineTimingReport report = Measure("LineTimingFixture.Add", () =>
            {
                _fixture.Add(1);
                _fixture.Add("2");
            });

            Assert.That(report.Calls, Is.EqualTo(2));
            Assert.That(LineOf(report, "_steps += number;").Runs, Is.EqualTo(1));
            Assert.That(LineOf(report, "_steps += int.Parse(number);").Runs, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies calls on another thread are not measured, and that the report says so.
        /// </summary>
        [Test]
        public void Stop_AfterACallOnAnotherThread_SaysWhyNothingWasMeasured()
        {
            LineTimingReport report = Measure("LineTimingFixture.SleepBetweenTwoSteps", () =>
            {
                Thread thread = new Thread(_fixture.SleepBetweenTwoSteps);
                thread.Start();
                thread.Join();
            });

            Assert.That(report.Calls, Is.Zero);
            Assert.That(report.Lines, Is.Empty);
            Assert.That(report.Note, Does.Contain("only the main thread is measured"));
        }

        /// <summary>
        /// Verifies a call on another thread during one of this thread is not mixed into it, and that the report says so.
        /// </summary>
        [Test]
        public void Stop_AfterACallOnAnotherThreadDuringOne_CountsOnlyItsOwn()
        {
            LineTimingReport report = Measure(
                "LineTimingFixture.WaitForAnotherThread",
                () => _fixture.WaitForAnotherThread(() => _fixture.WaitForAnotherThread(() => { })));

            Assert.That(report.Calls, Is.EqualTo(1));
            Assert.That(LineOf(report, "thread.Join();").Runs, Is.EqualTo(1));
            Assert.That(report.Note, Does.Contain("It also ran on other threads"));
        }

        /// <summary>
        /// Verifies a thread that is still in the code of an earlier measurement gets no error, and is not counted.
        /// </summary>
        [Test]
        public void Stop_WhileAnotherThreadIsInCodeOfAnEarlierMeasurement_LeavesItAlone()
        {
            const int statementOfTheEarlierOne = 1000;
            Exception failure = null;
            void GoOn()
            {
                try
                {
                    LineClock.Step(statementOfTheEarlierOne);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            }

            LineTimingReport report = Measure(
                "LineTimingFixture.WaitForAnotherThread",
                () => _fixture.WaitForAnotherThread(GoOn));

            Assert.That(failure, Is.Null);
            Assert.That(report.Calls, Is.EqualTo(1));
            Assert.That(report.Note, Is.Null);
        }

        /// <summary>
        /// Verifies the path of a line in a package leads to the file from the project folder, also when the folder of the
        /// package has another name than the package.
        /// </summary>
        [Test]
        public void Stop_ForCodeOfAPackage_NamesTheFileOnDisk()
        {
            LineTimingReport report = Measure(
                "ScriptPathNormalizer.ToAssetPath",
                () => ScriptPathNormalizer.ToAssetPath("Assets/A.cs", "/project", new ScriptPackageRoot[0]));

            Assert.That(report.Lines[0].File, Does.EndWith("/ScriptPathNormalizer.cs"));
            Assert.That(File.Exists(report.Lines[0].File), Is.True);
            Assert.That(report.Lines[0].File, Does.Not.Contain("io.github.hatayama.uloopmcp"));
        }

        /// <summary>
        /// Verifies a method that cannot be measured is refused with the reason, and that nothing stays patched.
        /// </summary>
        [TestCase("LineTimingFixture.ReturnAnything", "it is generic")]
        [TestCase("LineTimingFixtureBase.StepInDerivedType", "it has no code of its own")]
        [TestCase("LineTimingFixture.CatchWithFilter", "it contains `catch ... when`")]
        [TestCase("LineTimingFixture.Update", "has no method named 'Update'")]
        [TestCase("LineClock.Step", "it is part of the measurement itself")]
        public void Start_ForAMethodThatCannotBeMeasured_SaysWhy(string methodName, string reason)
        {
            LineTimingStart start = LineTimingSession.Start(methodName);

            Assert.That(start.Session, Is.Null);
            Assert.That(start.Refusal, Does.Contain(reason));
            Assert.That(PatchedFixtureMethods(), Is.Empty);
        }

        /// <summary>
        /// Verifies code that another patch has changed is refused, and stays as that patch left it.
        /// </summary>
        [Test]
        public void Start_ForCodeAnotherPatchHasChanged_SaysWhyAndLeavesThePatch()
        {
            Harmony otherPatch = new Harmony("io.github.hatayama.uloop.line-timing-tests");
            otherPatch.Patch(
                AccessTools.Method(typeof(LineTimingFixture), nameof(LineTimingFixture.AddUp)),
                transpiler: new HarmonyMethod(typeof(LineTimingSessionTests), nameof(ReturnMinusOne)));
            try
            {
                LineTimingStart start = LineTimingSession.Start("LineTimingFixture.AddUp");

                Assert.That(start.Session, Is.Null);
                Assert.That(start.Refusal, Does.Contain("another patch has changed its code"));
                Assert.That(_fixture.AddUp(3), Is.EqualTo(-1));
            }
            finally
            {
                otherPatch.UnpatchAll(otherPatch.Id);
            }
        }

        /// <summary>
        /// Verifies a measured method runs its own compiled code again after a measurement, so that an exception out of it
        /// names the line as before, and that it can be measured again.
        /// </summary>
        [Test]
        public void Stop_GivesTheMethodItsOwnCodeBack()
        {
            const string method = "LineTimingFixture.Add";
            string place = $"LineTimingFixture.cs:{FindLine("_steps += int.Parse(number);")}";
            Assert.That(ReadStackTraceOfAdd(), Does.Contain(place), "Precondition: the trace names the line.");

            Measure(method, () => _fixture.Add("3"));

            Assert.That(ReadStackTraceOfAdd(), Does.Contain(place));
            Assert.That(Measure(method, () => _fixture.Add("3")).Calls, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies the copy that runs in place of a patched method leads back to that method, and that no other address does.
        /// </summary>
        [Test]
        public void FindOriginal_ReturnsTheMethodBehindARunningCopy()
        {
            MethodInfo method = AccessTools.Method(typeof(LineTimingFixture), nameof(LineTimingFixture.AddUp));
            Harmony otherPatch = new Harmony("io.github.hatayama.uloop.line-timing-tests");
            MethodInfo copy = otherPatch.Patch(
                method, transpiler: new HarmonyMethod(typeof(LineTimingSessionTests), nameof(ReturnMinusOne)));
            try
            {
                long copyStart = copy.MethodHandle.GetFunctionPointer().ToInt64();

                Assert.That(RebuiltCode.FindOriginal(copyStart), Is.EqualTo(method));
                Assert.That(RebuiltCode.FindOriginal(copyStart + 1), Is.Null);
                Assert.That(RebuiltCode.FindOriginal(method.MethodHandle.GetFunctionPointer().ToInt64()), Is.Null);
            }
            finally
            {
                otherPatch.UnpatchAll(otherPatch.Id);
            }
        }

        /// <summary>
        /// Verifies a second measurement is refused while one runs, and possible again afterwards.
        /// </summary>
        [Test]
        public void Start_WhileAnotherMeasurementRuns_IsRefused()
        {
            using (LineTimingSession running = LineTimingSession.Start("LineTimingFixture.CallHelper").Session)
            {
                LineTimingStart second = LineTimingSession.Start("LineTimingFixture.AddUp");

                Assert.That(running, Is.Not.Null);
                Assert.That(second.Session, Is.Null);
                Assert.That(second.Refusal, Does.Contain("is running"));
            }

            Assert.That(Measure("LineTimingFixture.AddUp", () => _fixture.AddUp(3)).Calls, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies the code is without the clock after a report and after a measurement that was given up.
        /// </summary>
        [Test]
        public void Stop_AndDispose_TakeTheClockOut()
        {
            Measure("LineTimingFixture.CallHelper", () => Assert.That(PatchedFixtureMethods(), Has.Length.EqualTo(2)));
            Assert.That(PatchedFixtureMethods(), Is.Empty);

            LineTimingSession givenUp = LineTimingSession.Start("LineTimingFixture.CallHelper").Session;
            givenUp.Dispose();

            Assert.That(PatchedFixtureMethods(), Is.Empty);
            Assert.Throws<InvalidOperationException>(() => givenUp.Stop());
        }

        private static IEnumerable<CodeInstruction> ReturnMinusOne(IEnumerable<CodeInstruction> instructions)
        {
            yield return new CodeInstruction(OpCodes.Ldc_I4_M1);
            yield return new CodeInstruction(OpCodes.Ret);
        }

        private static LineTimingReport Measure(string methodName, Action run)
        {
            LineTimingStart start = LineTimingSession.Start(methodName);
            Assert.That(start.Refusal, Is.Null);
            using LineTimingSession session = start.Session;
            run();
            return session.Stop();
        }

        private string ReadStackTraceOfAdd()
        {
            return Assert.Throws<FormatException>(() => _fixture.Add("no number")).StackTrace;
        }

        private static LineTime LineOf(LineTimingReport report, string code)
        {
            return report.Lines.Single(line => line.Code == code);
        }

        // Returns the first line of the fixture that says this.
        private static int FindLine(string code)
        {
            return Array.FindIndex(File.ReadAllLines(FixturePath), line => line.Trim() == code) + 1;
        }

        private static MethodInfo[] PatchedFixtureMethods()
        {
            const BindingFlags all = BindingFlags.DeclaredOnly
                | BindingFlags.Instance
                | BindingFlags.Static
                | BindingFlags.Public
                | BindingFlags.NonPublic;
            return typeof(LineTimingFixture).GetMethods(all)
                .Where(method => Harmony.GetPatchInfo(method)?.Owners.Count > 0)
                .ToArray();
        }
    }
}
