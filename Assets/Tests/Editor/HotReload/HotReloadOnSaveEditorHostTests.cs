using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// How reload on save is connected to the hot-reload tool and to the rest of the Editor side.
    /// </summary>
    public sealed class HotReloadOnSaveEditorHostTests
    {
        private const string Player = "Assets/Game/Player.cs";
        private const string Enemy = "Assets/Game/Enemy.cs";
        private const string Broken = "Assets/Game/Broken.cs";
        private const string Recorder = "record-video";
        private const string Profiler = "profile";

        private Func<bool> _readMode;
        private bool? _storedMode;
        private bool _isCommandRunning;
        private bool _isRecording;
        private int _holds;
        private int _releases;
        private HotReloadOnSaveEditorHost _host;

        [SetUp]
        public void SetUp()
        {
            _readMode = () => _storedMode ?? false;
            _storedMode = null;
            _isCommandRunning = false;
            _isRecording = false;
            _holds = 0;
            _releases = 0;
            HotReloadOnSavePorts ports = new HotReloadOnSavePorts(
                () => _readMode(),
                isOn => _storedMode = isOn,
                () => _isCommandRunning,
                () => false,
                () => false,
                new[]
                {
                    new HotReloadOnSaveSession(Recorder, () => _isRecording),
                    new HotReloadOnSaveSession(Profiler, () => false)
                },
                HoldFullSpeed);
            _host = new HotReloadOnSaveEditorHost(
                ports,
                toolName => toolName == "hot-reload",
                () => HotReloadCompositionRoot.Services,
                () => Task.FromResult(new HotReloadSavedSources(Array.Empty<HotReloadSavedSource>(), 0)));
        }

        /// <summary>
        /// Verifies that the scripts of a save are applied as files that were chosen because they
        /// changed, at full speed and without the script that is to be left out, and that what became of
        /// each of them is read from the run.
        /// </summary>
        [Test]
        public void ReloadAsync_AppliesTheSavedScripts()
        {
            List<string> applied = new List<string>();
            int holdsWhileRunning = 0;
            HotReloadStubOrchestrator orchestrator = new HotReloadStubOrchestrator((files, ct) =>
            {
                applied.AddRange(files);
                holdsWhileRunning = _holds - _releases;
                return Task.FromResult(ResultOf(
                    new HotReloadRunFile(Player, "a", isChanged: true),
                    new HotReloadRunFile(Enemy, "b", isChanged: false)));
            });

            using (HotReloadServicesTestScope.BeginWithOrchestrator(orchestrator))
            {
                Task<HotReloadOnSaveRun> reload = _host.ReloadAsync(
                    new[]
                    {
                        HotReloadSavedSource.Changed(Player, "a", 1),
                        HotReloadSavedSource.BackAtCompiled(Enemy, "b", 1, hadLiveChange: true)
                    },
                    leftOut: new[] { Broken });

                Assert.That(reload.Status, Is.EqualTo(TaskStatus.RanToCompletion), reload.Exception?.ToString());
                Assert.That(applied, Is.EqualTo(new[] { Player, Enemy }));
                Assert.That(orchestrator.ReceivedIsDefaultSelection, Is.True);
                Assert.That(orchestrator.ReceivedExcludedSiblingPaths, Is.EqualTo(new[] { Broken }));
                Assert.That(
                    reload.Result.Outcomes.Select(outcome => outcome.Kind),
                    Is.EqualTo(new[] { HotReloadOnSaveOutcomeKind.Applied, HotReloadOnSaveOutcomeKind.NothingToApply }));
                Assert.That(holdsWhileRunning, Is.EqualTo(1));
                Assert.That(_releases, Is.EqualTo(1));
            }
        }

        /// <summary>
        /// Verifies that what happened to a pause point with this very reload is told apart from what every
        /// reload says of it for as long as it is armed, so that only the second is left out when it was said.
        /// </summary>
        [Test]
        public void ReloadAsync_TellsWhatHappenedApartFromWhatEveryReloadSays()
        {
            HotReloadOrchestratorResult result = new HotReloadOrchestratorResult(
                Array.Empty<HotReloadMethodOutcome>(),
                Array.Empty<string>(),
                patchedTotal: 0,
                activePatchTotal: 0,
                suppressedPausePointIds: new[] { "pp-suppressed" },
                files: new[] { new HotReloadRunFile(Player, "a", isChanged: true) });
            HotReloadStubOrchestrator orchestrator = new HotReloadStubOrchestrator((files, ct) => Task.FromResult(result));

            using (PausePointSidePortScope pausePoints = new PausePointSidePortScope())
            using (HotReloadServicesTestScope.BeginWithOrchestrator(orchestrator))
            {
                pausePoints.Port.RetargetLineDriftWarnings = () => new[] { ("pp-moved", "a();", "b();") };
                pausePoints.Port.ExpiredNotRetargetedMarkerIds = () => new[] { "pp-expired" };

                Task<HotReloadOnSaveRun> reload = _host.ReloadAsync(
                    new[] { HotReloadSavedSource.Changed(Player, "a", 1) },
                    leftOut: Array.Empty<string>());

                Assert.That(reload.Status, Is.EqualTo(TaskStatus.RanToCompletion), reload.Exception?.ToString());
                Assert.That(reload.Result.Warnings.Single(), Does.Contain("pp-suppressed"));
                Assert.That(reload.Result.OneTimeWarnings, Has.Count.EqualTo(2));
                Assert.That(reload.Result.OneTimeWarnings, Has.Some.Contains("pp-moved"));
                Assert.That(reload.Result.OneTimeWarnings, Has.Some.Contains("pp-expired"));
            }
        }

        /// <summary>
        /// Verifies that a method that goes on with an earlier body for want of what another script held is
        /// warned about, except when the reload was made without a refused script: that one is named as not
        /// live then, which says it all.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void ReloadAsync_WhenAMethodNeedsWhatAnotherScriptHeld_WarnsUnlessAScriptIsLeftOut(bool isAnyLeftOut)
        {
            HotReloadOrchestratorResult result = new HotReloadOrchestratorResult(
                new[]
                {
                    HotReloadMethodOutcome.Skipped("Enemy.Attack()", "Calls what is gone.", Enemy)
                        .WithWorkerReason(HotReloadWorkerReasonFacts.From(
                            new TransformWorkerReasonDto { code = HotReloadWorkerReasonCode.AddedMethodUnavailableAddedCall }))
                        .KeepingEarlierBody()
                },
                Array.Empty<string>(),
                patchedTotal: 0,
                activePatchTotal: 1,
                reappliedSiblingPaths: new[] { Enemy },
                activePatchSiblingPaths: new[] { Enemy },
                files: new[]
                {
                    new HotReloadRunFile(Player, "a", isChanged: true),
                    new HotReloadRunFile(Enemy, "b", isChanged: false)
                });

            using (HotReloadServicesTestScope.BeginWithOrchestrator(
                new HotReloadStubOrchestrator((files, ct) => Task.FromResult(result))))
            {
                // The real run does so before anything else, and the paths of its rows are read with it.
                HotReloadCompositionRoot.Services.PackageRootCapture.CaptureCurrent();

                Task<HotReloadOnSaveRun> reload = _host.ReloadAsync(
                    new[] { HotReloadSavedSource.Changed(Player, "a", 1) },
                    leftOut: isAnyLeftOut ? new[] { Broken } : Array.Empty<string>());

                Assert.That(reload.Status, Is.EqualTo(TaskStatus.RanToCompletion), reload.Exception?.ToString());
                Assert.That(
                    reload.Result.Warnings.Any(warning => warning.StartsWith("Enemy.Attack(): ", StringComparison.Ordinal)),
                    Is.EqualTo(!isAnyLeftOut));
            }
        }

        /// <summary>
        /// Verifies that a reload that breaks down fails as a task, for the module to report, and
        /// does not leave the Editor held at full speed.
        /// </summary>
        [Test]
        public void ReloadAsync_WhenTheRunBreaksDown_FailsAndLetsGo()
        {
            HotReloadStubOrchestrator orchestrator = new HotReloadStubOrchestrator(
                (files, ct) => throw new InvalidOperationException("broken"));

            using (HotReloadServicesTestScope.BeginWithOrchestrator(orchestrator))
            {
                Task<HotReloadOnSaveRun> reload = _host.ReloadAsync(
                    new[] { HotReloadSavedSource.Changed(Player, "a", 1) },
                    leftOut: Array.Empty<string>());

                Assert.That(reload.IsFaulted, Is.True);
                Assert.That(reload.Exception.GetBaseException().Message, Is.EqualTo("broken"));
                Assert.That(_releases, Is.EqualTo(_holds));
            }
        }

        /// <summary>
        /// Verifies that hot reload remembers a script it is to take along with the content it was read
        /// with, but not one it has a record of with that content, which it takes along for what the
        /// record stands for and only as long as that is there.
        /// </summary>
        [Test]
        public void TakeAlongFromNowOn_RemembersTheScriptUnlessThereIsARecordOfTheContent()
        {
            using (new HotReloadDomainTestScope())
            {
                HotReloadDomain domain = HotReloadCompositionRoot.Services.Domain;
                RecordReloadOf(domain, Enemy, "b");

                _host.TakeAlongFromNowOn(Player, "a");
                _host.TakeAlongFromNowOn(Enemy, "b");
                Assert.That(domain.CompanionSources.TryGetHash(Player), Is.EqualTo("a"));
                Assert.That(domain.CompanionSources.TryGetHash(Enemy), Is.Null);

                _host.TakeAlongFromNowOn(Enemy, "c");
                Assert.That(domain.CompanionSources.TryGetHash(Enemy), Is.EqualTo("c"));
            }
        }

        /// <summary>
        /// Verifies that a running command and an open recording both keep the code of the game as
        /// it is, and that only the tool of the recording has one open.
        /// </summary>
        [Test]
        public void IsInUse_WhileACommandOrARecordingGoesOn_IsTrue()
        {
            Assert.That(_host.IsInUse, Is.False);

            _isCommandRunning = true;
            Assert.That(_host.IsInUse, Is.True);

            _isCommandRunning = false;
            _isRecording = true;
            Assert.That(_host.IsInUse, Is.True);
            Assert.That(_host.HasOpenSession(Recorder), Is.True);
            Assert.That(_host.HasOpenSession(Profiler), Is.False);
            Assert.That(_host.HasOpenSession("get-logs"), Is.False);
        }

        /// <summary>
        /// Verifies that settings that cannot be read switch the mode off and are reported once:
        /// the mode is asked for on every Editor update, and an exception there would come back with
        /// each of them.
        /// </summary>
        [Test]
        public void IsOn_WhenTheSettingsCannotBeRead_IsOffAndSaysSoOnce()
        {
            _readMode = () => throw new InvalidOperationException("The settings file is corrupted.");
            LogAssert.Expect(LogType.Exception, new Regex("The settings file is corrupted"));

            Assert.That(_host.IsOn, Is.False);
            Assert.That(_host.IsOn, Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// Verifies that switching the mode is stored, and that a stored mode counts again after the
        /// settings could not be read before.
        /// </summary>
        [Test]
        public void IsOn_WhenSwitched_IsStored()
        {
            Func<bool> readMode = _readMode;
            _readMode = () => throw new InvalidOperationException("The settings file is corrupted.");
            LogAssert.Expect(LogType.Exception, new Regex("The settings file is corrupted"));
            Assert.That(_host.IsOn, Is.False);
            _readMode = readMode;

            _host.IsOn = true;

            Assert.That(_storedMode, Is.True);
            Assert.That(_host.IsOn, Is.True);
        }

        /// <summary>
        /// Verifies that an Editor in Edit Mode does not count as playing and that the tool switch is
        /// read by the name of the hot-reload tool.
        /// </summary>
        [Test]
        public void Facts_InEditMode_AreReadFromTheEditor()
        {
            Assert.That(_host.IsPlaying, Is.False);
            Assert.That(_host.IsToolEnabled, Is.True);
            Assert.That(_host.IsTestRunActive, Is.False);
        }

        /// <summary>
        /// Verifies that a warning says whose it is and is written without the stack of this tool,
        /// which says nothing about the saved script.
        /// </summary>
        [Test]
        public void Warn_WritesTheMessageToTheConsole()
        {
            LogAssert.Expect(LogType.Warning, "[UnityCliLoop] Assets/Game/Player.cs {is} saved.");

            _host.Warn("Assets/Game/Player.cs {is} saved.");
        }

        private static void RecordReloadOf(HotReloadDomain domain, string path, string contentHash)
        {
            domain.AppliedSources.RecordAppliedSource(
                path,
                contentHash,
                isFullyApplied: true,
                "/worker-copy/" + path,
                Array.Empty<HotReloadUnappliedRow>(),
                Array.Empty<string>());
        }

        private static HotReloadOrchestratorResult ResultOf(params HotReloadRunFile[] files)
        {
            return new HotReloadOrchestratorResult(
                Array.Empty<HotReloadMethodOutcome>(),
                Array.Empty<string>(),
                patchedTotal: 0,
                activePatchTotal: 0,
                files: files);
        }

        private IDisposable HoldFullSpeed()
        {
            _holds++;
            return new Release(() => _releases++);
        }

        private sealed class Release : IDisposable
        {
            private readonly Action _release;

            internal Release(Action release)
            {
                _release = release;
            }

            public void Dispose()
            {
                _release();
            }
        }
    }
}
