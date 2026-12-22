#if ULOOP_HAS_AUDIO_MODULE
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Runtime;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Records real Play Mode audio through record-video --audio and checks when the sound was heard, how the recording
    /// follows a changing AudioListener, and which starts are refused.
    /// </summary>
    public sealed class RecordVideoAudioTests
    {
        private const float ToneHertz = 440f;

        // Loud enough to pass the -60 dBFS threshold, quiet enough not to bother anyone near the speakers.
        private const float ToneAmplitude = 0.01f;

        // The mixer plays a few buffers late, and a busy Editor starts the tone a frame or two after the call.
        private const double TimingToleranceSeconds = 0.25;

        // Ends the pause even if the start never answers, so a broken start fails one test instead of stalling the run.
        private const double PausedAnswerTimeoutSeconds = 10;

        private readonly List<GameObject> _created = new List<GameObject>();
        private readonly List<AudioListener> _disabledListeners = new List<AudioListener>();
        private AudioClip _tone;
        private string _outputDirectory;
        private string _outputPath;
        private bool _savedMute;

        [SetUp]
        public void SetUp()
        {
            _savedMute = EditorUtility.audioMasterMute;
            foreach (AudioListener listener in FindListeners())
            {
                if (listener.enabled)
                {
                    listener.enabled = false;
                    _disabledListeners.Add(listener);
                }
            }

            _tone = CreateTone();
            Create("RecordVideoAudioTestCamera").AddComponent<Camera>();
            string extension = UnityEngine.Application.platform == RuntimePlatform.LinuxEditor ? "webm" : "mp4";
            // A folder per test, because a recording also writes its analysis and sheets beside the video.
            _outputDirectory = Path.Combine(
                UnityEngine.Application.temporaryCachePath,
                $"record-video-audio-{Guid.NewGuid():N}");
            _outputPath = Path.Combine(_outputDirectory, $"clip.{extension}");
        }

        [TearDown]
        public void TearDown()
        {
            if (RecordVideoService.IsRecording)
            {
                RecordVideoService.Stop(RecordVideoConstants.StoppedByCli);
            }

            foreach (GameObject created in _created)
            {
                UnityEngine.Object.DestroyImmediate(created);
            }

            _created.Clear();
            UnityEngine.Object.DestroyImmediate(_tone);
            foreach (AudioListener listener in _disabledListeners)
            {
                if (listener != null)
                {
                    listener.enabled = true;
                }
            }

            _disabledListeners.Clear();
            EditorUtility.audioMasterMute = _savedMute;
            if (Directory.Exists(_outputDirectory))
            {
                Directory.Delete(_outputDirectory, true);
            }
        }

        /// <summary>
        /// Verifies a tone that starts and stops during the recording is reported at those seconds, with none of the
        /// audio refused by the encoder or replaced by silence, whether or not the Editor is muted.
        /// </summary>
        [UnityTest]
        public IEnumerator Record_WithTone_ReportsWhenTheSoundPlayed([Values(true, false)] bool muted)
        {
            EditorUtility.audioMasterMute = muted;
            AudioSource source = CreateListenerWithSource("Listener");
            yield return StartRecording();
            yield return new WaitForSecondsRealtime(0.5f);
            double playedAt = ElapsedSeconds();
            source.Play();
            yield return new WaitForSecondsRealtime(0.8f);
            double silencedAt = ElapsedSeconds();
            source.Stop();
            yield return new WaitForSecondsRealtime(0.5f);

            RecordVideoResponse response = null;
            yield return Execute(StopParameters(), result => response = result);

            RecordedAudioSummary audio = response.Audio;
            Assert.That(response.Success, Is.True, response.Message);
            Assert.That(new FileInfo(_outputPath).Length, Is.GreaterThan(0));
            Assert.That(audio.SampleRate, Is.EqualTo(AudioSettings.outputSampleRate));
            Assert.That(audio.Silent, Is.False);
            Assert.That(audio.SoundRanges.Count, Is.EqualTo(1));
            Assert.That(audio.SoundRanges[0].StartSeconds, Is.EqualTo(playedAt).Within(TimingToleranceSeconds));
            Assert.That(audio.SoundRanges[0].EndSeconds, Is.EqualTo(silencedAt).Within(TimingToleranceSeconds));
            Assert.That(audio.RejectedSeconds, Is.EqualTo(0.0));
            Assert.That(audio.SilenceInsertedSeconds, Is.LessThan(TimingToleranceSeconds));
            Assert.That(audio.DiscardedSeconds, Is.LessThan(TimingToleranceSeconds));
        }

        /// <summary>
        /// Verifies a recording during which nothing played reports silence.
        /// </summary>
        [UnityTest]
        public IEnumerator Record_WithoutSound_ReportsSilent()
        {
            CreateListenerWithSource("Listener");
            yield return StartRecording();
            yield return new WaitForSecondsRealtime(0.5f);

            RecordVideoResponse response = null;
            yield return Execute(StopParameters(), result => response = result);

            Assert.That(response.Audio.Silent, Is.True);
            Assert.That(response.Audio.SoundRanges, Is.Empty);
        }

        /// <summary>
        /// Verifies that when the listener is destroyed, the time without one is silent and the sound heard through a
        /// later listener is reported at the right seconds.
        /// </summary>
        [UnityTest]
        public IEnumerator Record_ListenerReplaced_HearsTheNewListener()
        {
            AudioSource first = CreateListenerWithSource("First");
            yield return StartRecording();
            UnityEngine.Object.DestroyImmediate(first.transform.parent.gameObject);
            yield return new WaitForSecondsRealtime(0.6f);
            double playedAt = ElapsedSeconds();
            CreateListenerWithSource("Second").Play();
            yield return new WaitForSecondsRealtime(0.6f);

            RecordVideoResponse response = null;
            yield return Execute(StopParameters(), result => response = result);

            Assert.That(response.Audio.SilenceInsertedSeconds, Is.GreaterThan(0.3));
            Assert.That(response.Audio.SoundRanges.Count, Is.EqualTo(1));
            Assert.That(response.Audio.SoundRanges[0].StartSeconds, Is.EqualTo(playedAt).Within(TimingToleranceSeconds));
        }

        /// <summary>
        /// Verifies that when the game switches to another listener by disabling the first, the recording moves to it
        /// and leaves no tap behind on either once it stops.
        /// </summary>
        [UnityTest]
        public IEnumerator Record_ListenerDisabled_MovesToTheListenerInUse()
        {
            AudioSource first = CreateListenerWithSource("First");
            yield return StartRecording();
            first.transform.parent.GetComponent<AudioListener>().enabled = false;
            AudioSource second = CreateListenerWithSource("Second");
            yield return null;
            second.Play();
            yield return new WaitForSecondsRealtime(0.6f);

            RecordVideoResponse response = null;
            yield return Execute(StopParameters(), result => response = result);

            Assert.That(response.Audio.Silent, Is.False);
            Assert.That(FindTaps(), Is.Empty);
        }

        /// <summary>
        /// Verifies a start with no enabled AudioListener is refused and leaves no file.
        /// </summary>
        [UnityTest]
        public IEnumerator Start_WithoutListener_Refuses()
        {
            yield return AssertStartRefused(StartParameters(), RecordVideoAudioPreflight.NoListenerMessage);
        }

        /// <summary>
        /// Verifies a start while Play Mode is paused is refused with how to resume, and answers while still paused:
        /// Unity runs nothing posted to its own context then, so an await that returns there would never come back.
        /// </summary>
        [UnityTest]
        public IEnumerator Start_WhilePaused_AnswersWithHowToResume()
        {
            CreateListenerWithSource("Listener");
            Task<RecordVideoResponse> start = null;
            bool answeredWhilePaused = false;
            double deadline = EditorApplication.timeSinceStartup + PausedAnswerTimeoutSeconds;

            // This coroutine stops while paused, so the Editor's own update ends the pause again.
            void ResumeOnceAnswered()
            {
                if (!start.IsCompleted && EditorApplication.timeSinceStartup < deadline)
                {
                    return;
                }

                answeredWhilePaused = start.IsCompleted;
                EditorApplication.update -= ResumeOnceAnswered;
                EditorApplication.isPaused = false;
            }

            EditorApplication.isPaused = true;
            start = new RecordVideoUseCase().ExecuteAsync(StartParameters(), CancellationToken.None);
            EditorApplication.update += ResumeOnceAnswered;
            yield return null;
            yield return new WaitUntil(() => !EditorApplication.isPaused);

            Assert.That(answeredWhilePaused, Is.True);
            Assert.That(start.Result.Success, Is.False);
            Assert.That(start.Result.Message, Is.EqualTo(RecordVideoAudioPreflight.PausedMessage));
            Assert.That(Directory.Exists(_outputDirectory), Is.False);
        }

        /// <summary>
        /// Verifies the mixer's pace is judged by how far both clocks moved, not by where they stood.
        /// </summary>
        [UnityTest]
        public IEnumerator MeasureAsync_ClockRunsFast_ReportsFasterThanRealtime()
        {
            double wallStart = EditorApplication.timeSinceStartup;
            Task<AudioMixingClockState> measuring = AudioMixingClockCheck.MeasureAsync(
                () => 1000.0 + (EditorApplication.timeSinceStartup - wallStart) * 10.0,
                () => EditorApplication.timeSinceStartup,
                CancellationToken.None);

            yield return new WaitUntil(() => measuring.IsCompleted);

            Assert.That(measuring.Result, Is.EqualTo(AudioMixingClockState.FasterThanRealtime));
        }

        /// <summary>
        /// Verifies a listener that shares its GameObject with an AudioSource is refused by name and leaves no file.
        /// </summary>
        [UnityTest]
        public IEnumerator Start_WithSourceOnListener_Refuses()
        {
            GameObject shared = Create("SharedListener");
            shared.AddComponent<AudioListener>();
            shared.AddComponent<AudioSource>();

            yield return AssertStartRefused(
                StartParameters(),
                RecordVideoAudioPreflight.DescribeListenerWithSource("SharedListener"));
        }

        /// <summary>
        /// Verifies invalid arguments are reported before the audio checks, which would refuse here for lack of a listener.
        /// </summary>
        [UnityTest]
        public IEnumerator Start_WithInvalidFrameRate_ReportsTheArgumentFirst()
        {
            RecordVideoSchema parameters = StartParameters();
            parameters.FrameRate = 0;
            RecordVideoResponse response = null;

            yield return Execute(parameters, result => response = result);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.StartWith("FrameRate must be between"));
        }

        /// <summary>
        /// Verifies a start during another recording reports that recording before the audio checks, which would refuse
        /// here for lack of a listener.
        /// </summary>
        [UnityTest]
        public IEnumerator Start_WhileRecording_ReportsAlreadyRecording()
        {
            RecordVideoSchema silentRecording = StartParameters();
            silentRecording.Audio = false;
            RecordVideoResponse first = null;
            yield return Execute(silentRecording, result => first = result);
            Assert.That(first.Success, Is.True, first.Message);
            Assert.That(first.Audio, Is.Null);
            RecordVideoResponse second = null;

            yield return Execute(StartParameters(), result => second = result);

            Assert.That(second.Success, Is.False);
            Assert.That(second.Message, Is.EqualTo(RecordVideoConstants.AlreadyRecordingMessage));
        }

        private IEnumerator AssertStartRefused(RecordVideoSchema parameters, string expectedMessage)
        {
            RecordVideoResponse response = null;
            yield return Execute(parameters, result => response = result);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Is.EqualTo(expectedMessage));
            Assert.That(Directory.Exists(_outputDirectory), Is.False);
            Assert.That(RecordVideoService.IsRecording, Is.False);
        }

        private IEnumerator StartRecording()
        {
            RecordVideoResponse response = null;
            yield return Execute(StartParameters(), result => response = result);
            Assert.That(response.Success, Is.True, response.Message);
            // The tap goes on at the recording's first tick. A test that changes the listener before that would not
            // show whether a recording already under way follows the change.
            yield return new WaitForSecondsRealtime(0.1f);
            Assert.That(FindTaps().Length, Is.EqualTo(1));
        }

        private static RecordVideoAudioTap[] FindTaps()
        {
            return Resources.FindObjectsOfTypeAll<RecordVideoAudioTap>();
        }

        private static IEnumerator Execute(RecordVideoSchema parameters, Action<RecordVideoResponse> onCompleted)
        {
            Task<RecordVideoResponse> execution =
                new RecordVideoUseCase().ExecuteAsync(parameters, CancellationToken.None);
            yield return new WaitUntil(() => execution.IsCompleted);
            onCompleted(execution.Result);
        }

        private RecordVideoSchema StartParameters()
        {
            return new RecordVideoSchema
            {
                Action = RecordVideoAction.start,
                OutputPath = _outputPath,
                Audio = true
            };
        }

        private static RecordVideoSchema StopParameters()
        {
            return new RecordVideoSchema { Action = RecordVideoAction.stop };
        }

        private static double ElapsedSeconds()
        {
            return RecordVideoService.GetSnapshot().ElapsedSeconds;
        }

        // The source sits on a child because Unity refuses an audio filter next to both a listener and a source.
        private AudioSource CreateListenerWithSource(string name)
        {
            GameObject listener = Create(name);
            listener.AddComponent<AudioListener>();
            GameObject child = new GameObject(name + "Tone");
            child.transform.SetParent(listener.transform);
            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.clip = _tone;
            return source;
        }

        private GameObject Create(string name)
        {
            GameObject created = new GameObject(name);
            _created.Add(created);
            return created;
        }

        private static AudioClip CreateTone()
        {
            int sampleRate = AudioSettings.outputSampleRate;
            float[] samples = new float[sampleRate];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = ToneAmplitude * Mathf.Sin(2f * Mathf.PI * ToneHertz * i / sampleRate);
            }

            AudioClip tone = AudioClip.Create("RecordVideoAudioTestTone", samples.Length, 1, sampleRate, false);
            tone.SetData(samples, 0);
            return tone;
        }

        private static AudioListener[] FindListeners()
        {
#if UNITY_6000_4_OR_NEWER
            return UnityEngine.Object.FindObjectsByType<AudioListener>();
#else
            return UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
#endif
        }
    }
}
#endif
