using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies what a run-tests request answers when its tests are in the other TestMode, or in none.
    /// </summary>
    public sealed class RunTestsOtherModeTests
    {
        private const string CompletedAt = "2026-01-02T03:04:05.0000000Z";

        private string _directory;
        private RunTestsLastRunRecordStore _recordStore;
        private StubModesService _service;
        private int _cleanupWaitCount;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "uloop-other-mode-" + Guid.NewGuid().ToString("N"));
            _recordStore = new RunTestsLastRunRecordStore(_directory);
            _service = new StubModesService();
            _cleanupWaitCount = 0;
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        /// <summary>
        /// Verifies a PlayMode request that selects no test never starts a run, because the run would enter Play Mode,
        /// that it does not wait for a cleanup either, and that it is answered and recorded as a run without tests.
        /// </summary>
        [TestCase(TestFilterType.@class, "PlayerTests")]
        [TestCase(TestFilterType.all, "")]
        public async Task Run_InPlayModeWithoutAMatch_NeverStarts(TestFilterType filterType, string filterValue)
        {
            _service.PlayMode = filterType == TestFilterType.all
                ? RunTestsListedTestFactory.ListOf()
                : RunTestsListedTestFactory.ListOf("Game.EnemyTests.Spawn");

            RunTestsResponse response = await RunAsync(UnityCliLoopTestMode.PlayMode, filterType, filterValue);

            Assert.That(_service.RunModes, Is.Empty);
            Assert.That(_cleanupWaitCount, Is.Zero);
            Assert.That(response.Status, Is.EqualTo(RunTestsExecutionStatus.NoTestsFound));
            Assert.That(response.NoTestsFound, Is.True);
            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.StartWith(RunTestsResponse.NoTestsFoundMessage));
            Assert.That(_recordStore.Read(UnityCliLoopTestMode.PlayMode).Record.RerunTargets, Is.Empty);
        }

        /// <summary>
        /// Verifies a PlayMode request runs when a test matches, and also when Unity gives no list to look the filter up in.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public async Task Run_InPlayModeWithAMatchOrWithoutAList_Runs(bool isListed)
        {
            _service.PlayMode = isListed
                ? RunTestsListedTestFactory.ListOf("Game.PlayerTests.Jump")
                : RunTestsUnfilteredTestListResult.NotRetrieved();

            RunTestsResponse response =
                await RunAsync(UnityCliLoopTestMode.PlayMode, TestFilterType.@class, "PlayerTests");

            Assert.That(_service.RunModes, Is.EqualTo(new[] { UnityCliLoopTestMode.PlayMode }));
            Assert.That(_cleanupWaitCount, Is.EqualTo(1));
            Assert.That(response.Status, Is.EqualTo(RunTestsExecutionStatus.Passed));
        }

        /// <summary>
        /// Verifies requests that name their tests, and EditMode requests, start without reading a list first.
        /// </summary>
        [Test]
        public async Task Run_OfRecordedFailuresOrInEditMode_ReadsNoList()
        {
            _recordStore.TryWrite(UnityCliLoopTestMode.PlayMode, CompletedAt, new[] { "Game.PlayerTests.Jump" });

            await ExecuteAsync(new RunTestsSchema { TestMode = UnityCliLoopTestMode.PlayMode, RerunFailed = true });
            await RunAsync(UnityCliLoopTestMode.EditMode, TestFilterType.@class, "PlayerTests");

            Assert.That(
                _service.RunModes,
                Is.EqualTo(new[] { UnityCliLoopTestMode.PlayMode, UnityCliLoopTestMode.EditMode }));
            Assert.That(_service.ListedModes, Is.Empty);
        }

        /// <summary>
        /// Verifies a filter that only matches tests of the other mode is answered with their number and the option that
        /// runs them, in place of the names of tests to compare the filter with.
        /// </summary>
        [TestCase(UnityCliLoopTestMode.EditMode, "No EditMode test matches the filter, but 2 PlayMode test(s) do: pass --test-mode PlayMode, or --test-mode All for both modes.")]
        [TestCase(UnityCliLoopTestMode.PlayMode, "No PlayMode test matches the filter, but 2 EditMode test(s) do: pass --test-mode EditMode, or --test-mode All for both modes.")]
        public async Task Run_WhenTheFilterMatchesTheOtherMode_NamesThatMode(
            UnityCliLoopTestMode testMode,
            string expectedMessage)
        {
            RunTestsUnfilteredTestListResult matching =
                RunTestsListedTestFactory.ListOf("Game.PlayerTests.Jump", "Game.PlayerTests.Land", "Game.EnemyTests.Spawn");
            RunTestsUnfilteredTestListResult others = RunTestsListedTestFactory.ListOf("Game.DoorTests.Open");
            _service.EditMode = testMode == UnityCliLoopTestMode.EditMode ? others : matching;
            _service.PlayMode = testMode == UnityCliLoopTestMode.EditMode ? matching : others;
            _service.EditModeResult = SerializableTestResult.CreateNoTestsFound();

            RunTestsResponse response = await RunAsync(testMode, TestFilterType.@class, "PlayerTests");

            Assert.That(response.Message, Is.EqualTo(expectedMessage));
            Assert.That(response.Status, Is.EqualTo(RunTestsExecutionStatus.NoTestsFound));
            Assert.That(response.UnfilteredTestNames, Is.Null);
            Assert.That(response.ShouldSerializeFilterType(), Is.False);
        }

        /// <summary>
        /// Verifies a request without a filter also names the other mode, and keeps the advice about the missing test
        /// assembly after it.
        /// </summary>
        [Test]
        public async Task Run_WhenOnlyTheOtherModeHasTests_NamesItBeforeTheAdvice()
        {
            _service.EditMode = RunTestsListedTestFactory.ListOf();
            _service.PlayMode = RunTestsListedTestFactory.ListOf("Game.PlayerTests.Jump");
            _service.EditModeResult = SerializableTestResult.CreateNoTestsFound();

            RunTestsResponse response = await RunAsync(UnityCliLoopTestMode.EditMode, TestFilterType.all, "");

            Assert.That(
                response.Message,
                Is.EqualTo("No EditMode test exists, but 1 PlayMode test(s) do: pass --test-mode PlayMode, or --test-mode All for both modes. Advice."));
        }

        /// <summary>
        /// Verifies a category that only tests of the other mode have is answered the same way, without a run.
        /// </summary>
        [Test]
        public async Task Run_WhenTheCategoryIsInTheOtherMode_NamesThatMode()
        {
            _service.EditMode = RunTestsListedTestFactory.ListOf("Game.DoorTests.Open");
            _service.PlayMode = RunTestsUnfilteredTestListResult.Success(
                new[] { RunTestsListedTestFactory.InCategories("Game.PlayerTests.Jump", "Smoke") });

            RunTestsResponse response = await RunAsync(UnityCliLoopTestMode.EditMode, TestFilterType.category, "Smoke");

            Assert.That(_service.RunModes, Is.Empty);
            Assert.That(response.Message, Does.StartWith("No EditMode test matches the filter, but 1 PlayMode test(s) do:"));
            Assert.That(response.UnfilteredCategories, Is.Null);
        }

        /// <summary>
        /// Verifies a list request that finds nothing names the other mode too, with and without a filter.
        /// </summary>
        [TestCase(TestFilterType.exact, "Game.PlayerTests.Jump", "No EditMode test matches the filter, but 1 PlayMode test(s) do:")]
        [TestCase(TestFilterType.all, "", "No EditMode test exists, but 1 PlayMode test(s) do:")]
        public async Task List_WhenOnlyTheOtherModeHasTheTests_NamesThatMode(
            TestFilterType filterType,
            string filterValue,
            string expectedStart)
        {
            _service.EditMode = filterType == TestFilterType.all
                ? RunTestsListedTestFactory.ListOf()
                : RunTestsListedTestFactory.ListOf("Game.DoorTests.Open");
            _service.PlayMode = RunTestsListedTestFactory.ListOf("Game.PlayerTests.Jump");

            RunTestsListResponse response = await ListAsync(new RunTestsSchema
            {
                ListOnly = true,
                FilterType = filterType,
                FilterValue = filterValue
            });

            Assert.That(response.Status, Is.EqualTo(RunTestsExecutionStatus.NoTestsFound));
            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.StartWith(expectedStart));
            Assert.That(response.UnfilteredTestNames, Is.Null);
        }

        /// <summary>
        /// Verifies a rerun of one mode names the failures recorded for the other one, whether it reruns a test, finds none
        /// to rerun, or has no record.
        /// </summary>
        [TestCase(1, RunTestsExecutionStatus.Passed)]
        [TestCase(0, RunTestsExecutionStatus.NothingToRerun)]
        [TestCase(null, RunTestsExecutionStatus.ExecutionFailed)]
        public async Task Rerun_WhenTheOtherModeHasFailures_NamesThem(int? recordedCount, string expectedStatus)
        {
            if (recordedCount != null)
            {
                string[] recorded = Enumerable.Repeat("Game.D.E", recordedCount.Value).ToArray();
                _recordStore.TryWrite(UnityCliLoopTestMode.EditMode, CompletedAt, recorded);
            }

            _recordStore.TryWrite(UnityCliLoopTestMode.PlayMode, CompletedAt, new[] { "Game.A.B", "Game.A.C" });

            RunTestsResponse response = await ExecuteAsync(new RunTestsSchema { RerunFailed = true });

            Assert.That(response.Status, Is.EqualTo(expectedStatus));
            Assert.That(
                response.Message,
                Does.EndWith(". The PlayMode run completed at " + CompletedAt + " had 2 failed or inconclusive test(s): pass --test-mode PlayMode to rerun them."));
        }

        /// <summary>
        /// Verifies nothing points to the other mode when the same command covers it.
        /// </summary>
        [Test]
        public async Task Request_OfACommandForBothModes_IsAnsweredWithoutTheOtherMode()
        {
            _recordStore.TryWrite(UnityCliLoopTestMode.EditMode, CompletedAt, Array.Empty<string>());
            _recordStore.TryWrite(UnityCliLoopTestMode.PlayMode, CompletedAt, new[] { "Game.A.B" });
            _service.PlayMode = RunTestsListedTestFactory.ListOf("Game.PlayerTests.Jump");
            _service.EditModeResult = SerializableTestResult.CreateNoTestsFound();

            RunTestsResponse rerun =
                await ExecuteAsync(new RunTestsSchema { RerunFailed = true, CoversOtherMode = true });
            RunTestsResponse run = await ExecuteAsync(new RunTestsSchema { CoversOtherMode = true });

            Assert.That(rerun.Message, Does.Not.Contain("PlayMode"));
            Assert.That(run.Message, Does.Not.Contain("PlayMode"));
        }

        /// <summary>
        /// Verifies a rerun of both modes that lacks one record still names the failures of the other mode, because
        /// that failure ends the whole command.
        /// </summary>
        [Test]
        public async Task Rerun_OfACommandForBothModesWithoutARecord_NamesTheFailuresOfTheOtherMode()
        {
            _recordStore.TryWrite(UnityCliLoopTestMode.PlayMode, CompletedAt, new[] { "Game.A.B" });

            RunTestsResponse response =
                await ExecuteAsync(new RunTestsSchema { RerunFailed = true, CoversOtherMode = true });

            Assert.That(response.Status, Is.EqualTo(RunTestsExecutionStatus.ExecutionFailed));
            Assert.That(response.Message, Does.EndWith("pass --test-mode PlayMode to rerun them."));
        }

        /// <summary>
        /// Verifies a mode without any test is answered without a run, and without forgetting its last failures, when the
        /// same command covers the other mode and that one has tests.
        /// </summary>
        [TestCase(UnityCliLoopTestMode.EditMode)]
        [TestCase(UnityCliLoopTestMode.PlayMode)]
        public async Task Affected_InAModeWithoutTests_RunsNothingWhenTheOtherModeHasSome(UnityCliLoopTestMode testMode)
        {
            RunTestsUnfilteredTestListResult someTests = RunTestsListedTestFactory.ListOf("Game.PlayerTests.Jump");
            _service.EditMode = testMode == UnityCliLoopTestMode.EditMode ? _service.EditMode : someTests;
            _service.PlayMode = testMode == UnityCliLoopTestMode.PlayMode ? _service.PlayMode : someTests;
            _recordStore.TryWrite(testMode, CompletedAt, new[] { "Game.A.B" });

            RunTestsResponse response = await ExecuteAsync(new RunTestsSchema
            {
                TestMode = testMode,
                AffectedClasses = Array.Empty<string>(),
                CoversOtherMode = true
            });

            Assert.That(response.Status, Is.EqualTo(RunTestsExecutionStatus.NothingAffected));
            Assert.That(_service.RunModes, Is.Empty);
            Assert.That(_recordStore.Read(testMode).Status, Is.EqualTo(RunTestsLastRunRecordReadStatus.Found));
        }

        /// <summary>
        /// Verifies a caller still learns that a mode has no test at all: when the other mode has none either, and when
        /// the command is for this mode only.
        /// </summary>
        [TestCase(true, false)]
        [TestCase(false, true)]
        public async Task Affected_InAModeWithoutTests_ReportsThatThereAreNone(bool coversOtherMode, bool otherModeHasTests)
        {
            _service.EditMode = otherModeHasTests
                ? RunTestsListedTestFactory.ListOf("Game.PlayerTests.Jump")
                : RunTestsListedTestFactory.ListOf();

            RunTestsResponse response = await ExecuteAsync(new RunTestsSchema
            {
                TestMode = UnityCliLoopTestMode.PlayMode,
                AffectedClasses = Array.Empty<string>(),
                CoversOtherMode = coversOtherMode
            });

            Assert.That(response.Status, Is.EqualTo(RunTestsExecutionStatus.NoTestsFound));
        }

        /// <summary>
        /// Verifies a rerun says nothing about the other mode when nothing failed there.
        /// </summary>
        [Test]
        public async Task Rerun_WhenTheOtherModeHasNoFailures_SaysNothingAboutIt()
        {
            _recordStore.TryWrite(UnityCliLoopTestMode.EditMode, CompletedAt, Array.Empty<string>());
            _recordStore.TryWrite(UnityCliLoopTestMode.PlayMode, CompletedAt, Array.Empty<string>());

            RunTestsResponse response = await ExecuteAsync(new RunTestsSchema { RerunFailed = true });

            Assert.That(response.Message, Does.Not.Contain("PlayMode"));
        }

        /// <summary>
        /// Verifies Unity refuses a request for both modes at once, for a run and for a list, and says how to get both.
        /// </summary>
        [Test]
        public async Task Request_ForBothModes_IsRefused()
        {
            RunTestsResponse run = await RunAsync(UnityCliLoopTestMode.All, TestFilterType.all, "");
            RunTestsListResponse list =
                await ListAsync(new RunTestsSchema { TestMode = UnityCliLoopTestMode.All, ListOnly = true });

            Assert.That(_service.RunModes, Is.Empty);
            Assert.That(run.Status, Is.EqualTo(RunTestsExecutionStatus.ExecutionFailed));
            Assert.That(run.Message, Does.Contain("one request for EditMode and one for PlayMode"));
            Assert.That(list.Message, Is.EqualTo(run.Message));
        }

        private Task<RunTestsResponse> RunAsync(
            UnityCliLoopTestMode testMode,
            TestFilterType filterType,
            string filterValue)
        {
            return ExecuteAsync(new RunTestsSchema
            {
                TestMode = testMode,
                FilterType = filterType,
                FilterValue = filterValue
            });
        }

        // Why catch: the Test Framework passes an async test that ends Canceled.
        private async Task<RunTestsResponse> ExecuteAsync(RunTestsSchema parameters)
        {
            RunTestsUseCase useCase = new RunTestsUseCase(
                new TestFilterCreationService(),
                _service,
                new ReadyEditorValidationService(),
                _recordStore,
                new RunTestsLogStackTraceSuppressor(new FakeRunTestsLogStackTraceSettings()),
                clearActivePausePoints: () => null,
                waitForTestRunnerCleanupAsync: (_, _) =>
                {
                    _cleanupWaitCount++;
                    return Task.CompletedTask;
                },
                appendNoTestsDiagnostics: (message, noTestsFound, _, filterType) =>
                    noTestsFound && filterType == TestFilterType.all ? message + " Advice." : message,
                getActiveHotReloadChangeCount: () => 0,
                proposeTestAsmdef: _ => null);
            try
            {
                return await useCase.ExecuteAsync(parameters, CancellationToken.None);
            }
            catch (OperationCanceledException exception)
            {
                Assert.Fail("The request was cancelled unexpectedly: " + exception);
                return null;
            }
        }

        private async Task<RunTestsListResponse> ListAsync(RunTestsSchema parameters)
        {
            RunTestsListUseCase useCase = new RunTestsListUseCase(
                new TestFilterCreationService(),
                _service,
                new RunTestsListFileStore(_directory));
            try
            {
                return await useCase.ExecuteAsync(parameters, CancellationToken.None);
            }
            catch (OperationCanceledException exception)
            {
                Assert.Fail("The request was cancelled unexpectedly: " + exception);
                return null;
            }
        }

        /// <summary>
        /// An Editor in which nothing keeps tests from running.
        /// </summary>
        private sealed class ReadyEditorValidationService : TestExecutionStateValidationService
        {
            public override ValidationResult Validate(
                UnityCliLoopTestMode testMode,
                RunTestsUnsavedChangesMode unsavedChanges)
            {
                return ValidationResult.Success();
            }
        }

        /// <summary>
        /// A Test Framework with a list of tests for each mode, which notes what it was asked for.
        /// </summary>
        private sealed class StubModesService : TestExecutionService
        {
            public RunTestsUnfilteredTestListResult EditMode { get; set; } = RunTestsListedTestFactory.ListOf();
            public RunTestsUnfilteredTestListResult PlayMode { get; set; } = RunTestsListedTestFactory.ListOf();
            public SerializableTestResult EditModeResult { get; set; } = CreatePassed();
            public List<UnityCliLoopTestMode> RunModes { get; } = new List<UnityCliLoopTestMode>();
            public List<UnityCliLoopTestMode> ListedModes { get; } = new List<UnityCliLoopTestMode>();

            public override bool IsTestFrameworkAvailable => true;

            public override Task<SerializableTestResult> ExecutePlayModeTestAsync(
                TestExecutionFilter filter,
                CancellationToken ct,
                RunTestsPlayModeRunOptions options)
            {
                RunModes.Add(UnityCliLoopTestMode.PlayMode);
                return Task.FromResult(CreatePassed());
            }

            public override Task<SerializableTestResult> ExecuteEditModeTestAsync(
                TestExecutionFilter filter,
                CancellationToken ct)
            {
                RunModes.Add(UnityCliLoopTestMode.EditMode);
                return Task.FromResult(EditModeResult);
            }

            internal override Task<RunTestsUnfilteredTestListResult> RetrieveUnfilteredTestListAsync(
                UnityCliLoopTestMode testMode,
                TimeSpan timeout,
                CancellationToken ct)
            {
                ListedModes.Add(testMode);
                return Task.FromResult(testMode == UnityCliLoopTestMode.EditMode ? EditMode : PlayMode);
            }

            internal override RunTestsPredefinedAssemblyTestFindings ScanPredefinedAssemblyTests()
            {
                return RunTestsPredefinedAssemblyTestFindings.None();
            }

            private static SerializableTestResult CreatePassed()
            {
                return new SerializableTestResult
                {
                    success = true,
                    status = RunTestsExecutionStatus.Passed,
                    message = "passed",
                    completedAt = CompletedAt,
                    testCount = 1,
                    passedCount = 1,
                    noTestsFoundExplanation = string.Empty,
                    runGuid = "run"
                };
            }
        }
    }
}
