using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// When the responses say what the reloads after a save warn about: news at once, and what stays as it
    /// is only once, since a reload warns about everything that was ever changed in a script.
    /// </summary>
    public sealed class HotReloadOnSaveWarningsTests
    {
        private const string Player = "Assets/Player.cs";
        private const string Enemy = "Assets/Enemy.cs";
        private const string AnyTool = "screenshot";
        private const string Reason = "It is broken.";
        private const string Lasting = "The value of the field lasts until the next compile.";
        private const string Event = "The pause point is at another statement now.";

        private HotReloadOnSaveFakeHost _host;
        private HotReloadOnSave _onSave;

        [SetUp]
        public void SetUp()
        {
            _host = new HotReloadOnSaveFakeHost();
            _host.Refuse("broken", Reason);
            _onSave = new HotReloadOnSave(_host);
            // The state every test starts from: the first look has found nothing saved.
            UpdateFor(0.3);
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
        /// reload left behind, and the reloads after it still read the script.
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

            _host.NextRun = new HotReloadOnSaveRun(
                new[]
                {
                    HotReloadOnSaveOutcome.Applied(Enemy, "v1"),
                    HotReloadOnSaveOutcome.NothingToApply(Player, HotReloadOnSaveFakeHost.CompiledContent)
                },
                new[] { Warning },
                isEditorNotReady: false);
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
            List<string> said = new List<string>();
            foreach (string content in new[] { "v1", "v2" })
            {
                _host.NextRun = new HotReloadOnSaveRun(
                    new[]
                    {
                        HotReloadOnSaveOutcome.Applied(Player, content),
                        HotReloadOnSaveOutcome.NothingToApply(Enemy, HotReloadOnSaveFakeHost.CompiledContent)
                    },
                    new[] { Lasting },
                    isEditorNotReady: false);
                _host.Save(Player, content);
                UpdateFor(1);
                said.AddRange(_onSave.TakeReport(AnyTool).Warnings);
            }

            Assert.That(said, Is.EqualTo(new[] { Lasting }));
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
            _host.NextWarnings = new[] { Lasting };
            _host.Save(Player, "v1");
            UpdateFor(1);
            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.EqualTo(new[] { Lasting }));
            _host.Save(path, content);
            UpdateFor(1);
            _onSave.TakeReport(AnyTool);

            _host.NextWarnings = new[] { Lasting };
            _host.Save(Player, "v3");
            UpdateFor(1);

            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.Empty);
        }

        /// <summary>
        /// Verifies that a warning is said again when it comes back after a reload without it, also when that
        /// one had nothing to apply or left an edit of the script to a compile: it went through the script all
        /// the same.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TakeReport_WhenAReloadInBetweenWentThroughTheScript_SaysTheWarningAgain(bool isLeftToACompile)
        {
            Assert.That(WarningsAfterSaving(Lasting, Player), Is.EqualTo(new[] { Lasting }));
            _host.NextRun = RunWithout(isLeftToACompile
                ? HotReloadOnSaveOutcome.NotLiveInPart(Player, null, Reason)
                : HotReloadOnSaveOutcome.NothingToApply(Player, null));
            Assert.That(WarningsAfterSaving(null, Player), Is.Empty);

            Assert.That(WarningsAfterSaving(Lasting, Player), Is.EqualTo(new[] { Lasting }));
            Assert.That(_host.Reloads, Has.Count.EqualTo(3));
        }

        /// <summary>
        /// Verifies that a warning is not said again when the reload in between held its script back: such a
        /// reload cannot tell whether the warning still holds.
        /// </summary>
        [Test]
        public void TakeReport_WhenAReloadInBetweenHeldTheScriptBack_DoesNotRepeatTheWarning()
        {
            Assert.That(WarningsAfterSaving(Lasting, Player), Is.EqualTo(new[] { Lasting }));
            _host.NextRun = RunWithout(
                HotReloadOnSaveOutcome.HeldBack(Player, null, HotReloadOnSaveFakeHost.HeldBackReason));
            Assert.That(WarningsAfterSaving(null, Player), Is.Empty);

            Assert.That(WarningsAfterSaving(Lasting, Player), Is.Empty);
            Assert.That(_host.Reloads, Has.Count.EqualTo(3));
        }

        /// <summary>
        /// Verifies that a warning is said again in the next Play Mode: Unity has compiled the scripts since,
        /// so it is about a new change.
        /// </summary>
        [Test]
        public void TakeReport_InTheNextPlayMode_SaysTheWarningAgain()
        {
            Assert.That(WarningsAfterSaving(Lasting, Player), Is.EqualTo(new[] { Lasting }));
            _host.IsPlaying = false;
            UpdateFor(0.1);
            _host.IsPlaying = true;

            Assert.That(WarningsAfterSaving(Lasting, Player), Is.EqualTo(new[] { Lasting }));
        }

        /// <summary>
        /// Verifies that a warning on one of two scripts that were saved together is not said again when they
        /// are saved one after the other, whichever of them it is about.
        /// </summary>
        [TestCase(Player, Enemy)]
        [TestCase(Enemy, Player)]
        public void TakeReport_WhenScriptsSavedTogetherAreSavedOneByOne_DoesNotRepeatTheirWarning(string first, string second)
        {
            Assert.That(WarningsAfterSaving(Lasting, Player, Enemy), Is.EqualTo(new[] { Lasting }));

            Assert.That(WarningsAfterSaving(null, first), Is.Empty);
            Assert.That(WarningsAfterSaving(Lasting, second), Is.Empty);
        }

        /// <summary>
        /// Verifies that the words of a warning are said again when a reload of other scripts gives them,
        /// since they are about one of those then.
        /// </summary>
        [Test]
        public void TakeReport_WhenAReloadOfAnotherScriptWarnsInTheSameWords_SaysThemAgain()
        {
            Assert.That(WarningsAfterSaving(Lasting, Player), Is.EqualTo(new[] { Lasting }));

            Assert.That(WarningsAfterSaving(Lasting, Enemy), Is.EqualTo(new[] { Lasting }));
        }

        /// <summary>
        /// Verifies that a reload that refuses the script says its warnings too, that the next one does not
        /// repeat them, and that they are said again when they come back after a reload without them.
        /// </summary>
        [Test]
        public void TakeReport_WhenTheScriptOfAWarningIsRefused_SaysItOnceUntilAReloadIsWithoutIt()
        {
            _host.NextWarnings = new[] { Lasting };
            _host.Save(Player, "broken");
            UpdateFor(1);
            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.EqualTo(new[] { Lasting }));

            Assert.That(WarningsAfterSaving(Lasting, Player), Is.Empty);
            Assert.That(WarningsAfterSaving(null, Player), Is.Empty);
            Assert.That(WarningsAfterSaving(Lasting, Player), Is.EqualTo(new[] { Lasting }));
        }

        /// <summary>
        /// Verifies that what a reload says because it has just happened is said every time it happens, in
        /// whatever words: the same words are then about something new.
        /// </summary>
        [Test]
        public void TakeReport_WhenTheSameThingHappensAgain_SaysItAgain()
        {
            List<string> said = new List<string>();
            foreach (string content in new[] { "v1", "v2" })
            {
                _host.NextOneTimeWarnings = new[] { Event };
                _host.Save(Player, content);
                UpdateFor(1);
                said.AddRange(_onSave.TakeReport(AnyTool).Warnings);
            }

            Assert.That(said, Is.EqualTo(new[] { Event, Event }));
        }

        /// <summary>
        /// Verifies that what a reload says only once is passed on although Unity was not ready for that
        /// reload: the one that makes up for it does not say it.
        /// </summary>
        [Test]
        public void TakeReport_WhenUnityWasNotReadyForTheReload_StillSaysWhatHappened()
        {
            _host.RefusesAsNotReady = true;
            _host.NextWarnings = new[] { Lasting };
            _host.NextOneTimeWarnings = new[] { Event };
            _host.Save(Player, "v1");
            UpdateFor(0.2);
            string[] whileNotReady = _onSave.TakeReport(AnyTool).Warnings.ToArray();
            _host.RefusesAsNotReady = false;
            _host.NextWarnings = new[] { Lasting };
            UpdateFor(2);

            Assert.That(whileNotReady, Is.EqualTo(new[] { Event }));
            Assert.That(_onSave.TakeReport(AnyTool).Warnings, Is.EqualTo(new[] { Lasting }));
        }

        /// <summary>
        /// Verifies that what happened in the last reload is part of what is known about it.
        /// </summary>
        [Test]
        public void Describe_NamesWhatHappenedInTheLastReload()
        {
            _host.NextWarnings = new[] { Lasting };
            _host.NextOneTimeWarnings = new[] { Event };
            _host.Save(Player, "v1");

            UpdateFor(1);

            Assert.That(_onSave.Describe().LastReload.Warnings, Is.EqualTo(new[] { Lasting, Event }));
        }

        /// <summary>
        /// Verifies that a warning in the response of a requested hot-reload is not said again by the save
        /// after it, and that one which that reload did not have any more is said again when it comes back.
        /// </summary>
        [TestCase(false, Lasting)]
        [TestCase(true, null)]
        public void TakeReport_AfterARequestedReload_SaysOnlyWhatThatOneDidNot(bool isSaidBefore, string saidByRequested)
        {
            WarningsAfterSaving(isSaidBefore ? Lasting : null, Player);
            _onSave.RecordRequestedReload(new HotReloadOnSaveRun(
                new[] { HotReloadOnSaveOutcome.Applied(Player, "requested") },
                AsList(saidByRequested),
                isEditorNotReady: false));

            IReadOnlyList<string> next = WarningsAfterSaving(Lasting, Player);

            Assert.That(next, saidByRequested == null ? Is.EqualTo(new[] { Lasting }) : Is.Empty);
        }

        // Saves the scripts together, each with content nobody has seen before, and returns what the next
        // response warns about when the reload has this to say. A response with nothing to say has no report.
        private IReadOnlyList<string> WarningsAfterSaving(string warning, params string[] paths)
        {
            _host.NextWarnings = AsList(warning);
            foreach (string path in paths)
            {
                _host.Save(path, "saved at " + _host.Now);
            }

            UpdateFor(1);
            return _onSave.TakeReport(AnyTool)?.Warnings ?? Array.Empty<string>();
        }

        // A reload that says this about its only script and warns about nothing.
        private static HotReloadOnSaveRun RunWithout(HotReloadOnSaveOutcome outcome)
        {
            return new HotReloadOnSaveRun(new[] { outcome }, Array.Empty<string>(), isEditorNotReady: false);
        }

        private static string[] AsList(string warning)
        {
            return warning == null ? Array.Empty<string>() : new[] { warning };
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
