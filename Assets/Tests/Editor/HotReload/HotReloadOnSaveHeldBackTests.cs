using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Reload on save when hot reload refuses one script and therefore applies none of its assembly,
    /// so that the edits of the others are not live although nothing is wrong with them.
    /// </summary>
    public sealed class HotReloadOnSaveHeldBackTests
    {
        private const string Broken = "Assets/Broken.cs";
        private const string Enemy = "Assets/Enemy.cs";
        private const string Player = "Assets/Player.cs";
        private const string AnyTool = "screenshot";
        private const string Reason = "It is broken.";

        private HotReloadOnSaveFakeHost _host;
        private HotReloadOnSave _onSave;

        [SetUp]
        public void SetUp()
        {
            _host = new HotReloadOnSaveFakeHost { RefusesTogether = true };
            _host.Refuse("broken", Reason);
            _onSave = new HotReloadOnSave(_host);
            // The state every test starts from: the first look has found nothing saved.
            UpdateFor(0.3);
        }

        /// <summary>
        /// Verifies that a script saved together with one hot reload refuses goes live with that very
        /// save, by a second reload without the refused one, and that both together count as the
        /// reload of the save.
        /// </summary>
        [Test]
        public void Tick_WhenOneOfTwoSavedScriptsIsRefused_BringsTheOtherLive()
        {
            _host.Save(Broken, "broken");
            _host.Save(Player, "v1");

            UpdateFor(1);
            HotReloadOnSaveLastReload last = _onSave.Describe().LastReload;
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Broken + " " + Player, Player }));
            Assert.That(report.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(report.NotLive.Single().File, Is.EqualTo(Broken));
            Assert.That(report.NotLive.Single().Reason, Is.EqualTo(Reason));
            Assert.That(last.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(last.NotLive, Is.EqualTo(new[] { Broken }));
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1), "only the broken one is worth a warning");
        }

        /// <summary>
        /// Verifies that a command waits for the second reload too, as the edit it was sent after goes
        /// live only with that one.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenAScriptIsHeldBack_WaitsUntilItIsLive()
        {
            _host.HoldsReloads = true;
            _host.Save(Broken, "broken");
            _host.Save(Player, "v1");
            Task live = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);

            UpdateFor(0.02);
            _host.FinishReload();
            UpdateFor(0.02);
            Assert.That(live.IsCompleted, Is.False);
            Assert.That(_host.Reloads.Last(), Is.EqualTo(Player));

            _host.FinishReload();
            UpdateFor(0.02);
            Assert.That(live.IsCompleted, Is.True);
        }

        /// <summary>
        /// Verifies that the scripts are reloaded once more when the second reload refuses another one of
        /// them, and that every warning of the three reloads is said once.
        /// </summary>
        [Test]
        public void Tick_WhenTheSecondReloadRefusesAnother_GoesOnWithoutThatOneToo()
        {
            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.NotLive(Broken, null, Reason),
                    HotReloadOnSaveOutcome.HeldBack(Enemy, null, HotReloadOnSaveFakeHost.HeldBackReason),
                    HotReloadOnSaveOutcome.HeldBack(Player, null, HotReloadOnSaveFakeHost.HeldBackReason)
                },
                new[] { "Both say this.", "The first says this." },
                isEditorNotReady: false);
            _host.NextWarnings = new[] { "Both say this.", "The second says this." };
            _host.Save(Broken, "v1");
            _host.Save(Enemy, "broken");
            _host.Save(Player, "v1");

            UpdateFor(1);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(
                _host.Reloads,
                Is.EqualTo(new[] { Broken + " " + Enemy + " " + Player, Enemy + " " + Player, Player }));
            Assert.That(report.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(report.NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Broken, Enemy }));
            Assert.That(
                report.Warnings,
                Is.EqualTo(new[] { "Both say this.", "The first says this.", "The second says this." }));
        }

        /// <summary>
        /// Verifies that a script held back for one the reload took along by itself goes live too: the
        /// second reload is told to leave that one out, as it would refuse it again otherwise.
        /// </summary>
        [Test]
        public void Tick_WhenAScriptTheReloadTookAlongIsRefused_BringsTheSavedOneLiveWithoutIt()
        {
            _host.NextRun = RunOf(
                HotReloadOnSaveOutcome.HeldBack(Player, "v1", "It waits."),
                HotReloadOnSaveOutcome.NotLive(Broken, "broken", Reason));
            _host.Save(Player, "v1");

            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Player }));
            Assert.That(_host.LeftOut, Is.EqualTo(new[] { string.Empty, Broken }));
            Assert.That(_onSave.TakeReport(AnyTool).Applied, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that nothing is reloaded a second time when no script is named as refused, as the
        /// next reload would be the same one again: the held back script is named as not live and is
        /// tried again together with the next save.
        /// </summary>
        [Test]
        public void Tick_WhenNoRefusedScriptIsNamed_WaitsForTheNextSave()
        {
            _host.NextRun = RunOf(HotReloadOnSaveOutcome.HeldBack(Player, null, "It waits."));
            _host.Save(Player, "v1");
            UpdateFor(1);
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Single().Reason, Is.EqualTo("It waits."));

            _host.Save(Enemy, "v1");
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Enemy + " " + Player }));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive, Is.Empty);
        }

        /// <summary>
        /// Verifies that a script the second reload takes along and refuses is left out of the third one
        /// without a word about it: it can be missing just what the first refused script declares, and
        /// what it had live stays live.
        /// </summary>
        [Test]
        public void Tick_WhenTheSecondReloadRefusesAScriptItTookAlong_LeavesThatOneOutWithoutAWord()
        {
            _host.HoldsReloads = true;
            _host.Save(Broken, "broken");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.NextRun = RunOf(
                HotReloadOnSaveOutcome.HeldBack(Player, "v1", "It waits."),
                HotReloadOnSaveOutcome.NotLive(Enemy, "v1", "It calls a method of the broken one."));
            _host.FinishReload();
            UpdateFor(0.02);
            _host.HoldsReloads = false;
            _host.FinishReload();
            UpdateFor(1);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Broken + " " + Player, Player, Player }));
            Assert.That(_host.LeftOut, Is.EqualTo(new[] { string.Empty, Broken, Broken + " " + Enemy }));
            Assert.That(report.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(report.NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Broken }));
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1), "only the broken one is worth a warning");
        }

        /// <summary>
        /// Verifies that a script a reload took along unchanged stays live when hot reload held it back
        /// for the saved one: nothing has changed for it.
        /// </summary>
        [Test]
        public void Tick_WhenAScriptThatWasTakenAlongIsHeldBack_LeavesItAsItIs()
        {
            _host.Save(Enemy, "v1");
            UpdateFor(1);
            _host.NextRun = RunOf(
                HotReloadOnSaveOutcome.NotLive(Player, "v1", Reason),
                HotReloadOnSaveOutcome.HeldBack(Enemy, "v1", "It waits."));

            _host.Save(Player, "v1");
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Player }));
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Enemy, Player }));
        }

        /// <summary>
        /// Verifies that what the first reload said about a script stays when the second one takes it
        /// along and leaves it as it was: the reason of a refused one it holds back, and that a live one
        /// was applied.
        /// </summary>
        [Test]
        public void Tick_WhenTheSecondReloadLeavesAScriptAsItWas_KeepsWhatTheFirstSaid()
        {
            const string Live = "Assets/Live.cs";
            _host.HoldsReloads = true;
            _host.NextRun = RunOf(
                HotReloadOnSaveOutcome.NotLive(Broken, "broken", Reason),
                HotReloadOnSaveOutcome.Applied(Live, "v1"),
                HotReloadOnSaveOutcome.HeldBack(Player, "v1", "It waits."));
            _host.Save(Broken, "broken");
            _host.Save(Live, "v1");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.NextRun = RunOf(
                HotReloadOnSaveOutcome.HeldBack(Broken, "broken", "It waits."),
                HotReloadOnSaveOutcome.NothingToApply(Live, "v1"),
                HotReloadOnSaveOutcome.NotLive(Player, "v1", "It is broken too."));
            _host.FinishReload();
            UpdateFor(0.02);
            _host.HoldsReloads = false;
            _host.FinishReload();
            UpdateFor(1);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Broken + " " + Live + " " + Player, Player }));
            Assert.That(report.Applied, Is.EqualTo(new[] { Live }));
            Assert.That(
                report.NotLive.Select(edit => edit.File + ": " + edit.Reason),
                Is.EqualTo(new[] { Broken + ": " + Reason, Player + ": It is broken too." }));
        }

        /// <summary>
        /// Verifies that what the second reload finds live is taken along from now on, as after a first one:
        /// a script it was given and one it took along, in which there is nothing to apply any more.
        /// </summary>
        [Test]
        public void Tick_WhenTheSecondReloadBringsScriptsLive_TakesThemAlongFromNowOn()
        {
            const string Fields = "Assets/Fields.cs";
            _host.HoldsReloads = true;
            _host.NextRun = RunOf(
                HotReloadOnSaveOutcome.NotLive(Broken, "broken", Reason),
                HotReloadOnSaveOutcome.HeldBack(Player, "v1", "It waits."),
                HotReloadOnSaveOutcome.HeldBack(Fields, "fields", "It waits."));
            _host.Save(Broken, "broken");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.NextRun = RunOf(
                HotReloadOnSaveOutcome.Applied(Player, "v1"),
                HotReloadOnSaveOutcome.NothingToApply(Fields, "fields"));
            _host.FinishReload();
            UpdateFor(0.02);
            Assert.That(_host.TakenAlong, Is.Empty);
            _host.HoldsReloads = false;
            _host.FinishReload();
            UpdateFor(1);

            Assert.That(_host.TakenAlong, Is.EqualTo(new[] { Player + " v1", Fields + " fields" }));
        }

        /// <summary>
        /// Verifies that no second reload starts when Play Mode ends during the first one.
        /// </summary>
        [Test]
        public void Tick_WhenPlayModeEndsDuringTheFirstReload_StartsNoSecondOne()
        {
            _host.HoldsReloads = true;
            _host.Save(Broken, "broken");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.IsPlaying = false;
            _host.FinishReload();
            UpdateFor(1);

            Assert.That(_host.Reloads, Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Verifies that everything is tried again when Unity was not ready for the second reload, as
        /// nothing has decided about the held back script yet.
        /// </summary>
        [Test]
        public void Tick_WhenUnityIsNotReadyForTheSecondReload_TriesEverythingAgain()
        {
            _host.HoldsReloads = true;
            _host.Save(Broken, "broken");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.HoldsReloads = false;
            _host.RefusesAsNotReady = true;
            _host.FinishReload();
            UpdateFor(0.1);
            _host.RefusesAsNotReady = false;
            UpdateFor(2);

            Assert.That(
                _host.Reloads,
                Is.EqualTo(new[] { Broken + " " + Player, Player, Broken + " " + Player, Player }));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Single().File, Is.EqualTo(Broken));
        }

        /// <summary>
        /// Verifies that what the first reload brought live, refused and warned about is reported although
        /// Unity was not ready for the second one, as no later reload says any of it again, and that only
        /// the held back script is still to come. What the second one warned about comes with the reload
        /// that makes up for it.
        /// </summary>
        [Test]
        public void Tick_WhenUnityIsNotReadyForTheSecondReload_ReportsWhatTheFirstDid()
        {
            const string Live = "Assets/Live.cs";
            _host.HoldsReloads = true;
            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.NotLive(Broken, "broken", Reason),
                    HotReloadOnSaveOutcome.Applied(Live, "v1"),
                    HotReloadOnSaveOutcome.HeldBack(Player, "v1", "It waits.")
                },
                new[] { "The first says this." },
                isEditorNotReady: false);
            _host.Save(Broken, "broken");
            _host.Save(Live, "v1");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.HoldsReloads = false;
            _host.RefusesAsNotReady = true;
            _host.NextWarnings = new[] { "The second says this." };
            _host.FinishReload();
            UpdateFor(0.1);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.Applied, Is.EqualTo(new[] { Live }));
            Assert.That(report.NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Broken }));
            Assert.That(report.Warnings, Is.EqualTo(new[] { "The first says this." }));

            _host.RefusesAsNotReady = false;
            UpdateFor(2);
            Assert.That(_onSave.TakeReport(AnyTool).Applied, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that what has happened in each of the two reloads is said, also when Unity was not ready
        /// for the second one and it decided nothing: no later reload says it.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void Tick_WhenSomethingHappensInBothReloads_SaysAllOfIt(bool isReadyForTheSecond)
        {
            _host.HoldsReloads = true;
            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.NotLive(Broken, "broken", Reason),
                    HotReloadOnSaveOutcome.HeldBack(Player, "v1", "It waits.")
                },
                Array.Empty<string>(),
                isEditorNotReady: false,
                new[] { "It happened in the first." });
            _host.Save(Broken, "broken");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.HoldsReloads = false;
            _host.RefusesAsNotReady = !isReadyForTheSecond;
            _host.NextOneTimeWarnings = new[] { "It happened in the second." };
            _host.FinishReload();
            UpdateFor(0.1);

            Assert.That(
                _onSave.TakeReport(AnyTool).Warnings,
                Is.EqualTo(new[] { "It happened in the first.", "It happened in the second." }));
        }

        private static HotReloadOnSaveRun RunOf(params HotReloadOnSaveOutcome[] outcomes)
        {
            return new HotReloadOnSaveRun(outcomes, Array.Empty<string>(), isEditorNotReady: false);
        }

        // Lets the Editor update a hundred times a second for this long.
        private void UpdateFor(double seconds)
        {
            const double UpdateSeconds = 0.01;
            int updates = (int)Math.Round(seconds / UpdateSeconds);
            for (int index = 0; index < updates; index++)
            {
                _host.Pass(UpdateSeconds);
                _onSave.Tick();
            }
        }
    }
}
