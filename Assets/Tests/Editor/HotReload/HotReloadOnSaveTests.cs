using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Reload on save as the Editor and the commands see it: when a saved script goes live, what is
    /// tried again and what is not, and what a command waits for and says.
    /// </summary>
    public sealed class HotReloadOnSaveTests
    {
        private const string Player = "Assets/Player.cs";
        private const string Enemy = "Assets/Enemy.cs";
        private const string Weapon = "Assets/Weapon.cs";
        private const string AnyTool = "screenshot";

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
        /// Verifies that a saved script goes live without a command, and only once.
        /// </summary>
        [Test]
        public void Tick_WhenAScriptIsSaved_BringsItLiveOnce()
        {
            _host.Save(Player, "v1");

            UpdateFor(2);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that a script waits until nothing was written for a moment, so that the files of
        /// one save go live in one reload.
        /// </summary>
        [Test]
        public void Tick_WhenFilesAreSavedTogether_BringsThemLiveInOneReload()
        {
            _host.Save(Player, "v1");
            UpdateFor(0.05);
            _host.Save(Enemy, "v1");

            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Enemy + " " + Player }));
        }

        /// <summary>
        /// Verifies that a write time in the future, which never gets old, does not keep a save from
        /// going live once the file stays the same.
        /// </summary>
        [Test]
        public void Tick_WhenTheWriteTimeLiesInTheFuture_StillBringsTheScriptLive()
        {
            _host.SaveInTheFuture(Player, "v1");

            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that taking an edit back is a save like any other, although the script then
        /// holds what Unity compiled.
        /// </summary>
        [Test]
        public void Tick_WhenAReloadedEditIsTakenBack_ReloadsAgain()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.UndoReloadedEdit(Player, HotReloadOnSaveFakeHost.CompiledContent);

            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Player }));
        }

        /// <summary>
        /// Verifies that content hot reload refused is not tried again by itself, and that the
        /// Console says once that the game goes on with the code from before.
        /// </summary>
        [Test]
        public void Tick_WhenHotReloadRefusesAnEdit_TriesItOnceAndWarnsOnce()
        {
            _host.Refuse("broken", "CS1002: ; expected");
            _host.Save(Player, "broken");

            UpdateFor(3);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1));
            Assert.That(_host.ConsoleWarnings[0], Does.Contain(Player).And.Contains("CS1002: ; expected"));
        }

        /// <summary>
        /// Verifies that a refused edit is tried again together with the next save, because the
        /// other file may be what it was missing, and that the Console does not repeat its reason.
        /// </summary>
        [Test]
        public void Tick_WhenAnotherScriptIsSavedAfterARefusal_TriesBothTogether()
        {
            _host.Refuse("calls new method", "CS0117: no such method");
            _host.Save(Player, "calls new method");
            UpdateFor(1);
            _host.Save(Enemy, "new method");

            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Enemy + " " + Player }));
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Verifies that a refused edit is forgotten once the script holds its compiled content
        /// again, so nothing is said about it any more.
        /// </summary>
        [Test]
        public void Tick_WhenARefusedEditIsTakenBack_SaysNothingAboutItAnyMore()
        {
            _host.Refuse("broken", "CS1002: ; expected");
            _host.Save(Player, "broken");
            UpdateFor(1);
            _host.RemoveFromLooks(Player);

            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool), Is.Null);
        }

        /// <summary>
        /// Verifies that a reload Unity refused because it was compiling is made up for without
        /// another save, and that it does not count as the last reload.
        /// </summary>
        [Test]
        public void Tick_WhenUnityWasNotReady_TriesTheSameEditAgain()
        {
            _host.RefusesAsNotReady = true;
            _host.Save(Player, "v1");
            UpdateFor(0.3);
            Assert.That(_host.Reloads.Count, Is.EqualTo(1), "Precondition: Unity has refused one.");
            Assert.That(_onSave.Describe().LastReload, Is.Null);
            _host.RefusesAsNotReady = false;

            UpdateFor(2);

            Assert.That(_host.Reloads.Count, Is.GreaterThan(1));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive, Is.Empty);
            Assert.That(_host.ConsoleWarnings, Is.Empty);
        }

        /// <summary>
        /// Verifies that the scripts Unity was ready for are reported as live at once, and that only the
        /// others are tried again without being called refused.
        /// </summary>
        [Test]
        public void Tick_WhenUnityWasReadyForAPartOnly_ReportsThatPartAndTriesTheRestAgain()
        {
            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.Applied(Enemy, null),
                    HotReloadOnSaveOutcome.NotLive(Player, null, "Unity is compiling.")
                },
                new[] { "Said once." },
                isEditorNotReady: true);
            _host.Save(Enemy, "v1");
            _host.Save(Player, "v1");

            UpdateFor(0.35);
            SavedEditsReport first = _onSave.TakeReport(AnyTool);
            UpdateFor(2);
            SavedEditsReport second = _onSave.TakeReport(AnyTool);

            Assert.That(first.Applied, Is.EqualTo(new[] { Enemy }));
            Assert.That(first.NotLive, Is.Empty);
            Assert.That(first.Warnings, Is.EqualTo(new[] { "Said once." }));
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Enemy + " " + Player, Player }));
            Assert.That(second.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(_host.ConsoleWarnings, Is.Empty);
        }

        /// <summary>
        /// Verifies that a mass change is not applied, that the Console says so once, and that the
        /// edits go live once few enough are left.
        /// </summary>
        [Test]
        public void Tick_WhenVeryManyScriptsChangeAtOnce_AdvisesACompileInstead()
        {
            for (int index = 0; index < HotReloadOnSave.MaxFilesPerReload + 1; index++)
            {
                _host.Save("Assets/File" + index + ".cs", "v1");
            }

            UpdateFor(2);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(_host.Reloads, Is.Empty);
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1));
            Assert.That(report.Message, Does.Contain("uloop compile"));

            _host.RemoveFromLooks("Assets/File0.cs");
            UpdateFor(1);

            Assert.That(_host.Reloads, Has.Count.EqualTo(1));
            Assert.That(_onSave.TakeReport(AnyTool).Message, Is.Empty);
        }

        /// <summary>
        /// Verifies that nothing is looked at while the mode is off, outside Play Mode, and while the
        /// project has the hot-reload tool disabled.
        /// </summary>
        [TestCase(false, true, true)]
        [TestCase(true, false, true)]
        [TestCase(true, true, false)]
        public void Tick_WhenInactive_LooksAtNothing(bool isOn, bool isPlaying, bool isToolEnabled)
        {
            _host.IsOn = isOn;
            _host.IsPlaying = isPlaying;
            _host.IsToolEnabled = isToolEnabled;
            int looksBefore = _host.LookCount;
            _host.Save(Player, "v1");

            UpdateFor(5);

            Assert.That(_host.LookCount, Is.EqualTo(looksBefore));
            Assert.That(_host.Reloads, Is.Empty);
            Assert.That(_onSave.Describe().IsActive, Is.False);
        }

        /// <summary>
        /// Verifies that the Play Mode a test run started keeps its code to its end, even after the
        /// run itself has ended, and that the next Play Mode reloads on save again.
        /// </summary>
        [Test]
        public void Tick_InThePlayModeOfATestRun_LooksAtNothing()
        {
            _host.IsPlaying = false;
            UpdateFor(0.1);
            _host.HasTestRun = true;
            _host.IsPlaying = true;
            int questionsBefore = _host.TestRunQuestions;
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.HasTestRun = false;
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.Empty);
            Assert.That(_host.TestRunQuestions, Is.EqualTo(questionsBefore + 1), "asked once per Play Mode");

            _host.IsPlaying = false;
            UpdateFor(0.1);
            _host.IsPlaying = true;
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that switching the mode on in Play Mode is kept with the project and brings live
        /// what was saved before, like a save made then.
        /// </summary>
        [Test]
        public void Switch_WhenTurnedOnInPlayMode_BringsEarlierSavesLive()
        {
            _onSave.Switch(isOn: false);
            _host.Save(Player, "v1");
            UpdateFor(1);
            Assert.That(_host.Reloads, Is.Empty);

            HotReloadOnSaveState state = _onSave.Switch(isOn: true);
            UpdateFor(1);

            Assert.That(_host.IsOn, Is.True);
            Assert.That(state.IsOn, Is.True);
            Assert.That(state.IsActive, Is.True);
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that the state tells a mode that is on and waits for Play Mode from one that is
        /// off.
        /// </summary>
        [Test]
        public void Switch_OutsidePlayMode_IsOnButNotActive()
        {
            _host.IsPlaying = false;

            HotReloadOnSaveState state = _onSave.Switch(isOn: true);

            Assert.That(state.IsOn, Is.True);
            Assert.That(state.IsActive, Is.False);
        }

        /// <summary>
        /// Verifies that the code does not change by itself while a command or a recording is going
        /// on, and that the save goes live right after it.
        /// </summary>
        [Test]
        public void Tick_WhileTheEditorIsInUse_WaitsUntilItIsFree()
        {
            _host.IsInUse = true;
            _host.Save(Player, "v1");
            UpdateFor(5);
            Assert.That(_host.Reloads, Is.Empty);

            _host.IsInUse = false;
            UpdateFor(0.02);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that looks rest nine times as long as they take, so that they never cost more
        /// than a tenth of one core, however many scripts a project has.
        /// </summary>
        [Test]
        public void Tick_WhenALookTakesLong_RestsInProportion()
        {
            _host.LookSeconds = 1;
            int looksBefore = _host.LookCount;
            while (_host.LookCount == looksBefore)
            {
                UpdateFor(0.01);
            }

            looksBefore = _host.LookCount;
            UpdateFor(8.9);
            int looksWhileResting = _host.LookCount - looksBefore;
            UpdateFor(0.2);

            Assert.That(looksWhileResting, Is.Zero);
            Assert.That(_host.LookCount, Is.EqualTo(looksBefore + 1));
        }

        /// <summary>
        /// Verifies that a command runs only after the edit saved just before it is live, without
        /// waiting for the moment of quiet a save needs otherwise.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenAScriptWasJustSaved_CompletesAfterItsReload()
        {
            _host.HoldsReloads = true;
            _host.IsInUse = true;
            _host.Save(Player, "v1");

            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            _onSave.Tick();
            _onSave.Tick();

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(waiting.IsCompleted, Is.False);

            _host.FinishReload();
            _onSave.Tick();

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        /// <summary>
        /// Verifies that a command waits for one look only when nothing was saved.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenNothingWasSaved_CompletesAfterOneLook()
        {
            _host.IsInUse = true;
            int looksBefore = _host.LookCount;

            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            _onSave.Tick();

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_host.LookCount, Is.EqualTo(looksBefore + 1));
        }

        /// <summary>
        /// Verifies that a reload that says nothing about a script it was given counts as a refusal
        /// of it, so that it is reported and not repeated with every look.
        /// </summary>
        [Test]
        public void Tick_WhenAReloadLeavesAScriptOut_ReportsItOnceAndStops()
        {
            _host.NextRun = new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.Applied(Enemy, null) },
                Array.Empty<string>(),
                isEditorNotReady: false);
            _host.Save(Player, "v1");
            _host.Save(Enemy, "v1");

            UpdateFor(3);

            Assert.That(_host.Reloads, Has.Count.EqualTo(1));
            Assert.That(_host.Failures, Has.Count.EqualTo(1));
            Assert.That(_onSave.Describe().NotLive.Select(entry => entry.File), Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that a script whose earlier change a failed reload took off again is tried once
        /// more, because the game runs its previous code although nobody saved it.
        /// </summary>
        [Test]
        public void Tick_WhenAReloadTakesAnotherScriptOff_BringsThatOneBack()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.NotLive(Enemy, null, "Does not compile."),
                    HotReloadOnSaveOutcome.NotLive(Player, null, "Taken off with the other one.")
                },
                Array.Empty<string>(),
                isEditorNotReady: false);
            _host.Refuse("broken", "Does not compile.");
            _host.Save(Enemy, "broken");

            UpdateFor(3);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Enemy, Enemy + " " + Player }));
            Assert.That(_onSave.Describe().NotLive.Select(entry => entry.File), Is.EqualTo(new[] { Enemy }));
        }

        /// <summary>
        /// Verifies that a look that was under way when the command came does not answer for it,
        /// because it may have passed the script before the save.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenALookIsUnderWay_LooksOnceMore()
        {
            _host.HoldsLooks = true;
            UpdateFor(0.3);
            int looksBefore = _host.LookCount;

            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            _host.FinishLook();
            _onSave.Tick();

            Assert.That(waiting.IsCompleted, Is.False);
            Assert.That(_host.LookCount, Is.EqualTo(looksBefore + 1));

            _host.FinishLook();
            _onSave.Tick();

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        /// <summary>
        /// Verifies that a command that comes during an automatic reload waits for it and then
        /// looks again, because a script can have been saved after that reload began.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_DuringAReload_WaitsForItAndLooksAgain()
        {
            _host.HoldsReloads = true;
            _host.Save(Player, "v1");
            UpdateFor(0.3);
            _host.IsInUse = true;

            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            _host.Save(Enemy, "v1");
            _host.FinishReload();
            _onSave.Tick();
            _onSave.Tick();

            Assert.That(waiting.IsCompleted, Is.False);
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Enemy }));

            _host.FinishReload();
            _onSave.Tick();

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        /// <summary>
        /// Verifies that hot-reload and compile, which read the saved scripts themselves, only wait
        /// for a reload that is under way.
        /// </summary>
        [TestCase("hot-reload")]
        [TestCase("compile")]
        public void BringSavedEditsLive_ForAToolThatReadsTheScriptsItself_WaitsOnlyForARunningReload(string toolName)
        {
            _host.HoldsReloads = true;
            _host.Save(Player, "v1");
            UpdateFor(0.3);
            _host.IsInUse = true;
            _host.Save(Enemy, "v1");

            Task waiting = _onSave.BringSavedEditsLiveAsync(toolName, CancellationToken.None);
            bool waitedForTheReload = !waiting.IsCompleted;
            _host.FinishReload();
            _onSave.Tick();

            Assert.That(waitedForTheReload, Is.True);
            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(
                _onSave.BringSavedEditsLiveAsync(toolName, CancellationToken.None).IsCompleted,
                Is.True);
        }

        /// <summary>
        /// Verifies that the command that ends a recording does not change the code in the last
        /// moment of it, while any other command during the recording gets the saved edit.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_ForTheToolWhoseRecordingGoesOn_ChangesNothing()
        {
            _host.IsInUse = true;
            _host.ToolWithOpenSession = "record-video";
            _host.Save(Player, "v1");

            Task ending = _onSave.BringSavedEditsLiveAsync("record-video", CancellationToken.None);
            UpdateFor(1);

            Assert.That(ending.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_host.Reloads, Is.Empty);

            _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            UpdateFor(0.1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that a command waits for nothing while saves do not go live by themselves.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenInactive_CompletesAtOnce()
        {
            _host.IsOn = false;
            int looksBefore = _host.LookCount;

            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_host.LookCount, Is.EqualTo(looksBefore));
        }

        /// <summary>
        /// Verifies that a command does not wait for a compile, under which hot reload refuses to
        /// work.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhileUnityCompiles_CompletesAtOnce()
        {
            _host.IsCompiling = true;

            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        /// <summary>
        /// Verifies that a response says that saved edits have to wait while Unity compiles, and for
        /// what, although no look can tell whether there are any, and that the next look ends that.
        /// </summary>
        [TestCase(false, "until that is done")]
        [TestCase(true, "until Play Mode ends")]
        public void TakeReport_WhileUnityCompiles_SaysThatSavedEditsWait(bool isHeld, string expected)
        {
            _host.IsCompiling = true;
            _host.IsCompileHeldUntilPlayModeEnds = isHeld;
            _host.Save(Player, "v1");
            _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);

            SavedEditsReport during = _onSave.TakeReport(AnyTool);
            UpdateFor(1);
            string statusDuring = _onSave.Describe().Message;
            _host.IsCompiling = false;
            _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            UpdateFor(0.1);
            SavedEditsReport afterwards = _onSave.TakeReport(AnyTool);

            Assert.That(during.Message, Does.Contain(expected));
            Assert.That(statusDuring, Is.EqualTo(during.Message));
            Assert.That(_host.ConsoleWarnings, Is.Empty);
            Assert.That(afterwards.Message, Is.Empty);
            Assert.That(afterwards.Applied, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that the response of a command says that its saved edit is not live when Unity
        /// began to compile before the reload could take it.
        /// </summary>
        [Test]
        public void TakeReport_WhenUnityWasNotReadyForTheReload_SaysThatSavedEditsWait()
        {
            _host.RefusesAsNotReady = true;
            _host.Save(Player, "v1");

            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            UpdateFor(0.1);

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_onSave.TakeReport(AnyTool).Message, Does.Contain("compiling or importing"));
        }

        /// <summary>
        /// Verifies that leaving Play Mode lets a waiting command go on, because nothing is brought
        /// live any more.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenPlayModeEndsMeanwhile_Completes()
        {
            _host.HoldsLooks = true;
            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            _host.IsPlaying = false;
            _host.FinishLook();

            _onSave.Tick();

            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_host.Reloads, Is.Empty);
        }

        /// <summary>
        /// Verifies that a command goes on waiting for a running reload when saves stop to go live by
        /// themselves meanwhile: a requested reload or a compile would otherwise work beside it.
        /// </summary>
        [TestCase("hot-reload", true)]
        [TestCase("hot-reload", false)]
        [TestCase("compile", false)]
        [TestCase(AnyTool, true)]
        public void BringSavedEditsLive_WhenTheModeEndsDuringAReload_WaitsForThatReload(string toolName, bool endsWithPlayMode)
        {
            _host.HoldsReloads = true;
            _host.Save(Player, "v1");
            UpdateFor(0.3);
            _host.IsInUse = true;
            Task waiting = _onSave.BringSavedEditsLiveAsync(toolName, CancellationToken.None);
            _host.IsPlaying = !endsWithPlayMode;
            _host.IsOn = endsWithPlayMode;

            UpdateFor(0.1);
            bool waitedForTheReload = !waiting.IsCompleted;
            _host.FinishReload();
            _onSave.Tick();

            Assert.That(waitedForTheReload, Is.True);
            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that cancelling a command ends its wait but not the reload, whose result the
        /// next response still names.
        /// </summary>
        [Test]
        public void BringSavedEditsLive_WhenCancelled_EndsTheWaitOnly()
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            _host.HoldsReloads = true;
            _host.Save(Player, "v1");
            Task waiting = _onSave.BringSavedEditsLiveAsync(AnyTool, cancellation.Token);
            _onSave.Tick();

            cancellation.Cancel();
            Assert.That(waiting.Status, Is.EqualTo(TaskStatus.Canceled));

            _host.FinishReload();
            _onSave.Tick();

            Assert.That(_onSave.TakeReport(AnyTool).Applied, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that a response names the scripts that went live and the warnings of their
        /// reload once.
        /// </summary>
        [Test]
        public void TakeReport_AfterAReload_NamesTheScriptsAndWarningsOnce()
        {
            _host.NextWarnings = new[] { "Awake has run already." };
            _host.Save(Player, "v1");
            UpdateFor(1);

            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(report.Warnings, Is.EqualTo(new[] { "Awake has run already." }));
            Assert.That(_onSave.TakeReport(AnyTool), Is.Null);
        }

        /// <summary>
        /// Verifies that every response names an edit that is not live until it is.
        /// </summary>
        [Test]
        public void TakeReport_WhileAnEditIsNotLive_NamesItEveryTime()
        {
            _host.Refuse("broken", "CS1002: ; expected");
            _host.Save(Player, "broken");
            UpdateFor(1);

            _onSave.TakeReport(AnyTool);
            SavedEditsReport second = _onSave.TakeReport(AnyTool);

            Assert.That(second.NotLive.Single().File, Is.EqualTo(Player));
            Assert.That(second.NotLive.Single().Reason, Is.EqualTo("CS1002: ; expected"));

            _host.Save(Player, "fixed");
            UpdateFor(1);
            SavedEditsReport third = _onSave.TakeReport(AnyTool);

            Assert.That(third.NotLive, Is.Empty);
            Assert.That(third.Applied, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that a warning every reload repeats, such as one on a field added long ago, is
        /// said again only after a reload without it.
        /// </summary>
        [Test]
        public void TakeReport_WhenTheNextReloadRepeatsAWarning_SaysItOnce()
        {
            string[][] warningsOfReloads = { new[] { "kept" }, new[] { "kept", "new" }, new string[0], new[] { "kept" } };
            List<string> said = new List<string>();
            for (int index = 0; index < warningsOfReloads.Length; index++)
            {
                _host.NextWarnings = warningsOfReloads[index];
                _host.Save(Player, "v" + index);
                UpdateFor(1);
                said.Add(string.Join(" ", _onSave.TakeReport(AnyTool).Warnings));
            }

            Assert.That(said, Is.EqualTo(new[] { "kept", "new", string.Empty, "kept" }));
        }

        /// <summary>
        /// Verifies that a script is not named as live and as not live in one response when its last
        /// save was refused.
        /// </summary>
        [Test]
        public void TakeReport_WhenALaterSaveWasRefused_NamesTheScriptAsNotLiveOnly()
        {
            _host.Refuse("broken", "CS1002: ; expected");
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.Save(Player, "broken");
            UpdateFor(1);

            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.Applied, Is.Empty);
            Assert.That(report.NotLive.Single().File, Is.EqualTo(Player));
        }

        /// <summary>
        /// Verifies that hot-reload and compile do not repeat which edits are not live, which their
        /// own responses say, but still name what went live before them.
        /// </summary>
        [Test]
        public void TakeReport_ForHotReload_LeavesOutWhatIsNotLive()
        {
            _host.Refuse("broken", "CS1002: ; expected");
            _host.Save(Player, "broken");
            _host.Save(Enemy, "v1");
            UpdateFor(1);

            SavedEditsReport report = _onSave.TakeReport("hot-reload");

            Assert.That(report.Applied, Is.EqualTo(new[] { Enemy }));
            Assert.That(report.NotLive, Is.Empty);
        }

        /// <summary>
        /// Verifies that a long reason and a long list are cut in responses, which carry them every
        /// time, and that the total is still named.
        /// </summary>
        [Test]
        public void TakeReport_WhenMuchIsNotLive_StaysShort()
        {
            _host.Refuse("broken", new string('x', 2000) + "\nsecond line");
            for (int index = 0; index < 30; index++)
            {
                _host.Save("Assets/File" + index + ".cs", "broken");
            }

            UpdateFor(1);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.NotLive.Length, Is.LessThan(30));
            Assert.That(report.NotLiveTotal, Is.EqualTo(30));
            Assert.That(report.NotLive[0].Reason.Length, Is.LessThan(500));
            Assert.That(report.NotLive[0].Reason, Does.Not.Contain("\n"));
        }

        /// <summary>
        /// Verifies that nothing from the last Play Mode is said or remembered after it: Unity
        /// compiles the scripts then.
        /// </summary>
        [Test]
        public void TakeReport_AfterPlayMode_SaysNothing()
        {
            _host.Refuse("broken", "CS1002: ; expected");
            _host.Save(Player, "broken");
            UpdateFor(1);

            _host.IsPlaying = false;
            UpdateFor(0.1);

            Assert.That(_onSave.TakeReport(AnyTool), Is.Null);

            _host.IsPlaying = true;
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Player }));
        }

        /// <summary>
        /// Verifies that a look that fails does not stop later ones, and that a response says that
        /// saves may have been missed until one succeeds.
        /// </summary>
        [Test]
        public void Tick_WhenALookFails_SaysSoAndLooksAgain()
        {
            _host.NextLookFailure = new UnauthorizedAccessException("no access");
            UpdateFor(0.15);
            string messageAfterFailure = _onSave.TakeReport(AnyTool).Message;
            _host.Save(Player, "v1");

            UpdateFor(1);

            Assert.That(messageAfterFailure, Does.Contain("no access"));
            Assert.That(_host.Failures, Has.Count.EqualTo(1));
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(_onSave.TakeReport(AnyTool).Message, Is.Empty);
        }

        /// <summary>
        /// Verifies that looks that fail rest in proportion too, so that a cause that lasts does not
        /// keep the Editor busy with failing.
        /// </summary>
        [Test]
        public void Tick_WhenALookFailsAfterALongTime_RestsInProportion()
        {
            _host.HoldsLooks = true;
            UpdateFor(0.3);
            int looksBefore = _host.LookCount;
            UpdateFor(1);
            _host.FailLook(new UnauthorizedAccessException("no access"));

            UpdateFor(8.9);
            int looksWhileResting = _host.LookCount - looksBefore;
            UpdateFor(4);

            Assert.That(looksWhileResting, Is.Zero);
            Assert.That(_host.LookCount, Is.EqualTo(looksBefore + 1));
        }

        /// <summary>
        /// Verifies that a mass change is still announced in the Console when the look before it
        /// failed.
        /// </summary>
        [Test]
        public void Tick_WhenVeryManyScriptsChangeAfterAFailedLook_StillWarns()
        {
            for (int index = 0; index < HotReloadOnSave.MaxFilesPerReload + 1; index++)
            {
                _host.Save("Assets/File" + index + ".cs", "v1");
            }

            _host.NextLookFailure = new UnauthorizedAccessException("no access");

            UpdateFor(3);

            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Verifies that a reload that breaks down counts as a refusal of its scripts, so that it is
        /// reported and not repeated for ever.
        /// </summary>
        [Test]
        public void Tick_WhenAReloadBreaksDown_ReportsItOnceAndStops()
        {
            _host.NextReloadFailure = new InvalidOperationException("worker is gone");
            _host.Save(Player, "v1");

            UpdateFor(3);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(_host.Failures, Has.Count.EqualTo(1));
            Assert.That(report.NotLive.Single().Reason, Does.Contain("worker is gone"));
        }

        /// <summary>
        /// Verifies that a script the reload took along unchanged is not reported as a save that went
        /// live, while one that lost its changes that way is reported.
        /// </summary>
        [Test]
        public void TakeReport_WhenAReloadTookOtherScriptsAlong_NamesThemOnlyWhenTheyAreNotLive()
        {
            _host.Save(Enemy, "e1");
            _host.Save(Weapon, "w1");
            UpdateFor(1);
            _onSave.TakeReport(AnyTool);

            _host.Save(Player, "v1");
            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.Applied(Player, "v1"),
                    HotReloadOnSaveOutcome.Applied(Enemy, "e1"),
                    HotReloadOnSaveOutcome.NotLive(Weapon, "w1", "It does not fit any more.")
                },
                Array.Empty<string>(),
                isEditorNotReady: false);

            UpdateFor(1);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(report.Applied, Is.EqualTo(new[] { Player }));
            Assert.That(report.NotLive.Select(edit => edit.File), Is.EqualTo(new[] { Weapon }));
            Assert.That(_onSave.Describe().LastReload.Applied, Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that content a requested hot-reload has read is not reloaded a second time by
        /// itself, whether that reload took it or refused it.
        /// </summary>
        [Test]
        public void RecordRequestedReload_WhenItReadTheSavedContent_IsNotRepeated()
        {
            _host.IsInUse = true;
            _host.Save(Player, "v1");
            _host.Save(Enemy, "broken");

            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.Applied(Player, "v1"),
                    HotReloadOnSaveOutcome.NotLive(Enemy, "broken", "CS1002: ; expected")
                },
                Array.Empty<string>(),
                isEditorNotReady: false));
            _host.IsInUse = false;
            UpdateFor(1);
            SavedEditsReport report = _onSave.TakeReport(AnyTool);

            Assert.That(_host.Reloads, Is.Empty);
            Assert.That(_host.ConsoleWarnings, Is.Empty);
            Assert.That(report.Applied, Is.Empty, "a requested reload has its own response");
            Assert.That(report.NotLive.Single().File, Is.EqualTo(Enemy));
        }

        /// <summary>
        /// Verifies that a script that is live is taken along from now on, whoever asked for the reload and
        /// also when there was nothing to apply in it, but neither a refused one nor one whose content the
        /// reload did not read.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void Reload_WhenAScriptIsLive_TakesItAlongFromNowOn(bool isRequested)
        {
            HotReloadOnSaveRun run = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.Applied(Player, "v1"),
                    HotReloadOnSaveOutcome.NothingToApply(Enemy, "fields"),
                    HotReloadOnSaveOutcome.NothingToApply("Assets/Unread.cs", null),
                    HotReloadOnSaveOutcome.NotLive(Weapon, "broken", "CS1002: ; expected")
                },
                Array.Empty<string>(),
                isEditorNotReady: false);
            _host.Save(Player, "v1");
            _host.Save(Enemy, "fields");
            _host.Save(Weapon, "broken");

            if (isRequested)
            {
                _onSave.RecordRequestedReload(run);
            }
            else
            {
                _host.NextRun = run;
            }

            UpdateFor(1);

            Assert.That(_host.Reloads, Has.Count.EqualTo(isRequested ? 0 : 1));
            Assert.That(_host.TakenAlong, Is.EqualTo(new[] { Player + " v1", Enemy + " fields" }));
        }

        /// <summary>
        /// Verifies that a script that is back at what Unity compiled is taken along from now on too: only
        /// beside it does hot reload find out that another script still uses what is gone from it.
        /// </summary>
        [Test]
        public void Reload_WhenAScriptIsBackAtItsCompiledContent_TakesItAlongFromNowOn()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.TakenAlong.Clear();

            _host.NextRun = new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.Applied(Player, HotReloadOnSaveFakeHost.CompiledContent) },
                Array.Empty<string>(),
                isEditorNotReady: false);
            _host.UndoReloadedEdit(Player, HotReloadOnSaveFakeHost.CompiledContent);
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Player }));
            Assert.That(_host.TakenAlong, Is.EqualTo(new[] { Player + " " + HotReloadOnSaveFakeHost.CompiledContent }));
        }

        /// <summary>
        /// Verifies that a script the looks go on naming as back at what Unity compiled, as they do while a
        /// new type of it is still live, is not reloaded again because another reload has read it.
        /// </summary>
        [Test]
        public void Tick_WhenAReloadTakesAScriptAlongThatIsBackAtItsCompiledContent_DoesNotReloadItAgain()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.UndoReloadedEdit(Player, HotReloadOnSaveFakeHost.CompiledContent);
            UpdateFor(1);

            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.Applied(Enemy, "v1"),
                    HotReloadOnSaveOutcome.NothingToApply(Player, HotReloadOnSaveFakeHost.CompiledContent)
                },
                Array.Empty<string>(),
                isEditorNotReady: false);
            _host.Save(Enemy, "v1");
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Player, Enemy }));
        }

        /// <summary>
        /// Verifies that a requested reload that finds a refused script as it was, and therefore does
        /// not say which content it read, neither starts another reload nor repeats the warning.
        /// </summary>
        [Test]
        public void RecordRequestedReload_WhenARefusalIsUnchanged_LeavesItAtThat()
        {
            _host.Refuse("v1", "An initializer needs a compile.");
            _host.Save(Player, "v1");
            UpdateFor(1);

            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.NotLive(Player, null, "An initializer needs a compile.") },
                Array.Empty<string>(),
                isEditorNotReady: false));
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(_host.ConsoleWarnings, Has.Count.EqualTo(1));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Single().File, Is.EqualTo(Player));
        }

        /// <summary>
        /// Verifies that changes --revert-all has taken off stay off until the next save, instead of
        /// coming back a moment later.
        /// </summary>
        [Test]
        public void RecordRevertAll_KeepsTheChangesOffUntilTheNextSave()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);

            _onSave.RecordRevertAll();
            UpdateFor(2);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player }));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive.Single().Reason, Does.Contain("--revert-all"));

            _host.Save(Enemy, "v1");
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Enemy + " " + Player }));
        }

        /// <summary>
        /// Verifies that --revert-all also takes off what was saved right before it and no look has seen
        /// yet: it would otherwise go live after the revert and take the reverted changes along.
        /// </summary>
        [Test]
        public void PrepareRevertAll_WhenAScriptWasJustSaved_BringsThatOneLiveFirst()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);
            _host.IsInUse = true;
            _host.Save(Enemy, "v1");

            Task prepared = _onSave.PrepareRevertAllAsync(CancellationToken.None);
            bool waitedForTheSave = !prepared.IsCompleted;
            _onSave.Tick();
            _onSave.Tick();
            TaskStatus status = prepared.Status;
            _onSave.RecordRevertAll();
            _host.IsInUse = false;
            UpdateFor(2);

            Assert.That(waitedForTheSave, Is.True);
            Assert.That(status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Enemy }));
            Assert.That(
                _onSave.Describe().NotLive.Select(edit => edit.File),
                Is.EqualTo(new[] { Enemy, Player }));
        }

        /// <summary>
        /// Verifies that a save right after --revert-all is a new save, although no look has seen the
        /// scripts in between.
        /// </summary>
        [Test]
        public void RecordRevertAll_WhenAScriptIsSavedRightAfterIt_BringsThatSaveLive()
        {
            _host.Save(Player, "v1");
            UpdateFor(1);

            _onSave.RecordRevertAll();
            _host.Save(Player, "v2");
            UpdateFor(1);

            Assert.That(_host.Reloads, Is.EqualTo(new[] { Player, Player }));
            Assert.That(_onSave.TakeReport(AnyTool).NotLive, Is.Empty);
        }

        /// <summary>
        /// Verifies when Unity has to leave changed scripts alone: always while saves go live by
        /// themselves, and once that is switched off only for changes that a compile would take off.
        /// </summary>
        [Test]
        public void HoldsAutoRefresh_WhileActive_DoesNotDependOnChanges()
        {
            Assert.That(_onSave.HoldsAutoRefresh(hasActiveChanges: false), Is.True);

            _host.IsOn = false;

            Assert.That(_onSave.HoldsAutoRefresh(hasActiveChanges: false), Is.False);
            Assert.That(_onSave.HoldsAutoRefresh(hasActiveChanges: true), Is.True);
        }

        /// <summary>
        /// Verifies that after a Play Mode with reload on save Unity compiles as usual, although the
        /// changes of that Play Mode are still active, until somebody asks for a reload, whose changes
        /// are meant to stay.
        /// </summary>
        [Test]
        public void HoldsAutoRefresh_AfterPlayMode_LeavesTheChangesToTheCompile()
        {
            _host.IsPlaying = false;

            Assert.That(_onSave.HoldsAutoRefresh(hasActiveChanges: true), Is.False);

            _onSave.ExpectRequestedReload();

            Assert.That(_onSave.HoldsAutoRefresh(hasActiveChanges: true), Is.True);
        }

        /// <summary>
        /// Verifies that the state for --status names the last automatic reload and every edit that
        /// is not live, with the full reason.
        /// </summary>
        [Test]
        public void Describe_NamesTheLastReloadAndWhatIsNotLive()
        {
            string reason = new string('x', 2000);
            _host.Refuse("broken", reason);
            _host.Save(Player, "broken");
            _host.Save(Enemy, "v1");
            UpdateFor(0.2);
            _host.Pass(5);

            HotReloadOnSaveState state = _onSave.Describe();

            Assert.That(state.IsActive, Is.True);
            Assert.That(state.LastReload.Applied, Is.EqualTo(new[] { Enemy }));
            Assert.That(state.LastReload.SecondsAgo, Is.EqualTo(5).Within(0.3));
            Assert.That(state.NotLive.Single().File, Is.EqualTo(Player));
            Assert.That(state.NotLive.Single().Reason, Is.EqualTo(reason));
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
