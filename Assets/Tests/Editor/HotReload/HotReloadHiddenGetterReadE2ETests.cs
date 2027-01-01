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
        private const string IndexerReason = "inaccessible indexer access";
        private const string InitializerReason = "filled in an object/collection initializer";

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
        /// What: a closure that calls a getter only the declaring type may call, through an indexer
        /// after a null check or to fill what it returns, is skipped for that use, and the
        /// compiled body keeps running.
        /// </summary>
        [TestCase("ReadHiddenIndexer", 7101, IndexerReason)]
        [TestCase("ReadIndexerWithHiddenGetter", 7151, IndexerReason)]
        [TestCase("FillHiddenPart", 7301, InitializerReason)]
        [TestCase("FillHiddenItems", 7401, InitializerReason)]
        [TestCase("FillHiddenIndexedPart", 7501, InitializerReason)]
        public async Task Run_ClosureCallingAHiddenGetterItDoesNotName_IsSkipped(string methodName, int compiled, string reason)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(methodName, compiled);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(reason));
            Assert.That(Call(methodName), Is.EqualTo(compiled));
        }

        /// <summary>
        /// What: a closure that fills what a public property without a setter returns stays
        /// skipped, although it calls no getter out of reach.
        /// </summary>
        // Why pinned: letting it through has to wait until every use inside the braces is judged.
        [Test]
        public async Task Run_ClosureFillingAPropertyWithoutASetter_StaysSkipped()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync("FillPartWithoutSetter", 7801);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(InitializerReason));
        }

        /// <summary>
        /// What: the same uses with a getter every type may call, and a nested initializer that
        /// fills nothing and so calls no getter, are patched and run the edited body.
        /// </summary>
        [TestCase("ReadOpenIndexer", 7201, 7206)]
        [TestCase("FillHiddenPartWithNothing", 7601, 7602)]
        [TestCase("FillHiddenPartWithNothingFurtherIn", 7651, 7652)]
        [TestCase("FillOpenPartBesideAHiddenRead", 7701, 7706)]
        public async Task Run_ClosureCallingNoHiddenGetter_IsPatched(string methodName, int compiled, int edited)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(methodName, compiled);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(Call(methodName), Is.EqualTo(edited));
        }

        private static int Call(string methodName)
        {
            HotReloadHiddenGetterReadHost host = new HotReloadHiddenGetterReadHost();
            return (int)typeof(HotReloadHiddenGetterReadHost).GetMethod(methodName).Invoke(host, null);
        }

        // Reloads the fixture with the method's token raised by one, and returns the method's row.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(string methodName, int token)
        {
            string fixturePath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", FixtureFileName));
            string onDisk = File.ReadAllText(fixturePath);
            string edited = onDisk.Replace(token.ToString(), (token + 1).ToString());
            Assert.That(edited, Is.Not.EqualTo(onDisk), "Precondition: the token must be in the fixture.");
            string editedPath = HotReloadTestSourceWriter.WriteEditedSource("HiddenGetterReadE2E.cs", edited);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { fixturePath },
                editedPath,
                CancellationToken.None);
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method.Contains("." + methodName + "("))
                {
                    return outcome;
                }
            }

            throw new AssertionException("No row for " + methodName + ".");
        }
    }
}
