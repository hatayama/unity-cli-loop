using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// End-to-end coverage for members the edited source no longer has: hot reload cannot take them
    /// out, and those the game goes on calling keep the file from being live.
    /// </summary>
    public sealed class HotReloadRemovedMethodE2ETests
    {
        private const string FixtureFileName = "HotReloadRemovedMethodFixtures.cs";
        private const string FixtureType = "io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadRemovedMethodFixture";
        private const string StillCalled = "Removed methods the game goes on calling until 'uloop compile': ";
        private const string NotCalledYet = "Added Unity messages not invoked until 'uloop compile': ";
        private const string NoLongerCalled =
            "Removed members stay present in the compiled assembly until 'uloop compile'; edited bodies no longer call them: ";

        private const string UnityMessage =
            "        private void Start()\n        {\n            Starts++;\n        }\n";
        private const string Override =
            "        public override int Rank()\n        {\n            return 2;\n        }\n";
        private const string Ordinary =
            "        public int Unused()\n        {\n            return 4;\n        }\n";
        private const string StaticNamedLikeAMessage =
            "        private static void Reset()\n        {\n        }\n";
        private const string PlainNamedLikeAMessage =
            "        public void Update()\n        {\n            Updates++;\n        }\n";
        private const string OverridingProperty = "        public override int Level => 2;\n";
        private const string OrdinaryProperty = "        public int Score => 3;\n";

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
        /// What: a removed Unity message and a removed override are named as methods the game goes on
        /// calling, in a warning and among the edits of the file that wait for a compile, and not
        /// among the members that are merely still present.
        /// </summary>
        [TestCase(UnityMessage, "Start()")]
        [TestCase(Override, "Rank()")]
        public async Task Run_WhenAMethodTheGameCallsIsRemoved_SaysThatItIsStillCalled(string removed, string label)
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(removed, string.Empty);

            string expected = StillCalled + FixtureType + "." + label + ".";
            Assert.That(result.Files.Single().UnappliedEdits, Is.EqualTo(new[] { expected }));
            Assert.That(result.Warnings, Has.Member(expected));
            Assert.That(result.Warnings, Has.None.StartsWith(NoLongerCalled));
        }

        /// <summary>
        /// What: a removed method only the project's own code can call is no edit that waits for a
        /// compile, also when it is named like a Unity message but static or on a plain class.
        /// </summary>
        [TestCase(Ordinary, "Unused")]
        [TestCase(StaticNamedLikeAMessage, "Reset")]
        [TestCase(PlainNamedLikeAMessage, "Update")]
        public async Task Run_WhenAMethodOnlyTheProjectCallsIsRemoved_OnlyWarns(string removed, string name)
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(removed, string.Empty);

            Assert.That(result.Files.Single().UnappliedEdits, Is.Empty);
            Assert.That(result.Warnings, Has.Member(NoLongerCalled + name + "."));
        }

        /// <summary>
        /// What: with several methods removed at once each is named in the warning that is true for it.
        /// </summary>
        [Test]
        public async Task Run_WhenSeveralMethodsAreRemoved_TellsThemApart()
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(
                Override, string.Empty,
                Ordinary, string.Empty,
                UnityMessage, string.Empty);

            Assert.That(
                result.Files.Single().UnappliedEdits,
                Is.EqualTo(new[] { StillCalled + FixtureType + ".Rank(), " + FixtureType + ".Start()." }));
            Assert.That(result.Warnings, Has.Member(NoLongerCalled + "Unused."));
        }

        /// <summary>
        /// What: a run on the unchanged source still knows that the game calls the removed method.
        /// </summary>
        [Test]
        public async Task Run_WhenTheSourceIsUnchanged_StillSaysThatTheRemovedMethodIsCalled()
        {
            HotReloadOrchestratorResult first = await RunEditedFixtureAsync(UnityMessage, string.Empty);
            HotReloadOrchestratorResult second = await RunEditedFixtureAsync(UnityMessage, string.Empty);

            Assert.That(first.Files.Single().UnappliedEdits, Is.Not.Empty);
            Assert.That(second.Files.Single().UnappliedEdits, Is.EqualTo(first.Files.Single().UnappliedEdits));
        }

        /// <summary>
        /// What: a Unity message made a coroutine waits for a compile on both sides: Unity goes on
        /// calling the old one and does not call the new one.
        /// </summary>
        [Test]
        public async Task Run_WhenAUnityMessageGetsAnotherReturnType_NamesTheOldAndTheNewOne()
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(
                UnityMessage,
                "        private System.Collections.IEnumerator Start()\n        {\n            yield break;\n        }\n");

            Assert.That(
                result.Files.Single().UnappliedEdits,
                Is.EqualTo(new[]
                {
                    StillCalled + FixtureType + ".Start().",
                    NotCalledYet + FixtureType + ".Start()"
                }));
        }

        /// <summary>
        /// What: an override replaced by a method of the same name that overrides nothing is still called
        /// through the base class, although the new method of the source is none.
        /// </summary>
        [Test]
        public async Task Run_WhenAnOverrideBecomesAMethodThatHidesIt_SaysThatTheOldOneIsStillCalled()
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(
                Override,
                "        public new string Rank()\n        {\n            return \"two\";\n        }\n");

            Assert.That(result.Files.Single().UnappliedEdits, Has.Member(StillCalled + FixtureType + ".Rank()."));
        }

        /// <summary>
        /// What: a Unity message whose new version is not applied, because compiled code of another file
        /// calls the old one, has the row of that as its only reason: nothing of it was removed.
        /// </summary>
        [Test]
        public async Task Run_WhenTheNewVersionOfAUnityMessageIsNotApplied_DoesNotCallTheOldOneRemoved()
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(
                "        public void LateUpdate()\n        {\n            Starts--;\n        }\n",
                "        public int LateUpdate()\n        {\n            return Starts--;\n        }\n");

            Assert.That(
                result.Methods.Where(method => method.Kind == HotReloadMethodOutcomeKind.Skipped).Select(method => method.Reason),
                Has.Exactly(1).StartsWith("The return type of"));
            Assert.That(result.Files.Single().UnappliedEdits, Is.Empty);
            Assert.That(result.Warnings, Has.None.StartsWith(StillCalled));
            Assert.That(result.Warnings, Has.None.StartsWith(NoLongerCalled));
        }

        /// <summary>
        /// What: a removed override of a property is an edit that waits for a compile, as the compiled
        /// code goes on reading it through the base class, while an ordinary one is only warned about.
        /// </summary>
        [TestCase(OverridingProperty, "Level", true)]
        [TestCase(OrdinaryProperty, "Score", false)]
        public async Task Run_WhenAPropertyIsRemoved_OnlyAnOverrideWaitsForACompile(string removed, string name, bool waits)
        {
            HotReloadOrchestratorResult result = await RunEditedFixtureAsync(removed, string.Empty);

            string warning = "Compiled property '" + FixtureType + "." + name
                + "' was removed or redeclared as a different member kind in the edited source; the compiled member stays until 'uloop compile'.";
            Assert.That(result.Warnings, Has.Member(warning));
            Assert.That(
                result.Files.Single().UnappliedEdits,
                Is.EqualTo(waits ? new[] { warning } : Array.Empty<string>()));
        }

        // Never run: the compiled call is what the run has to find.
        private static void CallFromAFileTheRunsDoNotEdit(HotReloadRemovedMethodFixture fixture)
        {
            fixture.LateUpdate();
        }

        // Why pairs of strings: the replacements run in order, and each must find its text in the
        // fixture, so a typo fails the precondition instead of editing nothing.
        private static async Task<HotReloadOrchestratorResult> RunEditedFixtureAsync(params string[] replacements)
        {
            string fixturePath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", FixtureFileName));
            string edited = File.ReadAllText(fixturePath).Replace("\r\n", "\n");
            for (int index = 0; index < replacements.Length; index += 2)
            {
                Assert.That(edited.Contains(replacements[index]), "Precondition: the fixture must contain " + replacements[index]);
                edited = edited.Replace(replacements[index], replacements[index + 1]);
            }

            return await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { fixturePath },
                HotReloadTestSourceWriter.WriteEditedSource("RemovedMethodE2E.cs", edited),
                CancellationToken.None);
        }
    }
}
