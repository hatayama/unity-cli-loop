using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which tests are selected for the classes a change can affect.
    /// </summary>
    public sealed class RunTestsAffectedSelectionTests
    {
        private static readonly RunTestsListedTest Jump = RunTestsListedTestFactory.InFixture("Ns.Player.Jump");
        private static readonly RunTestsListedTest Land = RunTestsListedTestFactory.InFixture("Ns.Player.Land");
        private static readonly RunTestsListedTest Manual = RunTestsListedTestFactory.InFixture("Ns.Player.Manual", isExplicit: true);
        private static readonly RunTestsListedTest Spawn = RunTestsListedTestFactory.InFixture("Ns.Enemy.Spawn", false, "Ns.SetUp, Example.Tests");
        private static readonly RunTestsListedTest Play = RunTestsListedTestFactory.InFixture("Ns.Scene.Play");
        private static readonly RunTestsListedTest Watch = RunTestsListedTestFactory.InFixture("Ns.Scene.Watch", isExplicit: true);

        /// <summary>
        /// Verifies the tests of an affected fixture are selected by the name of the fixture, without the explicit
        /// ones, which run only when a filter names them.
        /// </summary>
        [Test]
        public void Create_SelectsTheTestsOfAnAffectedFixture()
        {
            RunTestsAffectedSelection selection = Create("Ns.Player, Example.Tests", "Ns.Unknown, Example.Tests");

            Assert.That(selection.Tests, Is.EqualTo(new[] { Jump, Land }));
            Assert.That(selection.CreateFilter().FilterValues, Is.EqualTo(new[] { "Ns.Player" }));
            Assert.That(selection.Report.SelectedCount, Is.EqualTo(2));
            Assert.That(selection.Report.TotalCount, Is.EqualTo(3));
            Assert.That(selection.Report.OtherModeCount, Is.Zero);
            Assert.That(selection.Report.Classes, Is.EqualTo(new[] { "Ns.Player, Example.Tests" }));
        }

        /// <summary>
        /// Verifies a changed set-up fixture selects the tests it sets up, and is the only class reported for them.
        /// </summary>
        [Test]
        public void Create_SelectsTheTestsOfAnAffectedSetUpFixture()
        {
            RunTestsAffectedSelection selection = Create("Ns.SetUp, Example.Tests");

            Assert.That(selection.Tests, Is.EqualTo(new[] { Spawn }));
            Assert.That(selection.Report.Classes, Is.EqualTo(new[] { "Ns.SetUp, Example.Tests" }));
        }

        /// <summary>
        /// Verifies a class of the same name in another assembly selects nothing.
        /// </summary>
        [Test]
        public void Create_KeepsClassesOfOtherAssembliesApart()
        {
            RunTestsAffectedSelection selection = Create("Ns.Player, Other.Tests");

            Assert.That(selection.Tests, Is.Empty);
            Assert.That(selection.Report.Classes, Is.Empty);
        }

        /// <summary>
        /// Verifies affected tests of the other mode are counted without the explicit ones and their classes reported,
        /// but not selected.
        /// </summary>
        [Test]
        public void Create_CountsTheAffectedTestsOfTheOtherMode()
        {
            RunTestsAffectedSelection selection = Create("Ns.Scene, Example.Tests");

            Assert.That(selection.Tests, Is.Empty);
            Assert.That(selection.Report.OtherModeCount, Is.EqualTo(1));
            Assert.That(selection.Report.Classes, Is.EqualTo(new[] { "Ns.Scene, Example.Tests" }));
        }

        /// <summary>
        /// Verifies a change that can affect every test runs without a filter, which starts fastest.
        /// </summary>
        [Test]
        public void CreateFilter_WithEveryTestSelected_IsNoFilter()
        {
            RunTestsAffectedSelection selection = Create("Ns.Player, Example.Tests", "Ns.Enemy, Example.Tests");

            Assert.That(selection.CreateFilter().FilterType, Is.EqualTo(TestExecutionFilterType.All));
        }

        /// <summary>
        /// Verifies the lists of both modes are read, whichever one the request asks for.
        /// </summary>
        [TestCase(UnityCliLoopTestMode.EditMode, 1, 1)]
        [TestCase(UnityCliLoopTestMode.PlayMode, 1, 2)]
        public async Task TryCreateAsync_ReadsTheListsOfBothModes(
            UnityCliLoopTestMode testMode,
            int expectedSelected,
            int expectedClasses)
        {
            StubListingService service = new StubListingService(
                RunTestsUnfilteredTestListResult.Success(new[] { Jump, Spawn }),
                RunTestsUnfilteredTestListResult.Success(new[] { Play }));

            (RunTestsAffectedSelection selection, string errorMessage) = await RunTestsAffectedSelection.TryCreateAsync(
                new RunTestsSchema
                {
                    TestMode = testMode,
                    AffectedClasses = testMode == UnityCliLoopTestMode.EditMode
                        ? new[] { "Ns.Player, Example.Tests" }
                        : new[] { "Ns.Player, Example.Tests", "Ns.Scene, Example.Tests" }
                },
                service,
                CancellationToken.None);

            Assert.That(errorMessage, Is.Null);
            Assert.That(selection.Report.SelectedCount, Is.EqualTo(expectedSelected));
            Assert.That(selection.Report.Classes.Length, Is.EqualTo(expectedClasses));
        }

        /// <summary>
        /// Verifies a list that Unity does not give in time is an error that names its mode, because a count
        /// without it would be wrong.
        /// </summary>
        [Test]
        public async Task TryCreateAsync_WithoutTheListOfTheOtherMode_NamesThatMode()
        {
            StubListingService service = new StubListingService(
                RunTestsUnfilteredTestListResult.Success(new[] { Jump }),
                RunTestsUnfilteredTestListResult.NotRetrieved());

            (RunTestsAffectedSelection selection, string errorMessage) = await RunTestsAffectedSelection.TryCreateAsync(
                new RunTestsSchema { AffectedClasses = Array.Empty<string>() },
                service,
                CancellationToken.None);

            Assert.That(selection, Is.Null);
            Assert.That(errorMessage, Does.Contain("did not return the PlayMode test list"));
        }

        /// <summary>
        /// Verifies nothing waits for the second list once the first one is missing, because the caller would learn
        /// about it only after twice the time it allowed.
        /// </summary>
        [Test]
        public async Task TryCreateAsync_WithoutTheListOfTheRequestedMode_StopsThere()
        {
            StubListingService service = new StubListingService(
                RunTestsUnfilteredTestListResult.NotRetrieved(),
                RunTestsUnfilteredTestListResult.NotRetrieved());

            (RunTestsAffectedSelection selection, string errorMessage) = await RunTestsAffectedSelection.TryCreateAsync(
                new RunTestsSchema { AffectedClasses = Array.Empty<string>() },
                service,
                CancellationToken.None);

            Assert.That(selection, Is.Null);
            Assert.That(errorMessage, Does.Contain("did not return the EditMode test list"));
            Assert.That(service.RequestedModes, Is.EqualTo(new[] { UnityCliLoopTestMode.EditMode }));
        }

        /// <summary>
        /// Verifies a second filter is refused: ignoring either one would run other tests than the caller asked for.
        /// </summary>
        [Test]
        public async Task TryCreateAsync_WithAnotherFilter_Throws()
        {
            StubListingService service = new StubListingService(
                RunTestsUnfilteredTestListResult.Success(new[] { Jump }),
                RunTestsUnfilteredTestListResult.Success(new[] { Play }));
            Exception thrown = null;

            try
            {
                await RunTestsAffectedSelection.TryCreateAsync(
                    new RunTestsSchema { AffectedClasses = Array.Empty<string>(), RerunFailed = true },
                    service,
                    CancellationToken.None);
            }
            catch (ArgumentException exception)
            {
                thrown = exception;
            }

            Assert.That(thrown, Is.Not.Null);
        }

        private static RunTestsAffectedSelection Create(params string[] affectedClasses)
        {
            return RunTestsAffectedSelection.Create(
                new[] { Jump, Land, Manual, Spawn },
                new[] { Play, Watch },
                affectedClasses);
        }

        /// <summary>
        /// Lists other tests for each mode.
        /// </summary>
        private sealed class StubListingService : TestExecutionService
        {
            private readonly RunTestsUnfilteredTestListResult _editMode;
            private readonly RunTestsUnfilteredTestListResult _playMode;

            public List<UnityCliLoopTestMode> RequestedModes { get; } = new List<UnityCliLoopTestMode>();

            public StubListingService(
                RunTestsUnfilteredTestListResult editMode,
                RunTestsUnfilteredTestListResult playMode)
            {
                _editMode = editMode;
                _playMode = playMode;
            }

            internal override Task<RunTestsUnfilteredTestListResult> RetrieveUnfilteredTestListAsync(
                UnityCliLoopTestMode testMode,
                TimeSpan timeout,
                CancellationToken ct)
            {
                RequestedModes.Add(testMode);
                return Task.FromResult(testMode == UnityCliLoopTestMode.EditMode ? _editMode : _playMode);
            }
        }
    }
}
