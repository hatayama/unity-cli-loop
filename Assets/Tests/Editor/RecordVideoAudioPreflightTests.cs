using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which record-video --audio starts are refused before recording, and with what message.
    /// </summary>
    public sealed class RecordVideoAudioPreflightTests
    {
        /// <summary>
        /// Verifies a start without --audio is never refused for audio reasons, even for a window in a project without the module.
        /// </summary>
        [Test]
        public void CheckParameters_WithoutAudio_AllowsTheStart()
        {
            Assert.That(RecordVideoAudioPreflight.CheckParameters(false, true, false), Is.Null);
        }

        /// <summary>
        /// Verifies --audio with --window-name is refused, ahead of the missing-module check.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void CheckParameters_WithWindow_Refuses(bool audioModuleAvailable)
        {
            string problem = RecordVideoAudioPreflight.CheckParameters(true, true, audioModuleAvailable);

            Assert.That(problem, Is.EqualTo(RecordVideoAudioPreflight.WindowRecordingMessage));
        }

        /// <summary>
        /// Verifies --audio in a project without Unity's Audio module is refused.
        /// </summary>
        [Test]
        public void CheckParameters_WithoutModule_Refuses()
        {
            string problem = RecordVideoAudioPreflight.CheckParameters(true, false, false);

            Assert.That(problem, Is.EqualTo(RecordVideoAudioPreflight.MissingModuleMessage));
        }

        /// <summary>
        /// Verifies --audio on a Play Mode view recording with the module present goes on to the Play Mode checks.
        /// </summary>
        [Test]
        public void CheckParameters_ViewRecordingWithModule_AllowsTheStart()
        {
            Assert.That(RecordVideoAudioPreflight.CheckParameters(true, false, true), Is.Null);
        }

        /// <summary>
        /// Verifies a stopped mixer is refused with the stopped message.
        /// </summary>
        [Test]
        public void DescribeClockState_Stopped_Refuses()
        {
            string problem = RecordVideoAudioPreflight.DescribeClockState(AudioMixingClockState.Stopped, false);

            Assert.That(problem, Is.EqualTo(RecordVideoAudioPreflight.StoppedMixerMessage));
        }

        /// <summary>
        /// Verifies a mixer stopped by a paused Play Mode is refused with how to resume, not with the audio settings.
        /// </summary>
        [Test]
        public void DescribeClockState_StoppedWhilePaused_SaysToResume()
        {
            string problem = RecordVideoAudioPreflight.DescribeClockState(AudioMixingClockState.Stopped, true);

            Assert.That(problem, Is.EqualTo(RecordVideoAudioPreflight.PausedMessage));
        }

        /// <summary>
        /// Verifies a mixer running faster than real time is refused with the virtual sound device hint.
        /// </summary>
        [Test]
        public void DescribeClockState_Faster_Refuses()
        {
            string problem = RecordVideoAudioPreflight.DescribeClockState(AudioMixingClockState.FasterThanRealtime, false);

            Assert.That(problem, Is.EqualTo(RecordVideoAudioPreflight.FasterThanRealtimeMessage));
            Assert.That(problem, Does.Contain("PulseAudio null sink"));
        }

        /// <summary>
        /// Verifies a real-time mixer lets the start go on.
        /// </summary>
        [Test]
        public void DescribeClockState_Realtime_AllowsTheStart()
        {
            Assert.That(RecordVideoAudioPreflight.DescribeClockState(AudioMixingClockState.Realtime, false), Is.Null);
        }

        /// <summary>
        /// Verifies the listener-and-source refusal names the GameObject to fix.
        /// </summary>
        [Test]
        public void DescribeListenerWithSource_NamesTheGameObject()
        {
            Assert.That(RecordVideoAudioPreflight.DescribeListenerWithSource("Main Camera"), Does.Contain("'Main Camera'"));
        }
    }
}
