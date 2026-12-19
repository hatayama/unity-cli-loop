using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the recording session host starts, ticks, stops, and reacts to Play Mode, assembly reload,
    /// and Editor quit without touching the Editor-resident recording or real Editor callbacks.
    /// </summary>
    public sealed class RecordVideoSessionHostTests
    {
        private LastCompletedRecording _previousRecording;
        private string _outputDirectory;
        private double _now;
        private bool _clockThrows;
        private List<EncoderRequest> _encoderRequests;
        private List<int> _encoderAudioSampleRates;
        private List<(int sampleRate, int frameRate, IAudioSampleSink sink)> _audioRequests;
        private List<FakeVideoFrameEncoder> _encoders;
        private List<EditorApplication.CallbackFunction> _updateCallbacks;
        private int _unsubscribeCount;
        private int _retentionCount;
        private RecordVideoSessionHost _host;
        private List<FakeRecordingFrameAnalyzer> _analyzers;
        private List<FakeEditorWaker> _wakers;
        private bool _wakerThrows;
        private List<FakeGameViewFrameSource> _frameSources;
        private bool _encoderCreationThrows;

        [SetUp]
        public void SetUp()
        {
            // The last-recording store is shared with the live recording, so the tests do not run while one is
            // in progress. The test framework still runs TearDown when SetUp fails an assumption, and the fixture
            // instance is reused across tests, so clear the previous test's host first; TearDown skips cleanup
            // when no host was created.
            _host = null;
            _previousRecording = default;
            Assume.That(RecordVideoService.IsRecording, Is.False);
            _previousRecording = LastCompletedRecordingTestState.TakeAndClear();
            _outputDirectory = Path.Combine(Path.GetTempPath(), "uloop-record-video-host-" + Guid.NewGuid().ToString("N"));
            _now = 0.0;
            _clockThrows = false;
            _encoderRequests = new List<EncoderRequest>();
            _encoderAudioSampleRates = new List<int>();
            _audioRequests = new List<(int sampleRate, int frameRate, IAudioSampleSink sink)>();
            _encoders = new List<FakeVideoFrameEncoder>();
            _updateCallbacks = new List<EditorApplication.CallbackFunction>();
            _unsubscribeCount = 0;
            _retentionCount = 0;
            _analyzers = new List<FakeRecordingFrameAnalyzer>();
            _wakers = new List<FakeEditorWaker>();
            _wakerThrows = false;
            _frameSources = new List<FakeGameViewFrameSource>();
            _encoderCreationThrows = false;
            _host = new RecordVideoSessionHost(
                CreateEncoder,
                ReadClock,
                callback => _updateCallbacks.Add(callback),
                callback =>
                {
                    _unsubscribeCount++;
                    _updateCallbacks.Remove(callback);
                },
                () => _retentionCount++,
                CreateAnalyzer,
                frameRate =>
                {
                    if (_wakerThrows)
                    {
                        throw new InvalidOperationException("waker failed");
                    }

                    FakeEditorWaker waker = new FakeEditorWaker(frameRate);
                    _wakers.Add(waker);
                    return waker;
                },
                CreateAudio);
        }

        [TearDown]
        public void TearDown()
        {
            if (_host == null)
            {
                return;
            }

            // Why: the session owns a HideAndDontSave Texture2D that only Stop destroys.
            _clockThrows = false;
            _host.Stop("teardown");
            LastCompletedRecordingTestState.Restore(_previousRecording);
            if (Directory.Exists(_outputDirectory))
            {
                Directory.Delete(_outputDirectory, true);
            }
        }

        /// <summary>
        /// What: Start creates the output directory and an MP4 encoder with the requested settings, clears the
        /// last completed recording, and subscribes exactly one update callback.
        /// </summary>
        [Test]
        public void Start_WithMp4Path_CreatesEncoderAndSubscribesUpdate()
        {
            LastCompletedRecordingStore.Save(CreateStoppedSnapshot());
            string outputPath = Path.Combine(_outputDirectory, "clip.mp4");

            VideoRecordingSnapshot snapshot = StartRecording(outputPath, usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            Assert.That(snapshot.IsRecording, Is.True);
            Assert.That(snapshot.OutputPath, Is.EqualTo(outputPath));
            Assert.That(_host.IsRecording, Is.True);
            Assert.That(Directory.Exists(_outputDirectory), Is.True);
            Assert.That(_encoderRequests.Count, Is.EqualTo(1));
            Assert.That(_encoderRequests[0].OutputPath, Is.EqualTo(outputPath));
            Assert.That(_encoderRequests[0].Width, Is.EqualTo(4));
            Assert.That(_encoderRequests[0].Height, Is.EqualTo(2));
            Assert.That(_encoderRequests[0].FrameRate, Is.EqualTo(30));
            Assert.That(_encoderRequests[0].UseVp8, Is.False);
            Assert.That(_encoderRequests[0].Quality, Is.EqualTo(RecordVideoQuality.high));
            Assert.That(_updateCallbacks.Count, Is.EqualTo(1));
            Assert.That(LastCompletedRecordingStore.TryRead().HasValue, Is.False);
        }

        /// <summary>
        /// What: a .webm output path selects the VP8 encoder regardless of extension casing.
        /// </summary>
        [Test]
        public void Start_WithWebmPath_RequestsVp8Encoder()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.WEBM"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            Assert.That(_encoderRequests[0].UseVp8, Is.True);
        }

        /// <summary>
        /// What: when the session cannot be created, Start disposes the encoder it created and the frame source it was
        /// given, and stays idle.
        /// </summary>
        [Test]
        public void Start_WhenSessionCreationThrows_DisposesEncoderAndStaysIdle()
        {
            _clockThrows = true;

            try
            {
                StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
                Assert.Fail("Start should rethrow the session creation failure.");
            }
            catch (InvalidOperationException e)
            {
                Assert.That(e.Message, Is.EqualTo("clock failed"));
            }

            Assert.That(_encoders[0].DisposeCallCount, Is.EqualTo(1));
            Assert.That(_frameSources[0].DisposeCallCount, Is.EqualTo(1));
            Assert.That(_host.IsRecording, Is.False);
            Assert.That(_updateCallbacks, Is.Empty);
            Assert.That(_wakers[0].DisposeCallCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: an update tick encodes due frames while the session keeps recording.
        /// </summary>
        [Test]
        public void EditorUpdate_WhileRecording_EncodesDueFrames()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _now = 0.5;

            _updateCallbacks[0]();

            Assert.That(_host.GetSnapshot().EncodedFrameCount, Is.EqualTo(15));
            Assert.That(_host.IsRecording, Is.True);
            Assert.That(_updateCallbacks.Count, Is.EqualTo(1));
        }

        /// <summary>
        /// What: a tick past the maximum duration finishes the session, unsubscribes the update callback,
        /// saves the last completed recording, and applies retention for the default output folder.
        /// </summary>
        [Test]
        public void EditorUpdate_WhenMaxDurationReached_FinishesSessionAndAppliesRetention()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: true, stopOnPlayModeExit: false);
            _now = 11.0;

            _updateCallbacks[0]();

            LastCompletedRecording lastRecording = LastCompletedRecordingStore.TryRead();
            Assert.That(_host.IsRecording, Is.False);
            Assert.That(_updateCallbacks, Is.Empty);
            Assert.That(_encoders[0].DisposeCallCount, Is.EqualTo(1));
            Assert.That(lastRecording.HasValue, Is.True);
            Assert.That(lastRecording.Snapshot.StoppedBy, Is.EqualTo(RecordVideoConstants.StoppedByMaxDuration));
            Assert.That(_retentionCount, Is.EqualTo(1));
            Assert.That(_host.GetSnapshot().OutputPath, Is.Null);
        }

        /// <summary>
        /// What: when the wake-ups cannot start, Start disposes the encoder, subscribes nothing, and stays idle.
        /// </summary>
        [Test]
        public void Start_WhenTheWakeUpsCannotStart_DisposesEncoderAndStaysIdle()
        {
            _wakerThrows = true;

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
                () => StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false));

            Assert.That(exception.Message, Is.EqualTo("waker failed"));
            Assert.That(_encoders[0].DisposeCallCount, Is.EqualTo(1));
            Assert.That(_updateCallbacks, Is.Empty);
            Assert.That(_host.IsRecording, Is.False);
        }

        /// <summary>
        /// What: the wake-ups end even when closing the encoder fails, so no timer is left running.
        /// </summary>
        [Test]
        public void Stop_WhenClosingTheEncoderFails_StillEndsTheWakeUps()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _encoders[0].DisposeThrows = true;

            Assert.Throws<InvalidOperationException>(() => _host.Stop(RecordVideoConstants.StoppedByCli));

            Assert.That(_wakers[0].DisposeCallCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: when the encoder cannot be created, the most common way a start fails, Start releases the frame source it
        /// was given and stays idle.
        /// </summary>
        [Test]
        public void Start_WhenEncoderCreationThrows_ReleasesTheFrameSource()
        {
            _encoderCreationThrows = true;

            Assert.Throws<InvalidOperationException>(
                () => StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false));

            Assert.That(_frameSources[0].DisposeCallCount, Is.EqualTo(1));
            Assert.That(_host.IsRecording, Is.False);
            Assert.That(_wakers, Is.Empty);
        }

        /// <summary>
        /// What: the frame source is released even when closing the encoder fails, so no paint window is left open.
        /// </summary>
        [Test]
        public void Stop_WhenClosingTheEncoderFails_StillReleasesTheFrameSource()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _encoders[0].DisposeThrows = true;

            Assert.Throws<InvalidOperationException>(() => _host.Stop(RecordVideoConstants.StoppedByCli));

            Assert.That(_frameSources[0].DisposeCallCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: the Editor is woken at the recording's frame rate while it records, and no longer after a CLI stop.
        /// </summary>
        [Test]
        public void Stop_ByCli_EndsTheWakeUpsStartedAtTheFrameRate()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            Assert.That(_wakers.Count, Is.EqualTo(1));
            Assert.That(_wakers[0].FrameRate, Is.EqualTo(30));
            Assert.That(_wakers[0].DisposeCallCount, Is.EqualTo(0));

            _host.Stop(RecordVideoConstants.StoppedByCli);

            Assert.That(_wakers[0].DisposeCallCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: the wake-ups end when the recording stops on its own at its maximum duration.
        /// </summary>
        [Test]
        public void EditorUpdate_WhenMaxDurationReached_EndsTheWakeUps()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _now = 11.0;

            _updateCallbacks[0]();

            Assert.That(_wakers[0].DisposeCallCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: the wake-ups end before an assembly reload, so no timer outlives the recording's domain.
        /// </summary>
        [Test]
        public void OnBeforeAssemblyReload_WhileRecording_EndsTheWakeUps()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            _host.OnBeforeAssemblyReload();

            Assert.That(_wakers[0].DisposeCallCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: a second recording gets its own wake-ups, and stopping it does not end the first one's again.
        /// </summary>
        [Test]
        public void Start_AfterAStoppedRecording_StartsNewWakeUps()
        {
            StartRecording(Path.Combine(_outputDirectory, "first.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _host.Stop(RecordVideoConstants.StoppedByCli);
            StartRecording(Path.Combine(_outputDirectory, "second.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _host.Stop(RecordVideoConstants.StoppedByCli);

            Assert.That(_wakers.Count, Is.EqualTo(2));
            Assert.That(_wakers[0].DisposeCallCount, Is.EqualTo(1));
            Assert.That(_wakers[1].DisposeCallCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: the wake-up timer fires once per output frame (whole milliseconds, rounded down), each firing wakes
        /// the Editor, and the caller gets the timer itself to end them.
        /// </summary>
        [TestCase(1, 1000)]
        [TestCase(30, 33)]
        [TestCase(60, 16)]
        public void StartWakingEditor_RunsATimerAtTheFrameRate(int frameRate, int expectedMilliseconds)
        {
            int wakeCount = 0;
            int intervalMilliseconds = 0;
            Action timerCallback = null;
            FakeEditorWaker timer = new FakeEditorWaker(frameRate);

            IDisposable started = RecordingEditorWaker.Start(
                frameRate,
                () => wakeCount++,
                (callback, milliseconds) =>
                {
                    timerCallback = callback;
                    intervalMilliseconds = milliseconds;
                    return timer;
                });
            timerCallback();
            timerCallback();

            Assert.That(intervalMilliseconds, Is.EqualTo(expectedMilliseconds));
            Assert.That(wakeCount, Is.EqualTo(2));
            Assert.That(started, Is.SameAs(timer));
        }

        /// <summary>
        /// What: an update tick without a session does nothing.
        /// </summary>
        [Test]
        public void OnEditorUpdate_WithoutSession_DoesNothing()
        {
            _host.OnEditorUpdate();

            Assert.That(_host.IsRecording, Is.False);
            Assert.That(_unsubscribeCount, Is.EqualTo(0));
        }

        /// <summary>
        /// What: a CLI stop returns the stopped snapshot, does not save it as the last completed recording,
        /// and skips retention for a caller-chosen output path.
        /// </summary>
        [Test]
        public void Stop_ByCli_ReturnsStoppedSnapshotWithoutSavingOrRetention()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            VideoRecordingSnapshot snapshot = _host.Stop(RecordVideoConstants.StoppedByCli);

            Assert.That(snapshot.IsRecording, Is.False);
            Assert.That(snapshot.StoppedBy, Is.EqualTo(RecordVideoConstants.StoppedByCli));
            Assert.That(_host.IsRecording, Is.False);
            Assert.That(_updateCallbacks, Is.Empty);
            Assert.That(LastCompletedRecordingStore.TryRead().HasValue, Is.False);
            Assert.That(_retentionCount, Is.EqualTo(0));
            Assert.That(_host.GetSnapshot().OutputPath, Is.Null);

            // A stopped session must not linger: a later assembly reload would otherwise save it as a new recording.
            _host.OnBeforeAssemblyReload();

            Assert.That(LastCompletedRecordingStore.TryRead().HasValue, Is.False);
        }

        /// <summary>
        /// What: Stop and GetSnapshot return the default snapshot when nothing is recording.
        /// </summary>
        [Test]
        public void StopAndGetSnapshot_WithoutSession_ReturnDefault()
        {
            Assert.That(_host.Stop(RecordVideoConstants.StoppedByCli).OutputPath, Is.Null);
            Assert.That(_host.GetSnapshot().OutputPath, Is.Null);
        }

        /// <summary>
        /// What: leaving Play Mode stops a Game View recording and saves it as the last completed recording.
        /// </summary>
        [Test]
        public void OnPlayModeStateChanged_ExitingPlayModeWithGameViewRecording_StopsAndSaves()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: true);

            _host.OnPlayModeStateChanged(PlayModeStateChange.ExitingPlayMode);

            Assert.That(_host.IsRecording, Is.False);
            Assert.That(LastCompletedRecordingStore.TryRead().Snapshot.StoppedBy, Is.EqualTo(RecordVideoConstants.StoppedByPlayModeExit));
        }

        /// <summary>
        /// What: a window recording keeps running when Play Mode ends, and other Play Mode transitions are ignored.
        /// </summary>
        [Test]
        public void OnPlayModeStateChanged_WindowRecordingOrOtherTransition_KeepsRecording()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            _host.OnPlayModeStateChanged(PlayModeStateChange.ExitingPlayMode);
            _host.OnPlayModeStateChanged(PlayModeStateChange.EnteredEditMode);

            Assert.That(_host.IsRecording, Is.True);
        }

        /// <summary>
        /// What: a Game View recording ignores Play Mode transitions other than exiting Play Mode.
        /// </summary>
        [Test]
        public void OnPlayModeStateChanged_GameViewRecordingEnteringPlayMode_KeepsRecording()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: true);

            _host.OnPlayModeStateChanged(PlayModeStateChange.EnteredPlayMode);

            Assert.That(_host.IsRecording, Is.True);
        }

        /// <summary>
        /// What: the lifecycle callbacks do nothing when no recording is active.
        /// </summary>
        [Test]
        public void LifecycleCallbacks_WithoutSession_DoNothing()
        {
            _host.OnPlayModeStateChanged(PlayModeStateChange.ExitingPlayMode);
            _host.OnBeforeAssemblyReload();
            _host.OnEditorQuitting();

            Assert.That(_unsubscribeCount, Is.EqualTo(0));
            Assert.That(LastCompletedRecordingStore.TryRead().HasValue, Is.False);
        }

        /// <summary>
        /// What: an assembly reload stops the recording and saves it as the last completed recording.
        /// </summary>
        [Test]
        public void OnBeforeAssemblyReload_WhileRecording_StopsAndSaves()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            _host.OnBeforeAssemblyReload();

            Assert.That(_host.IsRecording, Is.False);
            Assert.That(LastCompletedRecordingStore.TryRead().Snapshot.StoppedBy, Is.EqualTo(RecordVideoConstants.StoppedByAssemblyReload));
        }

        /// <summary>
        /// What: an Editor quit stops the recording without saving it, because SessionState does not survive a quit.
        /// </summary>
        [Test]
        public void OnEditorQuitting_WhileRecording_StopsWithoutSaving()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            _host.OnEditorQuitting();

            Assert.That(_host.IsRecording, Is.False);
            Assert.That(_encoders[0].DisposeCallCount, Is.EqualTo(1));
            Assert.That(LastCompletedRecordingStore.TryRead().HasValue, Is.False);
        }

        /// <summary>
        /// What: Mark while recording marks the session's analyzer with the elapsed time and returns true.
        /// </summary>
        [Test]
        public void Mark_WhileRecording_MarksSession()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _now = 0.75;

            bool marked = _host.Mark();

            Assert.That(marked, Is.True);
            Assert.That(_analyzers[0].MarkSeconds, Is.EqualTo(new[] { 0.75 }));
            Assert.That(_host.GetSnapshot().MarkSeconds, Is.EqualTo(new[] { 0.75 }));
        }

        /// <summary>
        /// What: Mark without a recording, or after the recording stopped, returns false.
        /// </summary>
        [Test]
        public void Mark_WithoutRecording_ReturnsFalse()
        {
            Assert.That(_host.Mark(), Is.False);

            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _host.Stop(RecordVideoConstants.StoppedByCli);

            Assert.That(_host.Mark(), Is.False);
            Assert.That(_analyzers[0].MarkSeconds, Is.Empty);
        }

        /// <summary>
        /// What: an automatic stop saves the analysis path with the last completed recording, so the next
        /// stop or status can report the analysis.
        /// </summary>
        [Test]
        public void AutoStop_SavesAnalysisPathToLastCompleted()
        {
            string outputPath = Path.Combine(_outputDirectory, "clip.mp4");
            StartRecording(outputPath, usedDefaultOutputPath: false, stopOnPlayModeExit: false);
            _now = 11.0;

            _updateCallbacks[0]();

            LastCompletedRecording lastRecording = LastCompletedRecordingStore.TryRead();
            Assert.That(_analyzers[0].FinishCallCount, Is.EqualTo(1));
            Assert.That(lastRecording.Snapshot.Analysis, Is.Not.Null);
            Assert.That(lastRecording.Snapshot.Analysis.Path, Is.EqualTo(RecordVideoSidecarPaths.Analysis(outputPath)));
        }

        /// <summary>
        /// What: an assembly reload finishes the analysis before the recording is saved as the last completed one.
        /// </summary>
        [Test]
        public void OnBeforeAssemblyReload_FinishesAnalysis()
        {
            string outputPath = Path.Combine(_outputDirectory, "clip.mp4");
            StartRecording(outputPath, usedDefaultOutputPath: false, stopOnPlayModeExit: false);

            _host.OnBeforeAssemblyReload();

            Assert.That(_analyzers[0].FinishCallCount, Is.EqualTo(1));
            Assert.That(LastCompletedRecordingStore.TryRead().Snapshot.Analysis.Path, Is.EqualTo(RecordVideoSidecarPaths.Analysis(outputPath)));
        }

        /// <summary>
        /// Verifies a start with an audio sample rate gives the encoder an audio track and builds the audio from that encoder.
        /// </summary>
        [Test]
        public void Start_WithAudioSampleRate_CreatesAudioFromTheEncoder()
        {
            FakeGameViewFrameSource frameSource = new FakeGameViewFrameSource();
            _frameSources.Add(frameSource);

            _host.Start(
                frameRate: 30,
                maxDurationSeconds: 10,
                Path.Combine(_outputDirectory, "clip.mp4"),
                usedDefaultOutputPath: false,
                width: 4,
                height: 2,
                frameSource,
                stopOnPlayModeExit: true,
                RecordVideoQuality.high,
                48000,
                null);

            Assert.That(_encoderAudioSampleRates, Is.EqualTo(new List<int> { 48000 }));
            Assert.That(_audioRequests.Count, Is.EqualTo(1));
            Assert.That(_audioRequests[0].sampleRate, Is.EqualTo(48000));
            Assert.That(_audioRequests[0].frameRate, Is.EqualTo(30));
            Assert.That(_audioRequests[0].sink, Is.SameAs(_encoders[0]));
        }

        /// <summary>
        /// Verifies a start without audio makes an encoder without an audio track and builds no audio.
        /// </summary>
        [Test]
        public void Start_WithoutAudio_CreatesNoAudio()
        {
            StartRecording(Path.Combine(_outputDirectory, "clip.mp4"), usedDefaultOutputPath: false, stopOnPlayModeExit: true);

            Assert.That(_encoderAudioSampleRates, Is.EqualTo(new List<int> { 0 }));
            Assert.That(_audioRequests, Is.Empty);
        }

        private VideoRecordingSnapshot StartRecording(string outputPath, bool usedDefaultOutputPath, bool stopOnPlayModeExit)
        {
            FakeGameViewFrameSource frameSource = new FakeGameViewFrameSource();
            _frameSources.Add(frameSource);
            return _host.Start(
                frameRate: 30,
                maxDurationSeconds: 10,
                outputPath,
                usedDefaultOutputPath,
                width: 4,
                height: 2,
                frameSource,
                stopOnPlayModeExit,
                RecordVideoQuality.high,
                0,
                null);
        }

        private IVideoFrameEncoder CreateEncoder(
            string outputPath,
            int width,
            int height,
            int frameRate,
            bool useVp8,
            RecordVideoQuality quality,
            int audioSampleRate)
        {
            _encoderRequests.Add(new EncoderRequest(outputPath, width, height, frameRate, useVp8, quality));
            _encoderAudioSampleRates.Add(audioSampleRate);
            if (_encoderCreationThrows)
            {
                throw new InvalidOperationException("encoder creation failed");
            }

            FakeVideoFrameEncoder encoder = new(width, height);
            _encoders.Add(encoder);
            return encoder;
        }

        // Records the request; the session runs without audio, since these tests cover the host's wiring only.
        private RecordingAudio CreateAudio(int sampleRate, int frameRate, IAudioSampleSink sink)
        {
            _audioRequests.Add((sampleRate, frameRate, sink));
            return null;
        }

        private IRecordingFrameAnalyzer CreateAnalyzer(int width, int height)
        {
            FakeRecordingFrameAnalyzer analyzer = new FakeRecordingFrameAnalyzer();
            _analyzers.Add(analyzer);
            return analyzer;
        }

        private double ReadClock()
        {
            if (_clockThrows)
            {
                throw new InvalidOperationException("clock failed");
            }

            return _now;
        }

        private static VideoRecordingSnapshot CreateStoppedSnapshot()
        {
            return new VideoRecordingSnapshot(
                "previous.mp4",
                4,
                2,
                30,
                1,
                0,
                1.0,
                RecordVideoConstants.StoppedByMaxDuration,
                false,
                "high",
                null,
                null,
                null);
        }

        private readonly struct EncoderRequest
        {
            public EncoderRequest(
                string outputPath,
                int width,
                int height,
                int frameRate,
                bool useVp8,
                RecordVideoQuality quality)
            {
                OutputPath = outputPath;
                Width = width;
                Height = height;
                FrameRate = frameRate;
                UseVp8 = useVp8;
                Quality = quality;
            }

            public string OutputPath { get; }
            public int Width { get; }
            public int Height { get; }
            public int FrameRate { get; }
            public bool UseVp8 { get; }
            public RecordVideoQuality Quality { get; }
        }

        private sealed class FakeEditorWaker : IDisposable
        {
            internal FakeEditorWaker(int frameRate)
            {
                FrameRate = frameRate;
            }

            internal int FrameRate { get; }

            internal int DisposeCallCount { get; private set; }

            public void Dispose()
            {
                DisposeCallCount++;
            }
        }

        private sealed class FakeVideoFrameEncoder : IVideoFrameEncoder, IAudioSampleSink
        {
            public FakeVideoFrameEncoder(int width, int height)
            {
                Width = width;
                Height = height;
            }

            internal int DisposeCallCount { get; private set; }

            internal bool DisposeThrows { get; set; }

            public int Width { get; }

            public int Height { get; }

            public bool AddFrame(Texture2D texture)
            {
                return true;
            }

            public bool AddSamples(float[] interleaved, int frameCount)
            {
                return true;
            }

            public void Dispose()
            {
                DisposeCallCount++;
                if (DisposeThrows)
                {
                    throw new InvalidOperationException("encoder dispose failed");
                }
            }
        }

        private sealed class FakeRecordingFrameAnalyzer : IRecordingFrameAnalyzer
        {
            internal List<double> MarkSeconds { get; } = new List<double>();

            internal int FinishCallCount { get; private set; }

            public void OnCapturedFrame(Texture2D frame, int encodedFrame, double seconds, IReadOnlyList<RecordingTrackSlot> trackSlots)
            {
            }

            public void Mark(double seconds)
            {
                MarkSeconds.Add(seconds);
            }

            public RecordingAnalysisResult Finish(string videoPath, int width, int height, int frameRate, List<RecordingTrackSummary> tracks)
            {
                FinishCallCount++;
                string analysisPath = RecordVideoSidecarPaths.Analysis(videoPath);
                RecordingAnalysisDocument document = new RecordingAnalysisDocument { VideoPath = videoPath };
                RecordingAnalysisDocument.Write(analysisPath, document);
                return new RecordingAnalysisResult(analysisPath, document);
            }
        }

        private sealed class FakeGameViewFrameSource : IGameViewFrameSource
        {
            internal int DisposeCallCount { get; private set; }

            public bool IsSourceClosed => false;

            public bool TryReadFrame(Texture2D destination)
            {
                return true;
            }

            public void Dispose()
            {
                DisposeCallCount++;
            }
        }
    }
}
