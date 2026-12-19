using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Owns the single active video recording and its Editor lifecycle reactions.
    /// The encoder, clock, update subscription, and default-folder retention are injected
    /// so the lifecycle can be tested without encoding video or registering real Editor callbacks.
    /// </summary>
    internal sealed class RecordVideoSessionHost
    {
        private readonly Func<string, int, int, int, bool, RecordVideoQuality, int, IVideoFrameEncoder> _createEncoder;
        private readonly Func<double> _clock;
        private readonly Action<EditorApplication.CallbackFunction> _subscribeUpdate;
        private readonly Action<EditorApplication.CallbackFunction> _unsubscribeUpdate;
        private readonly Action _applyDefaultDirectoryRetention;
        private readonly Func<int, int, IRecordingFrameAnalyzer> _createAnalyzer;
        private readonly Func<int, IDisposable> _startWakingEditor;
        private readonly Func<int, int, IAudioSampleSink, RecordingAudio> _createAudio;
        private VideoRecordingSession _session;
        private IDisposable _editorWaker;
        private bool _usedDefaultOutputPath;
        private bool _stopOnPlayModeExit;

        internal RecordVideoSessionHost(
            Func<string, int, int, int, bool, RecordVideoQuality, int, IVideoFrameEncoder> createEncoder,
            Func<double> clock,
            Action<EditorApplication.CallbackFunction> subscribeUpdate,
            Action<EditorApplication.CallbackFunction> unsubscribeUpdate,
            Action applyDefaultDirectoryRetention,
            Func<int, int, IRecordingFrameAnalyzer> createAnalyzer,
            Func<int, IDisposable> startWakingEditor,
            Func<int, int, IAudioSampleSink, RecordingAudio> createAudio)
        {
            Debug.Assert(createEncoder != null, "createEncoder must not be null");
            Debug.Assert(clock != null, "clock must not be null");
            Debug.Assert(subscribeUpdate != null, "subscribeUpdate must not be null");
            Debug.Assert(unsubscribeUpdate != null, "unsubscribeUpdate must not be null");
            Debug.Assert(applyDefaultDirectoryRetention != null, "applyDefaultDirectoryRetention must not be null");
            Debug.Assert(createAnalyzer != null, "createAnalyzer must not be null");
            Debug.Assert(startWakingEditor != null, "startWakingEditor must not be null");
            Debug.Assert(createAudio != null, "createAudio must not be null");

            _createEncoder = createEncoder;
            _clock = clock;
            _subscribeUpdate = subscribeUpdate;
            _unsubscribeUpdate = unsubscribeUpdate;
            _applyDefaultDirectoryRetention = applyDefaultDirectoryRetention;
            _createAnalyzer = createAnalyzer;
            _startWakingEditor = startWakingEditor;
            _createAudio = createAudio;
        }

        internal bool IsRecording => _session != null && _session.Snapshot().IsRecording;

        internal VideoRecordingSnapshot Start(
            int frameRate,
            int maxDurationSeconds,
            string outputPath,
            bool usedDefaultOutputPath,
            int width,
            int height,
            IGameViewFrameSource frameSource,
            bool stopOnPlayModeExit,
            RecordVideoQuality quality,
            int audioSampleRate,
            RecordingTrackPipeline tracks)
        {
            Debug.Assert(!IsRecording, "Start must not run while a recording is already active.");
            Debug.Assert(audioSampleRate >= 0, "audioSampleRate must be zero (no audio) or positive.");
            Debug.Assert(!string.IsNullOrEmpty(outputPath), "outputPath must not be empty.");
            Debug.Assert(width > 0, "encoder width must be a positive even size.");
            Debug.Assert(height > 0, "encoder height must be a positive even size.");
            Debug.Assert((width & 1) == 0, "encoder width must be even.");
            Debug.Assert((height & 1) == 0, "encoder height must be even.");

            IVideoFrameEncoder encoder = null;
            RecordingAudio audio = null;
            try
            {
                string directory = Path.GetDirectoryName(outputPath);
                Debug.Assert(!string.IsNullOrEmpty(directory), "outputPath must include a directory.");
                Directory.CreateDirectory(directory);

                bool useVp8 = string.Equals(
                    Path.GetExtension(outputPath),
                    RecordVideoConstants.WebmExtension,
                    StringComparison.OrdinalIgnoreCase);
                // width x height is the game frame; the --track band, if any, is encoded below it.
                encoder = _createEncoder(
                    outputPath,
                    width,
                    height + (tracks?.BandHeight ?? 0),
                    frameRate,
                    useVp8,
                    quality,
                    audioSampleRate);
                audio = CreateAudio(encoder, audioSampleRate, frameRate);
                // Started before the session exists, so a failure here leaves no half-started recording behind.
                _editorWaker = _startWakingEditor(frameRate);
                _session = new VideoRecordingSession(
                    encoder,
                    frameSource,
                    _clock,
                    frameRate,
                    maxDurationSeconds,
                    outputPath,
                    quality,
                    _createAnalyzer(width, height),
                    audio,
                    tracks);
                _usedDefaultOutputPath = usedDefaultOutputPath;
                _stopOnPlayModeExit = stopOnPlayModeExit;
                LastCompletedRecordingStore.Clear();
                _unsubscribeUpdate(OnEditorUpdate);
                _subscribeUpdate(OnEditorUpdate);
                return _session.Snapshot();
            }
            finally
            {
                // Why the frame source too: Start owns it from the call on, and the session that would release it does
                // not exist.
                if (_session == null)
                {
                    StopWakingEditor();
                    frameSource.Dispose();
                    audio?.Abandon();
                    encoder?.Dispose();
                    tracks?.Dispose();
                }
            }
        }

        private RecordingAudio CreateAudio(IVideoFrameEncoder encoder, int audioSampleRate, int frameRate)
        {
            if (audioSampleRate == 0)
            {
                return null;
            }

            IAudioSampleSink sink = encoder as IAudioSampleSink;
            Debug.Assert(sink != null, "An encoder made with an audio track must take audio samples.");
            return _createAudio(audioSampleRate, frameRate, sink);
        }

        internal VideoRecordingSnapshot Stop(string reason)
        {
            if (_session == null)
            {
                return default;
            }

            // Before the stop, which can throw while it closes the encoder and would leave the timer running.
            StopWakingEditor();
            _session.Stop(reason);
            return FinishStoppedSession(reason);
        }

        /// <summary>
        /// Marks the running recording; returns false when nothing is recording.
        /// </summary>
        internal bool Mark()
        {
            if (!IsRecording)
            {
                return false;
            }

            _session.Mark();
            return true;
        }

        internal VideoRecordingSnapshot GetSnapshot()
        {
            if (_session == null)
            {
                return default;
            }

            return _session.Snapshot();
        }

        internal void OnEditorUpdate()
        {
            if (_session == null)
            {
                return;
            }

            VideoRecordingSession session = _session;
            session.Tick();
            // Tick can reach Editor code that stops this recording (and even starts another) through the host;
            // the stop already finished it then, and the current session is not this one any more.
            if (!ReferenceEquals(_session, session) || session.Snapshot().IsRecording)
            {
                return;
            }

            FinishStoppedSession(session.Snapshot().StoppedBy);
        }

        private VideoRecordingSnapshot FinishStoppedSession(string reason)
        {
            StopWakingEditor();
            _unsubscribeUpdate(OnEditorUpdate);
            VideoRecordingSnapshot snapshot = _session.Snapshot();
            try
            {
                // SessionState does not survive an Editor quit, so saving there on quit is a dead write.
                if (reason != RecordVideoConstants.StoppedByCli
                    && reason != RecordVideoConstants.StoppedByEditorQuit)
                {
                    LastCompletedRecordingStore.Save(snapshot);
                }

                if (_usedDefaultOutputPath)
                {
                    _applyDefaultDirectoryRetention();
                }

                return snapshot;
            }
            finally
            {
                _session = null;
                _usedDefaultOutputPath = false;
                _stopOnPlayModeExit = false;
            }
        }

        private void StopWakingEditor()
        {
            if (_editorWaker == null)
            {
                return;
            }

            _editorWaker.Dispose();
            _editorWaker = null;
        }

        internal void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode)
            {
                return;
            }

            if (_session == null)
            {
                return;
            }

            // A window recording is independent of Play Mode, so only a Game View recording
            // stops when Play Mode ends.
            if (!_stopOnPlayModeExit)
            {
                return;
            }

            Stop(RecordVideoConstants.StoppedByPlayModeExit);
        }

        internal void OnBeforeAssemblyReload()
        {
            if (_session == null)
            {
                return;
            }

            Stop(RecordVideoConstants.StoppedByAssemblyReload);
        }

        internal void OnEditorQuitting()
        {
            if (_session == null)
            {
                return;
            }

            Stop(RecordVideoConstants.StoppedByEditorQuit);
        }
    }
}
