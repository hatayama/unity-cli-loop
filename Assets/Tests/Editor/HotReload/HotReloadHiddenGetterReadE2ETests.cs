using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// End-to-end coverage of closures that call a getter without naming it: an indexer after a
    /// null check, and the property a nested initializer fills. A getter only the declaring type
    /// may call has to refuse the edit, since applying it fails when the closure runs.
    /// </summary>
    public sealed class HotReloadHiddenGetterReadE2ETests
    {
        private const string FixtureFileName = "HotReloadHiddenGetterReadFixtures.cs";

        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        /// <summary>
        /// What: a closure reading a private indexer after a null check is skipped, and the
        /// compiled body keeps running.
        /// </summary>
        [Test]
        public async Task Run_ClosureReadingAHiddenIndexerAfterANullCheck_IsSkipped()
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync("7101", "7102");

            HotReloadHiddenGetterReadHost host = new HotReloadHiddenGetterReadHost();
            AssertKind(result, "ReadHiddenIndexer", HotReloadMethodOutcomeKind.Skipped);
            Assert.That(host.ReadHiddenIndexer(host), Is.EqualTo(7102));
        }

        /// <summary>
        /// What: a closure reading a public indexer after a null check is patched and runs the
        /// edited body.
        /// </summary>
        [Test]
        public async Task Run_ClosureReadingAnOpenIndexerAfterANullCheck_IsPatched()
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync("7211", "7212");

            HotReloadHiddenGetterReadHost host = new HotReloadHiddenGetterReadHost();
            AssertKind(result, "ReadOpenIndexer", HotReloadMethodOutcomeKind.Patched);
            Assert.That(host.ReadOpenIndexer(host), Is.EqualTo(7216));
        }

        /// <summary>
        /// What: a closure whose nested initializer fills what a private getter returns is
        /// skipped, and the compiled body keeps running.
        /// </summary>
        [TestCase("FillHiddenPart", 7301)]
        [TestCase("FillHiddenItems", 7501)]
        [TestCase("FillHiddenIndexedPart", 7601)]
        public async Task Run_ClosureFillingWhatAHiddenGetterReturns_IsSkipped(string methodName, int compiled)
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(compiled.ToString(), (compiled + 1).ToString());

            AssertKind(result, methodName, HotReloadMethodOutcomeKind.Skipped);
            Assert.That(Call(methodName), Is.EqualTo(compiled));
        }

        /// <summary>
        /// What: a closure whose nested initializer fills what a public getter returns is patched
        /// and runs the edited body.
        /// </summary>
        [TestCase("FillOpenPart", 7401, 7402)]
        [TestCase("FillOpenPartBesideAHiddenRead", 7701, 7704)]
        public async Task Run_ClosureFillingWhatAnOpenGetterReturns_IsPatched(string methodName, int compiled, int edited)
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(compiled.ToString(), (compiled + 1).ToString());

            AssertKind(result, methodName, HotReloadMethodOutcomeKind.Patched);
            Assert.That(Call(methodName), Is.EqualTo(edited));
        }

        private static int Call(string methodName)
        {
            HotReloadHiddenGetterReadHost host = new HotReloadHiddenGetterReadHost();
            return (int)typeof(HotReloadHiddenGetterReadHost).GetMethod(methodName).Invoke(host, null);
        }

        private static async Task<HotReloadOrchestratorResult> RunEditedFixtureAsync(
            string originalToken,
            string editedToken)
        {
            string fixturePath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", FixtureFileName));
            string onDisk = File.ReadAllText(fixturePath);
            string edited = onDisk.Replace(originalToken, editedToken);
            Assert.That(edited, Is.Not.EqualTo(onDisk), "Precondition: the token must be in the fixture.");
            string editedPath = HotReloadTestSourceWriter.WriteEditedSource("HiddenGetterReadE2E.cs", edited);
            return await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { fixturePath },
                editedPath,
                CancellationToken.None);
        }

        private static void AssertKind(
            HotReloadOrchestratorResult result,
            string methodName,
            HotReloadMethodOutcomeKind expected)
        {
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method.Contains("." + methodName + "("))
                {
                    Assert.That(outcome.Kind, Is.EqualTo(expected), outcome.Method + ": " + outcome.Reason);
                    return;
                }
            }

            Assert.Fail("No row for " + methodName + ".");
        }
    }
}
