using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how a recording session drives its audio: capture ticks, skipped frames, the stop order,
    /// and the audio summary in snapshots.
    /// </summary>
    public sealed class VideoRecordingSessionAudioTests
    {
        private const int SampleRate = 48000;
        private const int FrameRate = 30;

        private List<string> _events;
        private FakeAudioCapture _capture;
        private AudioSampleRing _ring;
        private RecordingEncoder _encoder;
        private FrameSource _frameSource;
        private VideoRecordingSession _session;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            _now = 0.0;
            _events = new List<string>();
            _capture = new FakeAudioCapture(_events);
            _ring = new AudioSampleRing(SampleRate * 2);
            _encoder = new RecordingEncoder(_events);
            _frameSource = new FrameSource();
            RecordingAudioLoudness loudness = new RecordingAudioLoudness(SampleRate);
            RecordingAudioTimeline timeline = new RecordingAudioTimeline(SampleRate, FrameRate, _ring, _encoder, loudness);
            _session = CreateSession(new RecordingAudio(_capture, timeline, loudness));
        }

        [TearDown]
        public void TearDown()
        {
            _session?.Stop("teardown");
            _session = null;
        }

        /// <summary>
        /// Verifies every recording tick gives the capture a chance to reattach to a new AudioListener.
        /// </summary>
        [Test]
        public void Tick_WithAudio_TicksTheCaptureEveryUpdate()
        {
            _session.Tick();
            _now = 0.01;
            _session.Tick();
            _now = 0.1;
            _session.Tick();

            Assert.That(_capture.TickCount, Is.EqualTo(3));
        }

        /// <summary>
        /// Verifies frames that could not be read keep their audio out of the file.
        /// </summary>
        [Test]
        public void Tick_WhenTheFrameCannotBeRead_KeepsThatAudioOutOfTheFile()
        {
            WriteTone(SampleRate / 10);
            _frameSource.ReadSucceeds = false;
            _now = 0.1;

            _session.Tick();

            Assert.That(_session.Snapshot().SkippedFrameCount, Is.EqualTo(3));
            Assert.That(_encoder.SampleFrames, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies a frame that takes long to encode, as the first one does, costs no audio: the sound that arrived
        /// meanwhile is compared with the time after encoding, not with the time the tick began.
        /// </summary>
        [Test]
        public void Tick_WhenEncodingIsSlow_KeepsTheAudioThatArrivedMeanwhile()
        {
            const double tickStart = 0.034;
            const double encodeSeconds = 0.15;
            WriteTone((int)(tickStart * SampleRate));
            _encoder.OnFirstFrame = () =>
            {
                _now += encodeSeconds;
                WriteTone((int)(encodeSeconds * SampleRate));
            };
            _now = tickStart;

            _session.Tick();
            _session.Tick();
            _session.Stop("cli");

            Assert.That(_session.Snapshot().EncodedFrameCount, Is.EqualTo(5));
            Assert.That(_session.Snapshot().Audio.SilenceInsertedSeconds, Is.EqualTo(0.0));
        }

        /// <summary>
        /// Verifies stopping detaches the capture and writes the last frames' audio before the encoder closes.
        /// </summary>
        [Test]
        public void Stop_WithAudio_WritesTheLastAudioBeforeTheEncoderCloses()
        {
            _now = 0.1;
            _session.Tick();

            _session.Stop("cli");

            Assert.That(_encoder.SampleFrames, Is.EqualTo(SampleRate / 10));
            int captureStop = _events.IndexOf("capture-stop");
            int lastSamples = _events.LastIndexOf("samples");
            int dispose = _events.IndexOf("dispose");
            Assert.That(captureStop, Is.GreaterThanOrEqualTo(0));
            Assert.That(captureStop, Is.LessThan(dispose));
            Assert.That(lastSamples, Is.LessThan(dispose));
        }

        /// <summary>
        /// Verifies the sound is reported after the stop, and not before, when it is not measured yet.
        /// </summary>
        [Test]
        public void Snapshot_WithTone_ReportsTheSoundAfterStop()
        {
            WriteTone(SampleRate / 10);
            _now = 0.1;
            _session.Tick();

            RecordedAudioSummary whileRecording = _session.Snapshot().Audio;
            _session.Stop("cli");
            RecordedAudioSummary afterStop = _session.Snapshot().Audio;

            Assert.That(whileRecording, Is.Null);
            Assert.That(afterStop.SampleRate, Is.EqualTo(SampleRate));
            Assert.That(afterStop.Silent, Is.False);
            Assert.That(afterStop.PeakDbfs, Is.EqualTo(-20.0));
            Assert.That(afterStop.RejectedSeconds, Is.EqualTo(0.0));
        }

        /// <summary>
        /// Verifies a recording without an audio track reports no audio.
        /// </summary>
        [Test]
        public void Snapshot_WithoutAudio_HasNoAudio()
        {
            _session.Stop("teardown");
            _session = CreateSession(null);

            _now = 0.1;
            _session.Tick();

            Assert.That(_session.Snapshot().Audio, Is.Null);
        }

        private VideoRecordingSession CreateSession(RecordingAudio audio)
        {
            return new VideoRecordingSession(
                _encoder,
                _frameSource,
                () => _now,
                FrameRate,
                60.0,
                "/tmp/gameview.mp4",
                RecordVideoQuality.medium,
                new NullAnalyzer(),
                audio,
                null);
        }

        private void WriteTone(int frames)
        {
            float[] samples = new float[frames * 2];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = 0.1f;
            }

            _ring.Write(samples, 2);
        }

        /// <summary>
        /// Counts capture ticks and logs when the capture is stopped.
        /// </summary>
        private sealed class FakeAudioCapture : IPlayModeAudioCapture
        {
            private readonly List<string> _events;

            internal FakeAudioCapture(List<string> events)
            {
                _events = events;
            }

            internal int TickCount { get; private set; }

            public void Tick()
            {
                TickCount++;
            }

            public void Stop()
            {
                _events.Add("capture-stop");
            }
        }

        /// <summary>
        /// Encoder with an audio track that logs audio writes and its disposal.
        /// </summary>
        private sealed class RecordingEncoder : IVideoFrameEncoder, IAudioSampleSink
        {
            private readonly List<string> _events;

            internal RecordingEncoder(List<string> events)
            {
                _events = events;
            }

            internal int SampleFrames { get; private set; }

            internal System.Action OnFirstFrame { get; set; }

            public int Width => 2;

            public int Height => 2;

            public bool AddFrame(Texture2D texture)
            {
                System.Action onFirstFrame = OnFirstFrame;
                OnFirstFrame = null;
                onFirstFrame?.Invoke();
                return true;
            }

            public bool AddSamples(float[] interleaved, int frameCount)
            {
                _events.Add("samples");
                SampleFrames += frameCount;
                return true;
            }

            public void Dispose()
            {
                _events.Add("dispose");
            }
        }

        private sealed class FrameSource : IGameViewFrameSource
        {
            internal bool ReadSucceeds { get; set; } = true;

            public bool IsSourceClosed => false;

            public bool TryReadFrame(Texture2D destination)
            {
                return ReadSucceeds;
            }

            public void Dispose()
            {
            }
        }

        private sealed class NullAnalyzer : IRecordingFrameAnalyzer
        {
            public void OnCapturedFrame(Texture2D frame, int encodedFrame, double seconds, IReadOnlyList<RecordingTrackSlot> trackSlots)
            {
            }

            public void Mark(double seconds)
            {
            }

            public RecordingAnalysisResult Finish(string videoPath, int width, int height, int frameRate, List<RecordingTrackSummary> tracks)
            {
                return null;
            }
        }
    }
}
