using System;
using System.Collections.Generic;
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
        /// Verifies that a warning is said again when the change it is about was taken back and made
        /// again, although no reload came in between: nothing of it was live, so there was none to do.
        /// </summary>
        [Test]
        public void TakeReport_WhenAChangeWithAWarningWasTakenBackAndMadeAgain_SaysItAgain()
        {
            const string Warning = "A field was removed.";
            List<string> said = new List<string>();
            foreach (string content in new[] { "v1", "v2" })
            {
                _host.NextWarnings = new[] { Warning };
                _host.Save(Player, content);
                UpdateFor(1);
                said.AddRange(_onSave.TakeReport(AnyTool).Warnings);
                _host.RemoveFromLooks(Player);
                UpdateFor(1);
            }

            Assert.That(_host.Reloads, Has.Count.EqualTo(2));
            Assert.That(said, Is.EqualTo(new[] { Warning, Warning }));
        }

        /// <summary>
        /// Verifies that a warning the reload of a script taken back has given is not said again with the
        /// next save, although the looks stop naming that script in between: it is about what that very
        /// reload left behind.
        /// </summary>
        [Test]
        public void TakeReport_WhenAScriptTakenBackIsDealtWith_DoesNotRepeatTheWarningOfItsReload()
        {
            const string Warning = "Another script still uses the field.";
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.NextWarnings = new[] { Warning };
            _host.UndoReloadedEdit(Player, HotReloadOnSaveFakeHost.CompiledContent);
            UpdateFor(1);
            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.EqualTo(new[] { Warning }));
            _host.RemoveFromLooks(Player);
            UpdateFor(1);

            _host.NextWarnings = new[] { Warning };
            _host.Save(Enemy, "v1");
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.Empty);
        }

        /// <summary>
        /// Verifies that a warning is said once although every reload takes a script along that nobody has
        /// saved: that no look names it does not mean that somebody took it back.
        /// </summary>
        [Test]
        public void TakeReport_WhenEveryReloadTakesAnUnchangedScriptAlong_RepeatsNoWarning()
        {
            const string Warning = "The value of the field lasts until the next compile.";
            List<string> said = new List<string>();
            foreach (string content in new[] { "v1", "v2" })
            {
                _host.NextRun = new HotReloadOnSaveRun(
                    new[]
                    {
                        HotReloadOnSaveOutcome.Applied(Player, content),
                        HotReloadOnSaveOutcome.NothingToApply(Enemy, HotReloadOnSaveFakeHost.CompiledContent)
                    },
                    new[] { Warning },
                    isEditorNotReady: false);
                _host.Save(Player, content);
                UpdateFor(1);
                said.AddRange(_onSave.TakeReport(AnyTool).Warnings);
            }

            Assert.That(said, Is.EqualTo(new[] { Warning }));
        }

        /// <summary>
        /// Verifies that a warning is not said again when a reload in between did not have it that cannot
        /// tell whether it still holds: one of other scripts only, such as those of another assembly, or one
        /// that was refused.
        /// </summary>
        [TestCase(Enemy, "v2")]
        [TestCase(Player, "broken")]
        public void TakeReport_WhenAReloadInBetweenDidNotReadTheScriptOfAWarning_DoesNotRepeatIt(string path, string content)
        {
            const string Warning = "The value of the field lasts until the next compile.";
            _host.Refuse("broken", Reason);
            _host.NextWarnings = new[] { Warning };
            _host.Save(Player, "v1");
            UpdateFor(1);
            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.EqualTo(new[] { Warning }));
            _host.Save(path, content);
            UpdateFor(1);
            _onSave.TakeReport(AnyTool);

            _host.NextWarnings = new[] { Warning };
            _host.Save(Player, "v3");
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.Empty);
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
        /// Verifies that a command does not wait for a compile that starts while it waits for a look,
        /// and that its response says why saved edits may not be live.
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
            Assert.That(_onSave.TakeReport(AnyTool).Message, Does.Contain("until that is done"));
        }

        /// <summary>
        /// Verifies that a command goes on at once while Unity compiles, also when a look is still under
        /// way.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhileUnityCompilesAndALookGoesOn_CompletesAtOnce()
        {
            _host.HoldsLooks = true;
            UpdateFor(0.2);
            _host.IsCompiling = true;

            Task live = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);

            Assert.That(live.IsCompleted, Is.True);
        }

        /// <summary>
        /// Verifies that nothing looks at the scripts while Unity compiles, and that the looks go on
        /// afterwards.
        /// </summary>
        [Test]
        public void Tick_WhileUnityCompiles_LooksAtNothing()
        {
            _host.IsCompiling = true;
            int looksBefore = _host.LookCount;
            UpdateFor(1);
            Assert.That(_host.LookCount, Is.EqualTo(looksBefore));

            _host.IsCompiling = false;
            UpdateFor(1);
            Assert.That(_host.LookCount, Is.GreaterThan(looksBefore));
        }

        /// <summary>
        /// Verifies that a script that was just saved gets its moment of quiet although a command was
        /// waiting for it, when that command has been cancelled.
        /// </summary>
        [Test]
        public void Tick_WhenTheWaitingCommandIsCancelled_WaitsForTheMomentOfQuiet()
        {
            _host.HoldsLooks = true;
            _host.Save(Player, "v1");
            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            {
                Task live = _onSave.BringSavedEditsLiveAsync(AnyTool, cancellation.Token);

                cancellation.Cancel();
                _host.FinishLook();
                UpdateFor(0.02);

                Assert.That(live.IsCanceled, Is.True);
                Assert.That(_host.Reloads, Is.Empty);
            }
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
        /// Verifies that write times that say nothing, because they lie in the future, do not let one
        /// script go live while another one still changes.
        /// </summary>
        [Test]
        public void Tick_WhenOneOfTheScriptsWithAFutureWriteTimeStillChanges_WaitsForIt()
        {
            _host.SaveInTheFuture(Player, "v1");
            _host.SaveInTheFuture(Enemy, "v1");
            UpdateForOneLook();
            _host.SaveInTheFuture(Enemy, "v2");
            UpdateForOneLook();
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
        /// Verifies that a refused script is tried again when a reload somebody asked for refused it for
        /// another reason, so that the responses give the reason that holds now.
        /// </summary>
        [Test]
        public void RecordRequestedReload_WhenTheReasonOfARefusalChanged_TriesTheScriptAgain()
        {
            _host.Refuse("broken", Reason);
            _host.Save(Player, "broken");
            UpdateFor(1);
            _host.Refuse("broken", "It is broken in another way.");

            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.NotLive(Player, null, "It is broken in another way.") },
                Array.Empty<string>(),
                isEditorNotReady: false));
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Single().Reason, Is.EqualTo("It is broken in another way."));
        }

        /// <summary>
        /// Verifies that a refused script is tried again, once, when another refused one is back at
        /// what Unity compiled: that one can have been what it was refused for, and no save follows.
        /// </summary>
        [Test]
        public void Tick_WhenARefusedScriptIsGone_TriesTheOtherRefusedOnesAgain()
        {
            _host.Refuse("broken", Reason);
            _host.Refuse("needs the other", Reason);
            _host.Save(Enemy, "broken");
            _host.Save(Player, "needs the other");
            UpdateFor(1);
            int warningsBefore = _host.ConsoleWarnings.Count;

            _host.RemoveFromLooks(Enemy);
            UpdateFor(2);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Enemy + " " + Player, Player }));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Single().File, Is.EqualTo(Player));
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(warningsBefore), "the same refusal is no news");
        }

        /// <summary>
        /// Verifies that a refusal of all scripts of a reload, which also names one it took along and nobody
        /// has saved, is tried once and is said of the saved one only: that no look names the other does not
        /// mean that somebody took it back.
        /// </summary>
        [Test]
        public void Tick_WhenAScriptNobodySavedIsRefusedToo_TriesTheSavedOneOnce()
        {
            _host.ReloadsWith = (sources, leftOut) => Task.FromResult(new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.NotLive(Player, "v1", Reason),
                    HotReloadOnSaveOutcome.NotLive(Enemy, HotReloadOnSaveFakeHost.CompiledContent, Reason)
                },
                Array.Empty<string>(),
                isEditorNotReady: false));
            _host.Save(Player, "v1");

            UpdateFor(3);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Player }));
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Verifies that a script whose change was taken back is said to be live by the reload that goes
        /// through it, although an earlier one had taken the change off and was refused all the same, or
        /// Unity was not ready to finish it: nothing of the script is live any more when it is tried again.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void Tick_WhenAReloadTookAChangeOffAndFailed_SaysLaterThatTheScriptIsLive(bool wasUnityNotReady)
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _onSave.TakeReport(AnyTool);

            _host.FindsTakenBackWith = (path, content, secondsSinceWritten) =>
                HotReloadSavedSource.BackAtCompiled(path, content, secondsSinceWritten, hadLiveChange: _host.Reloads.Count < 2);
            _host.NextRun = wasUnityNotReady
                ? new HotReloadOnSaveRun(Array.Empty<HotReloadOnSaveOutcome>(), Array.Empty<string>(), isEditorNotReady: true)
                : RefusalOfPlayerAtItsCompiledContent();
            _host.UndoReloadedEdit(Player, HotReloadOnSaveFakeHost.CompiledContent);
            UpdateFor(0.2);
            Assert.That(_onSave.TakeReport(AnyTool).Applied, Is.Empty);
            _host.Save(Enemy, "v1");
            UpdateFor(1);

            SavedEditsReport report = _onSave.TakeReport(AnyTool);
            Assert.That(report.Applied, Is.EquivalentTo(new[] { Player, Enemy }));
            Assert.That(report.NotLive, Is.Empty);
        }

        /// <summary>
        /// Verifies that --revert-all settles what a refused reload was to take off: a later save of the
        /// script in which there is nothing to apply is not said to be live for it.
        /// </summary>
        [Test]
        public void RecordRevertAll_AfterAScriptTakenBackWasRefused_SettlesItsChange()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.NextRun = RefusalOfPlayerAtItsCompiledContent();
            _host.UndoReloadedEdit(Player, HotReloadOnSaveFakeHost.CompiledContent);
            UpdateFor(1);

            _onSave.RecordRevertAll();
            _host.NextRun = new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.NothingToApply(Player, "with a comment") },
                Array.Empty<string>(),
                isEditorNotReady: false);
            _host.Save(Player, "with a comment");
            UpdateFor(1);

            Assert.That(_host.Reloads, Has.Count.EqualTo(3));
            Assert.That(_onSave.TakeReport(AnyTool), Is.Null);
        }

        /// <summary>
        /// Verifies that --revert-all takes back at once that a script went live, and what there was to
        /// warn about it, and says instead that it is not live.
        /// </summary>
        [Test]
        public void RecordRevertAll_WhenNobodyWasToldWhatWentLive_SaysOnlyThatItIsNotLive()
        {
            _host.NextWarnings = new[] { "The value of the field lasts until the next compile." };
            _host.Save(Player, "v1");
            UpdateFor(1);

            _onSave.RecordRevertAll();
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.Applied, Is.Empty);
            Assert.That(report.Warnings, Is.Empty);
            Assert.That(report.NotLive.Single().File, Is.EqualTo(Player));
        }

        /// <summary>
        /// Verifies that --revert-all does not call a script taken off that holds what Unity compiled:
        /// nothing of it is missing in the game, and nothing comes back with the next save. The looks can go
        /// on naming it, since a new type it brought in stays.
        /// </summary>
        [Test]
        public void RecordRevertAll_WhenAScriptIsBackAtItsCompiledContent_DoesNotCallItTakenOff()
        {
            _host.Save(Player, "v1");
            _host.Save(Enemy, "v1");
            UpdateFor(1);
            _host.UndoReloadedEdit(Player, HotReloadOnSaveFakeHost.CompiledContent);
            UpdateFor(1);

            _onSave.RecordRevertAll();
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Enemy }));
            Assert.That(_host.Reloads, Has.Count.EqualTo(2));
        }

        /// <summary>
        /// Verifies that a script nobody has saved, which a requested reload refused together with a saved
        /// one, does not count as an edit that was taken back when the next look does not name it: the saved
        /// one would then be tried again by itself, which nobody asked for.
        /// </summary>
        [Test]
        public void RecordRequestedReload_WhenAScriptNobodySavedIsRefusedToo_LeavesTheSavedOneAtThat()
        {
            _host.Save(Player, "broken");
            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.NotLive(Player, "broken", Reason),
                    HotReloadOnSaveOutcome.NotLive(Enemy, HotReloadOnSaveFakeHost.CompiledContent, Reason)
                },
                Array.Empty<string>(),
                isEditorNotReady: false));

            UpdateFor(1);

            Assert.That(_host.Reloads, Is.Empty);
            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that the response of a requested hot-reload does not name a script as live by an earlier
        /// save when that very reload has refused it.
        /// </summary>
        [Test]
        public void TakeReport_WhenARequestedReloadRefusedWhatASaveBroughtLive_DoesNotNameItAsLive()
        {
            _host.Save(Player, "v1");
            _host.Save(Enemy, "v1");
            UpdateFor(1);

            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.NotLive(Player, "broken", Reason) },
                Array.Empty<string>(),
                isEditorNotReady: false));

            Assert.That(_onSave.TakeReport("hot-reload").Applied, Is.EqualTo(new[] { Enemy }));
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

        private static HotReloadOnSaveRun RefusalOfPlayerAtItsCompiledContent()
        {
            return new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.NotLive(Player, HotReloadOnSaveFakeHost.CompiledContent, Reason) },
                Array.Empty<string>(),
                isEditorNotReady: false);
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

        // Stops with the update that has taken in what the next look found.
        private void UpdateForOneLook()
        {
            const int MaxUpdates = 100;
            int looksBefore = _host.LookCount;
            for (int index = 0; index < MaxUpdates && _host.LookCount == looksBefore; index++)
            {
                UpdateFor(0.01);
            }

            Assert.That(_host.LookCount, Is.EqualTo(looksBefore + 1));
            UpdateFor(0.01);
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
