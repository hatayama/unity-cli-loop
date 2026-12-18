using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies record-video UseCase outcomes that are reachable in Edit Mode.
    /// </summary>
    public sealed class RecordVideoUseCaseTests
    {
        private LastCompletedRecording _previousRecording;
        private bool _storeSetAside;

        [SetUp]
        public void SetUp()
        {
            // Stop and start act on a real recording, so the tests do not run while one is in progress. The test
            // framework still runs TearDown when SetUp fails an assumption, so TearDown restores the store only
            // when this SetUp actually set it aside; otherwise it would overwrite the live recording's store.
            _storeSetAside = false;
            Assume.That(RecordVideoService.IsRecording, Is.False);
            _previousRecording = LastCompletedRecordingTestState.TakeAndClear();
            _storeSetAside = true;
        }

        [TearDown]
        public void TearDown()
        {
            if (!_storeSetAside)
            {
                return;
            }

            LastCompletedRecordingTestState.Restore(_previousRecording);
        }

        /// <summary>
        /// Verifies --audio with --window-name is refused before the window lookup, even in Edit Mode where a window
        /// recording skips the Play Mode check.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StartAudioWithWindowInEditMode_RefusesTheCombination()
        {
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.start,
                WindowName = "NoSuchWindow-uloop-test",
                Audio = true
            };

            RecordVideoResponse response = await new RecordVideoUseCase().ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Is.EqualTo(RecordVideoAudioPreflight.WindowRecordingMessage));
            Assert.That(response.IsRecording, Is.False);
        }

        /// <summary>
        /// Verifies --audio in Edit Mode reports that Play Mode is needed, or the missing Audio module first in a
        /// project without it, since entering Play Mode would not help there.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StartAudioInEditMode_ReportsWhatIsMissing()
        {
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.start,
                Audio = true
            };

            string expected = RecordVideoAudioModule.IsAvailable
                ? PlayModeToolPreflightService.PlayModeNotActiveMessage
                : RecordVideoAudioPreflight.MissingModuleMessage;

            RecordVideoResponse response = await new RecordVideoUseCase().ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Is.EqualTo(expected));
        }

        /// <summary>
        /// What: Start in Edit Mode fails preflight and does not start a recording.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StartInEditMode_ReturnsPreflightFailure()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.start
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.IsRecording, Is.False);
            Assert.That(response.Message, Is.EqualTo(PlayModeToolPreflightService.PlayModeNotActiveMessage));
            Assert.That(response.Action, Is.EqualTo(RecordVideoAction.start.ToString()));
        }

        /// <summary>
        /// What: Start with an unmatched window name fails with the window-not-found message.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StartWithUnknownWindowName_ReturnsWindowNotFoundFailure()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.start,
                WindowName = "NoSuchWindow-uloop-test"
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.IsRecording, Is.False);
            Assert.That(response.Message, Does.StartWith("Window 'NoSuchWindow-uloop-test' not found"));
        }

        /// <summary>
        /// What: a window recording skips the Play Mode preflight, so Edit Mode does not fail on it.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StartWithWindowNameInEditMode_DoesNotFailPreflight()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.start,
                WindowName = "NoSuchWindow-uloop-test"
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Message, Is.Not.EqualTo(PlayModeToolPreflightService.PlayModeNotActiveMessage));
        }

        /// <summary>
        /// What: Status with no recording and no last-completed snapshot reports idle success.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StatusWhenIdle_ReturnsSuccessWithoutOutputPath()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.status
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.True);
            Assert.That(response.IsRecording, Is.False);
            Assert.That(response.OutputPath, Is.Null.Or.Empty);
            Assert.That(response.Message, Is.EqualTo(RecordVideoConstants.StatusIdleMessage));
            Assert.That(response.Action, Is.EqualTo(RecordVideoAction.status.ToString()));
        }

        /// <summary>
        /// What: Stop with no recording and no unreported snapshot returns the no-recording failure.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_StopWhenIdle_ReturnsNoRecordingFailure()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.stop
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.IsRecording, Is.False);
            Assert.That(response.Message, Is.EqualTo(RecordVideoConstants.NoRecordingMessage));
            Assert.That(response.Action, Is.EqualTo(RecordVideoAction.stop.ToString()));
        }

        /// <summary>
        /// What: Mark with no recording fails with the no-recording message.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_MarkWhenIdle_ReturnsNoRecordingFailure()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.mark
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.IsRecording, Is.False);
            Assert.That(response.Message, Is.EqualTo(RecordVideoConstants.NoRecordingMessage));
            Assert.That(response.Action, Is.EqualTo(RecordVideoAction.mark.ToString()));
        }

        /// <summary>
        /// What: unlike stop, Mark does not report an unreported auto-stopped recording, and leaves it unreported.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_MarkWithAnUnreportedLastRecording_FailsAndLeavesItUnreported()
        {
            LastCompletedRecordingStore.Save(new VideoRecordingSnapshot(
                "<PROJECT_ROOT>/clip.mp4", 640, 360, 24, 48, 3, 2.5, "max-duration", false, "high", null, null, null));
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = RecordVideoAction.mark
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.OutputPath, Is.Null.Or.Empty);
            Assert.That(LastCompletedRecordingStore.TryRead().IsReported, Is.False);
        }

        /// <summary>
        /// What: an undefined Action is rejected instead of falling through to Start.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_UndefinedAction_ReturnsFailure()
        {
            RecordVideoUseCase useCase = new RecordVideoUseCase();
            RecordVideoSchema parameters = new RecordVideoSchema
            {
                Action = (RecordVideoAction)99
            };

            RecordVideoResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);

            Assert.That(response.Success, Is.False);
            Assert.That(response.IsRecording, Is.False);
            Assert.That(response.Message, Is.EqualTo(RecordVideoConstants.InvalidActionMessage));
            Assert.That(response.Action, Is.EqualTo("99"));
        }
    }
}
