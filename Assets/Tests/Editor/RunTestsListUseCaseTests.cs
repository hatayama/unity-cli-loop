using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies what run-tests --list-only answers, and that it runs nothing.
    /// </summary>
    public sealed class RunTestsListUseCaseTests
    {
        private static readonly RunTestsListedTest Jump = CreateTest(
            "Game.Tests.PlayerTests.Jump", "Game.Tests", new[] { "Smoke", "Player" });
        private static readonly RunTestsListedTest Land = CreateTest(
            "Game.Tests.PlayerTests.Land(1,\"a.b\")", "Game.Tests", new[] { "Player" });
        private static readonly RunTestsListedTest Spawn = CreateTest(
            "Game.Enemies.EnemyTests.Spawn", "Game.Enemies.Tests", new[] { "SmokeSlow" });
        private static readonly RunTestsListedTest Mark = CreateTest(
            "Game.Marks.MarkTests.Mark", "Game.Marks.Tests", new[] { "!Slow" });

        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "uloop-test-lists-" + Guid.NewGuid().ToString("N"));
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
        /// Verifies the answer has the total, the categories with their counts, and the names.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithoutFilter_AnswersTotalCategoriesAndNames()
        {
            JObject answer = await ListAsync(new RunTestsSchema(), Jump, Land, Spawn);

            Assert.That((bool)answer["Success"], Is.True);
            Assert.That((string)answer["Status"], Is.EqualTo("Listed"));
            Assert.That((string)answer["Message"], Is.EqualTo("Listed 3 EditMode test(s); none were run."));
            Assert.That((int)answer["TestCount"], Is.EqualTo(3));
            Assert.That(
                answer["Categories"].ToString(Formatting.None),
                Is.EqualTo("[{\"Name\":\"Player\",\"TestCount\":2},{\"Name\":\"Smoke\",\"TestCount\":1},{\"Name\":\"SmokeSlow\",\"TestCount\":1}]"));
            Assert.That(Values(answer["TestNames"]), Is.EqualTo(new[] { Jump.FullName, Land.FullName, Spawn.FullName }));
            Assert.That(answer.Property("UnfilteredTestCount"), Is.Null);
        }

        /// <summary>
        /// Verifies the file has every test with its assembly, categories, and explicit and ignored flags.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WritesEveryTestToTheFile()
        {
            RunTestsListedTest explicitTest = CreateTest(
                "Game.Tests.A", "Game.Tests", new[] { "Manual" }, isExplicit: true);
            RunTestsListedTest ignoredTest = CreateTest(
                "Game.Tests.B", "Game.Tests", Array.Empty<string>(), isIgnored: true);

            JObject answer = await ListAsync(
                new RunTestsSchema { TestMode = UnityCliLoopTestMode.PlayMode },
                explicitTest,
                ignoredTest);

            JObject file = JObject.Parse(File.ReadAllText((string)answer["ListPath"]));
            Assert.That((string)file["TestMode"], Is.EqualTo("PlayMode"));
            Assert.That((int)file["TestCount"], Is.EqualTo(2));
            Assert.That((string)file["Categories"][0]["Name"], Is.EqualTo("Manual"));
            Assert.That(
                file["Tests"][0].ToString(Formatting.None),
                Is.EqualTo("{\"FullName\":\"Game.Tests.A\",\"Assembly\":\"Game.Tests\",\"Categories\":[\"Manual\"],\"Explicit\":true,\"Ignored\":false}"));
            Assert.That(
                file["Tests"][1].ToString(Formatting.None),
                Is.EqualTo("{\"FullName\":\"Game.Tests.B\",\"Assembly\":\"Game.Tests\",\"Categories\":[],\"Explicit\":false,\"Ignored\":true}"));
        }

        /// <summary>
        /// Verifies names and categories beyond the limits stay out of the answer, which says so, while the
        /// file keeps them all.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithManyTests_KeepsTheAnswerShortAndTheFileComplete()
        {
            RunTestsListedTest[] tests = Enumerable.Range(0, 60)
                .Select(index => CreateTest("Game.Tests.Test" + index, "Game.Tests", new[] { "Category" + index }))
                .ToArray();

            JObject answer = await ListAsync(new RunTestsSchema(), tests);

            Assert.That((int)answer["TestCount"], Is.EqualTo(60));
            Assert.That(answer["TestNames"].Count(), Is.EqualTo(20));
            Assert.That(answer["Categories"].Count(), Is.EqualTo(50));
            Assert.That(
                (string)answer["Message"],
                Is.EqualTo("Listed 60 EditMode test(s); none were run. TestNames has the first 20 and Categories has the 50 largest of 60; the file at ListPath has all of them."));
            JObject file = JObject.Parse(File.ReadAllText((string)answer["ListPath"]));
            Assert.That(file["Tests"].Count(), Is.EqualTo(60));
            Assert.That(file["Categories"].Count(), Is.EqualTo(60));
        }

        /// <summary>
        /// Verifies each filter lists the tests a run with the same filter selects: a name also selects what
        /// is inside a suite of that name, an assembly ignores case, a category matches whole, and a leading
        /// "!" excludes.
        /// </summary>
        [TestCase(TestFilterType.exact, "Game.Tests.PlayerTests.Jump", "Jump")]
        [TestCase(TestFilterType.exact, "Game.Tests.PlayerTests", "Jump,Land")]
        [TestCase(TestFilterType.exact, "!Game.Tests.PlayerTests.Jump", "Land,Spawn,MarkTests")]
        [TestCase(TestFilterType.regex, @"^Game\.Enemies\.", "Spawn")]
        [TestCase(TestFilterType.regex, "PlayerTests$", "Jump,Land")]
        [TestCase(TestFilterType.regex, "!PlayerTests", "Spawn,MarkTests")]
        [TestCase(TestFilterType.assembly, "game.tests", "Jump,Land")]
        [TestCase(TestFilterType.@class, "PlayerTests", "Jump,Land")]
        [TestCase(TestFilterType.category, "Smoke", "Jump")]
        [TestCase(TestFilterType.category, "Player", "Jump,Land")]
        [TestCase(TestFilterType.category, "!Slow", "Mark")]
        public async Task ExecuteAsync_WithFilter_ListsTheTestsARunWouldSelect(
            TestFilterType filterType,
            string filterValue,
            string expectedMethods)
        {
            JObject answer = await ListAsync(
                new RunTestsSchema { FilterType = filterType, FilterValue = filterValue },
                Jump,
                Land,
                Spawn,
                Mark);

            string[] expected = new[] { Jump, Land, Spawn, Mark }
                .Select(test => test.FullName)
                .Where(name => expectedMethods.Split(',').Any(method => name.Contains("." + method)))
                .ToArray();
            Assert.That(Values(answer["TestNames"]), Is.EqualTo(expected));
            Assert.That((int)answer["TestCount"], Is.EqualTo(expected.Length));
        }

        /// <summary>
        /// Verifies a check before the compile refuses only what the request itself makes wrong, and does not answer
        /// with the tests of the scripts loaded so far: the filter can name a test that the compile adds.
        /// </summary>
        [TestCase(TestFilterType.regex, "[", RunTestsExecutionStatus.ExecutionFailed)]
        [TestCase(TestFilterType.category, "AddedLater", RunTestsExecutionStatus.ReadyToRun)]
        public async Task ExecuteAsync_CheckOnly_RefusesOrAnswersReadyWithoutReadingTheTests(
            TestFilterType filterType,
            string filterValue,
            string expectedStatus)
        {
            StubListingService service = new StubListingService(
                RunTestsUnfilteredTestListResult.Success(new[] { Jump }));
            RunTestsListUseCase useCase = new RunTestsListUseCase(
                new TestFilterCreationService(),
                service,
                new RunTestsListFileStore(_directory));

            RunTestsListResponse response = await useCase.ExecuteAsync(
                new RunTestsSchema { ListOnly = true, CheckOnly = true, FilterType = filterType, FilterValue = filterValue },
                CancellationToken.None);

            Assert.That(response.Status, Is.EqualTo(expectedStatus));
            Assert.That(response.Success, Is.EqualTo(expectedStatus == RunTestsExecutionStatus.ReadyToRun));
            Assert.That(service.ListCallCount, Is.Zero);
            Assert.That(response.ListPath, Is.Null);
        }

        /// <summary>
        /// Verifies a test that shares its full name with one that a run has to name is listed too, because the
        /// name runs both.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithCategoryOfOneOfTwoSameNamedTests_ListsBoth()
        {
            JObject answer = await ListAsync(
                new RunTestsSchema { FilterType = TestFilterType.category, FilterValue = "Fast" },
                CreateTest("Game.Tests.A.M(1)", "Game.Tests", new[] { "Fast", "Data" }, suiteCategories: new[] { "Data" }),
                CreateTest("Game.Tests.A.M(1)", "Game.Tests", new[] { "Data" }, suiteCategories: new[] { "Data" }),
                CreateTest("Game.Tests.A.M(2)", "Game.Tests", new[] { "Data" }, suiteCategories: new[] { "Data" }));

            Assert.That(Values(answer["TestNames"]), Is.EqualTo(new[] { "Game.Tests.A.M(1)", "Game.Tests.A.M(1)" }));
        }

        /// <summary>
        /// Verifies a filter that matches nothing is reported as a run reports it, with names to compare.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenNameFilterMatchesNothing_NamesTheExistingTests()
        {
            JObject answer = await ListAsync(
                new RunTestsSchema { FilterType = TestFilterType.@class, FilterValue = "PlayerTest" },
                Jump,
                Spawn);

            Assert.That((bool)answer["Success"], Is.False);
            Assert.That((string)answer["Status"], Is.EqualTo("NoTestsFound"));
            Assert.That(
                (string)answer["Message"],
                Is.EqualTo("No tests matched FilterType 'class' with FilterValue 'PlayerTest'. 2 test(s) exist in this TestMode without the filter; compare UnfilteredTestNames against the filter value."));
            Assert.That((int)answer["TestCount"], Is.EqualTo(0));
            Assert.That((string)answer["FilterType"], Is.EqualTo("class"));
            Assert.That((string)answer["FilterValue"], Is.EqualTo("PlayerTest"));
            Assert.That((int)answer["UnfilteredTestCount"], Is.EqualTo(2));
            Assert.That(Values(answer["UnfilteredTestNames"]), Is.EqualTo(new[] { Jump.FullName, Spawn.FullName }));
            Assert.That(answer.Property("ListPath"), Is.Null);
        }

        /// <summary>
        /// Verifies an unknown category is answered with the categories that exist.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenCategoryMatchesNothing_NamesTheExistingCategories()
        {
            JObject answer = await ListAsync(
                new RunTestsSchema { FilterType = TestFilterType.category, FilterValue = "Smok" },
                Spawn);

            Assert.That((string)answer["Status"], Is.EqualTo("NoTestsFound"));
            Assert.That(
                answer["UnfilteredCategories"].ToString(Formatting.None),
                Is.EqualTo("[{\"Name\":\"SmokeSlow\",\"TestCount\":1}]"));
            Assert.That(answer.Property("UnfilteredTestNames"), Is.Null);
        }

        /// <summary>
        /// Verifies a test mode without any test is not reported as a filter that missed.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheTestModeHasNoTests_SaysSo()
        {
            JObject answer = await ListAsync(new RunTestsSchema { TestMode = UnityCliLoopTestMode.PlayMode });

            Assert.That((bool)answer["Success"], Is.False);
            Assert.That((string)answer["Status"], Is.EqualTo("NoTestsFound"));
            Assert.That((string)answer["Message"], Does.StartWith("No PlayMode tests exist in this project."));
            Assert.That(answer.Property("FilterType"), Is.Null);
        }

        /// <summary>
        /// Verifies options that only affect a run are refused by name before anything is listed.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithOptionsOfARun_RefusesAndNamesThem()
        {
            StubListingService service = new StubListingService(
                RunTestsUnfilteredTestListResult.Success(new[] { Jump }));

            JObject answer = await ListWithAsync(
                service,
                new RunTestsSchema
                {
                    UnsavedChanges = RunTestsUnsavedChangesMode.fail,
                    RespectEnterPlayModeSettings = true,
                    RerunFailed = true,
                    LogStackTraces = true
                });

            Assert.That((bool)answer["Success"], Is.False);
            Assert.That((string)answer["Status"], Is.EqualTo("ExecutionFailed"));
            Assert.That(
                (string)answer["Message"],
                Is.EqualTo("--list-only runs no tests, so it cannot be combined with options that only affect a run: --unsaved-changes, --respect-enter-play-mode-settings, --rerun-failed, --log-stack-traces. Drop them to list the tests, or drop --list-only to run the tests."));
            Assert.That(service.ListCallCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies requests that a run refuses are refused for a list with the same reason.
        /// </summary>
        [TestCase(TestFilterType.regex, "[", 600, "Unterminated [] set")]
        [TestCase(TestFilterType.all, "", 0, "--timeout-seconds")]
        public async Task ExecuteAsync_WithARequestARunRefuses_ReturnsTheSameReason(
            TestFilterType filterType,
            string filterValue,
            int timeoutSeconds,
            string expectedMessagePart)
        {
            JObject answer = await ListAsync(
                new RunTestsSchema
                {
                    FilterType = filterType,
                    FilterValue = filterValue,
                    TimeoutSeconds = timeoutSeconds
                },
                Jump);

            Assert.That((bool)answer["Success"], Is.False);
            Assert.That((string)answer["Message"], Does.Contain(expectedMessagePart));
        }

        /// <summary>
        /// Verifies the caller's timeout bounds the wait, and a list that never arrives is a failure, not an
        /// empty project.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenUnityGivesNoList_FailsAndNamesTheTimeout()
        {
            StubListingService service = new StubListingService(RunTestsUnfilteredTestListResult.NotRetrieved());

            JObject answer = await ListWithAsync(service, new RunTestsSchema { TimeoutSeconds = 30 });

            Assert.That(service.LastTimeout, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That((string)answer["Status"], Is.EqualTo("ExecutionFailed"));
            Assert.That((string)answer["Message"], Does.Contain("within 30 seconds"));
            Assert.That((string)answer["Message"], Does.Contain("--timeout-seconds"));
        }

        /// <summary>
        /// Verifies a list that cannot be written is a failure that names the path.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenTheFileCannotBeWritten_FailsAndNamesTheDirectory()
        {
            File.WriteAllText(_directory, "a file where the directory belongs");
            try
            {
                JObject answer = await ListAsync(new RunTestsSchema(), Jump);

                Assert.That((bool)answer["Success"], Is.False);
                Assert.That((string)answer["Message"], Does.Contain(_directory));
            }
            finally
            {
                File.Delete(_directory);
            }
        }

        /// <summary>
        /// Verifies a request with affected classes lists their tests only, and says how many tests there are.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAffectedClasses_ListsTheirTests()
        {
            JObject answer = await ListAsync(
                new RunTestsSchema { AffectedClasses = new[] { "Game.Tests.PlayerTests, Game.Tests" } },
                Jump,
                Land,
                Spawn);

            Assert.That((string)answer["Status"], Is.EqualTo("Listed"));
            Assert.That(Values(answer["TestNames"]), Is.EqualTo(new[] { Jump.FullName, Land.FullName }));
            Assert.That((int)answer["AffectedTests"]["SelectedCount"], Is.EqualTo(2));
            Assert.That((int)answer["AffectedTests"]["TotalCount"], Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies a change that can affect no test is an answer of its own, not a filter that matched nothing.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithNoAffectedTest_SaysSo()
        {
            JObject answer = await ListAsync(new RunTestsSchema { AffectedClasses = Array.Empty<string>() }, Jump);

            Assert.That((bool)answer["Success"], Is.True);
            Assert.That((string)answer["Status"], Is.EqualTo("NothingAffected"));
            Assert.That((string)answer["Message"], Is.EqualTo("The change can affect no EditMode test."));
            Assert.That((int)answer["AffectedTests"]["TotalCount"], Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies a mode with nothing but explicit tests is not taken for one without tests.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAffectedClassesAndOnlyExplicitTests_ReportsNothingAffected()
        {
            JObject answer = await ListAsync(
                new RunTestsSchema { AffectedClasses = new[] { "Game.Tests.PlayerTests, Example.Tests" } },
                RunTestsListedTestFactory.InFixture("Game.Tests.PlayerTests.Manual", isExplicit: true));

            Assert.That((string)answer["Status"], Is.EqualTo("NothingAffected"));
        }

        /// <summary>
        /// Verifies a project without tests is reported as such, also for affected classes.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WithAffectedClassesInAProjectWithoutTests_ReportsThatThereAreNone()
        {
            JObject answer = await ListAsync(new RunTestsSchema { AffectedClasses = Array.Empty<string>() });

            Assert.That((string)answer["Status"], Is.EqualTo("NoTestsFound"));
        }

        private Task<JObject> ListAsync(RunTestsSchema parameters, params RunTestsListedTest[] tests)
        {
            return ListWithAsync(
                new StubListingService(RunTestsUnfilteredTestListResult.Success(tests)),
                parameters);
        }

        private async Task<JObject> ListWithAsync(StubListingService service, RunTestsSchema parameters)
        {
            parameters.ListOnly = true;
            RunTestsListUseCase useCase = new RunTestsListUseCase(
                new TestFilterCreationService(),
                service,
                new RunTestsListFileStore(_directory));
            RunTestsListResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);
            return JObject.Parse(
                JsonConvert.SerializeObject(
                    response,
                    Formatting.None,
                    UnityCliLoopJsonResponseSerializerSettings.Settings));
        }

        private static string[] Values(JToken array)
        {
            return array.Values<string>().ToArray();
        }

        private static RunTestsListedTest CreateTest(
            string fullName,
            string assembly,
            string[] categories,
            bool isExplicit = false,
            bool isIgnored = false,
            string[] suiteCategories = null)
        {
            string fixture = fullName.Split('(')[0];
            fixture = fixture.Substring(0, fixture.LastIndexOf('.'));
            return new RunTestsListedTest(
                fullName,
                assembly,
                categories,
                suiteCategories ?? Array.Empty<string>(),
                isExplicit,
                isIgnored,
                new[] { assembly + ".dll", fixture },
                new[] { fixture + ", " + assembly },
                fixture);
        }

        /// <summary>
        /// Lists the given tests and fails the test when anything asks it to run them.
        /// </summary>
        private sealed class StubListingService : TestExecutionService
        {
            private readonly RunTestsUnfilteredTestListResult _result;

            public int ListCallCount { get; private set; }

            public TimeSpan LastTimeout { get; private set; }

            public StubListingService(RunTestsUnfilteredTestListResult result)
            {
                _result = result;
            }

            public override bool IsTestFrameworkAvailable => true;

            public override Task<SerializableTestResult> ExecutePlayModeTestAsync(
                TestExecutionFilter filter,
                CancellationToken ct,
                RunTestsPlayModeRunOptions options)
            {
                throw new InvalidOperationException("Listing must not run tests.");
            }

            public override Task<SerializableTestResult> ExecuteEditModeTestAsync(
                TestExecutionFilter filter,
                CancellationToken ct)
            {
                throw new InvalidOperationException("Listing must not run tests.");
            }

            internal override Task<RunTestsUnfilteredTestListResult> RetrieveUnfilteredTestListAsync(
                UnityCliLoopTestMode testMode,
                TimeSpan timeout,
                CancellationToken ct)
            {
                ListCallCount++;
                LastTimeout = timeout;
                return Task.FromResult(_result);
            }
        }
    }
}
