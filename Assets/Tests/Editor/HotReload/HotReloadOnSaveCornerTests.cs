using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Reload on save where two things happen at once: Play Mode ends or a compile starts under a
    /// look, a command comes while something fails, and what is left over from before.
    /// </summary>
    public sealed class HotReloadOnSaveCornerTests
    {
        private const string Player = "Assets/Player.cs";
        private const string Enemy = "Assets/Enemy.cs";
        private const string AnyTool = "screenshot";
        private const string Reason = "It is broken.";

        private HotReloadOnSaveFakeHost _host;
        private HotReloadOnSave _onSave;

        [SetUp]
        public void SetUp()
        {
            _host = new HotReloadOnSaveFakeHost();
            _onSave = new HotReloadOnSave(_host);
            // The state every test starts from: the first look has found nothing saved.
            UpdateFor(0.3);
        }

        /// <summary>
        /// Verifies that the very command that waited for a save names it as not live when hot reload
        /// refused it, although no look follows while that command runs.
        /// </summary>
        [Test]
        public void TakeReport_ForTheCommandThatWaited_NamesTheRefusedScript()
        {
            _host.Refuse("broken", Reason);
            _host.IsInUse = true;
            _host.Save(Player, "broken");

            Task live = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            UpdateUntilCompleted(live);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.NotLive.Single().File, Is.EqualTo(Player));
            Assert.That(report.NotLive.Single().Reason, Is.EqualTo(Reason));
        }

        /// <summary>
        /// Verifies that a command goes on when the look it waits for fails, and says so, instead of
        /// waiting for a later look.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenItsLookFails_CompletesAndSaysSo()
        {
            _host.NextLookFailure = new IOException("The disk is gone.");

            Task live = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            UpdateFor(0.02);

            Assert.That(live.IsCompleted, Is.True);
            Assert.That(_onSave.TakeReport(AnyTool).Message, Does.Contain("The disk is gone."));
        }

        /// <summary>
        /// Verifies that a command does not wait for a compile that starts while it waits for a look.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenUnityStartsToCompileMeanwhile_Completes()
        {
            _host.HoldsLooks = true;
            UpdateFor(0.2);
            Task live = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);

            _host.IsCompiling = true;
            _host.FinishLook();
            UpdateFor(0.02);

            Assert.That(live.IsCompleted, Is.True);
        }

        /// <summary>
        /// Verifies that what a look finds is not brought live any more when Play Mode has ended
        /// before the look did.
        /// </summary>
        [Test]
        public void Tick_WhenPlayModeEndsDuringALook_StartsNoReload()
        {
            _host.HoldsLooks = true;
            _host.Save(Player, "v1");
            UpdateFor(0.3);

            _host.IsPlaying = false;
            _host.FinishLook();
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.Empty);
        }

        /// <summary>
        /// Verifies that a command that has gone leaves nothing behind that makes later saves skip the
        /// moment of quiet, which would tear the files of one save apart.
        /// </summary>
        [Test]
        public void Tick_AfterACommandHasGone_BringsFilesSavedTogetherLiveInOneReload()
        {
            UpdateUntilCompleted(_onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None));
            _host.Save(Player, "v1");
            UpdateFor(0.05);
            _host.Save(Enemy, "v1");

            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Enemy + " " + Player }));
        }

        /// <summary>
        /// Verifies that a script saved a while ago waits for another one that was written just now.
        /// </summary>
        [Test]
        public void Tick_WhenOnlySomeFilesAreQuiet_WaitsForTheOthers()
        {
            _host.IsInUse = true;
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.Save(Enemy, "v1");
            _host.IsInUse = false;

            UpdateFor(0.03);
            Assert.That(_host.Reloads, Is.Empty);

            UpdateFor(1);
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Enemy + " " + Player }));
        }

        /// <summary>
        /// Verifies that a reload Unity was not ready for is tried again at a slow pace, because each
        /// try costs a whole reload.
        /// </summary>
        [Test]
        public void Tick_WhileUnityIsNotReadyForTheReload_TriesTwiceASecondAtMost()
        {
            _host.RefusesAsNotReady = true;
            _host.Save(Player, "v1");
            UpdateFor(0.3);
            int reloadsBefore = _host.Reloads.Count;

            UpdateFor(2);

            Assert.That(_host.Reloads.Count - reloadsBefore, Is.InRange(1, 4));
        }

        /// <summary>
        /// Verifies that the Console names a script again when a later save of it was refused for the
        /// same reason, since the reader has changed it meanwhile.
        /// </summary>
        [Test]
        public void Tick_WhenALaterSaveIsRefusedForTheSameReason_WarnsAgain()
        {
            _host.Refuse("broken", Reason);
            _host.Refuse("still broken", Reason);
            _host.Save(Player, "broken");
            UpdateFor(1);

            _host.Save(Player, "still broken");
            UpdateFor(1);

            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(2));
        }

        /// <summary>
        /// Verifies that the end of Play Mode takes back the advice to compile, and that the next Play
        /// Mode gives it anew when it is still due.
        /// </summary>
        [Test]
        public void Tick_WhenVeryManyScriptsAreChangedInTheNextPlayModeToo_WarnsAgain()
        {
            for (int index = 0; index < HotReloadOnSave.MaxFilesPerReload + 1; index++)
            {
                _host.Save("Assets/File" + index + ".cs", "v1");
            }

            UpdateFor(1);

            _host.IsPlaying = false;
            Assert.That(_onSave.Describe().Message, Is.Empty);

            _host.IsPlaying = true;
            UpdateFor(1);
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(2));
        }

        /// <summary>
        /// Verifies that no command of the next Play Mode is told what went live in the one before.
        /// </summary>
        [Test]
        public void TakeReport_InTheNextPlayMode_SaysNothingOfTheOneBefore()
        {
            _host.NextWarnings = new[] { "A warning." };
            _host.Save(Player, "v1");
            UpdateFor(1);

            _host.IsPlaying = false;
            UpdateFor(0.1);
            _host.RemoveFromLooks(Player);
            _host.IsPlaying = true;
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool), Is.Null);
        }

        /// <summary>
        /// Verifies that a script that went live twice since the last response is named once.
        /// </summary>
        [Test]
        public void TakeReport_WhenAScriptWentLiveTwice_NamesItOnce()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.Save(Player, "v2");
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool).Applied, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that warnings do not pile up without limit while nobody sends a command, and that
        /// the latest ones are kept.
        /// </summary>
        [Test]
        public void TakeReport_AfterManyReloadsWithWarnings_KeepsTheLatest()
        {
            const int Reloads = 30;
            for (int index = 0; index < Reloads; index++)
            {
                _host.NextWarnings = new[] { "Warning " + index };
                _host.Save(Player, "v" + index);
                UpdateFor(0.5);
            }

            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.Warnings, Has.Length.LessThan(Reloads));
            Assert.That(report.Warnings.Last(), Is.EqualTo("Warning " + (Reloads - 1)));
        }

        /// <summary>
        /// Verifies that a reload somebody asks for outside Play Mode is not taken over: no later
        /// command may say that its files are not live, because saves do not go live by themselves there.
        /// </summary>
        [Test]
        public void RecordRequestedReload_OutsidePlayMode_SaysNothing()
        {
            _host.IsPlaying = false;

            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.NotLive(Player, "v1", Reason) },
                Array.Empty<string>(),
                isEditorNotReady: false));

            Assert.That(_onSave.TakeReport(AnyTool), Is.Null);
            Assert.That(_onSave.Describe().NotLive, Is.Empty);
        }

        /// <summary>
        /// Verifies that what a reload somebody asked for brought live is not said a second time as if
        /// a save had done it: the response of that reload has said it.
        /// </summary>
        [Test]
        public void RecordRequestedReload_IsNoReloadOnSave()
        {
            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.Applied(Player, "v1") },
                new[] { "A warning." },
                isEditorNotReady: false));

            Assert.That(_onSave.TakeReport(AnyTool), Is.Null);
            Assert.That(_onSave.Describe().LastReload, Is.Null);
        }

        /// <summary>
        /// Verifies that the changes of a reload somebody asks for right after Play Mode stay, even
        /// when nothing has noticed the end of Play Mode before.
        /// </summary>
        [Test]
        public void ExpectRequestedReload_AsTheFirstCallAfterPlayMode_HoldsAutoRefreshForItsChanges()
        {
            _host.IsPlaying = false;

            _onSave.ExpectRequestedReload();

            Assert.That(_onSave.HoldsAutoRefresh(hasActiveChanges: true), Is.True);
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

        // Stops with the update that lets the command go, which is when its code runs.
        private void UpdateUntilCompleted(Task command)
        {
            const int MaxUpdates = 100;
            for (int index = 0; index < MaxUpdates && !command.IsCompleted; index++)
            {
                UpdateFor(0.01);
            }

            Assert.That(command.IsCompleted, Is.True, "the command must not wait for longer");
        }
    }
}
