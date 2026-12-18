using System;
using System.Collections.Generic;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Owns one recording: pacing, encode/skip counts, and encoder lifetime.
    /// </summary>
    internal sealed class VideoRecordingSession
    {
        private readonly IVideoFrameEncoder _encoder;
        private readonly IGameViewFrameSource _frameSource;
        private readonly Func<double> _clock;
        private readonly int _frameRate;
        private readonly double _maxDurationSeconds;
        private readonly string _outputPath;
        private readonly RecordVideoQuality _quality;
        private readonly double _startedAt;
        private readonly IRecordingFrameAnalyzer _analyzer;
        // Null when the recording has no audio track.
        private readonly RecordingAudio _audio;
        private readonly List<double> _markSeconds = new List<double>();
        private Texture2D _frameTexture;
        private int _encodedFrameCount;
        private int _skippedFrameCount;
        private bool _stopped;
        private string _stoppedBy;
        private double _elapsedAtStop;
        private RecordingAnalysisResult _analysis;

        internal VideoRecordingSession(
            IVideoFrameEncoder encoder,
            IGameViewFrameSource frameSource,
            Func<double> clock,
            int frameRate,
            double maxDurationSeconds,
            string outputPath,
            RecordVideoQuality quality,
            IRecordingFrameAnalyzer analyzer,
            RecordingAudio audio)
        {
            Debug.Assert(encoder.Width > 0, "encoder width must be positive.");
            Debug.Assert(encoder.Height > 0, "encoder height must be positive.");
            Debug.Assert(analyzer != null, "analyzer must not be null.");

            _encoder = encoder;
            _frameSource = frameSource;
            _clock = clock;
            _frameRate = frameRate;
            _maxDurationSeconds = maxDurationSeconds;
            _outputPath = outputPath;
            _quality = quality;
            _analyzer = analyzer;
            _audio = audio;
            _startedAt = clock();
            _frameTexture = new Texture2D(encoder.Width, encoder.Height, TextureFormat.RGBA32, false);
            // A texture created during Play Mode is destroyed when Play Mode ends, and a window
            // recording outlives Play Mode, so the frame texture must not be owned by the scene.
            _frameTexture.hideFlags = HideFlags.HideAndDontSave;
        }

        internal void Tick()
        {
            if (_stopped)
            {
                return;
            }

            // Unity's null comparison reports a destroyed texture. Reading through it would throw
            // on every editor update and break the update delegate chain for every other subscriber.
            if (_frameTexture == null)
            {
                VibeLogger.LogError(
                    "record_video_frame_texture_lost",
                    "The recording frame texture was destroyed, so the recording was stopped.");
                Stop(RecordVideoConstants.StoppedByFrameTextureLost);
                return;
            }

            double elapsed = _clock() - _startedAt;
            if (elapsed >= _maxDurationSeconds)
            {
                Stop(RecordVideoConstants.StoppedByMaxDuration);
                return;
            }

            // Checked after max-duration so a run that hits both still reports max-duration,
            // and before FramesDue so a closed window's frames are not counted as skips.
            if (_frameSource.IsSourceClosed)
            {
                Stop(RecordVideoConstants.StoppedByWindowClosed);
                return;
            }

            _audio?.Tick();
            int due = VideoRecordingFramePacer.FramesDue(
                elapsed,
                _frameRate,
                _encodedFrameCount + _skippedFrameCount);
            if (due == 0)
            {
                // Audio keeps draining between frames, so a low frame rate does not pile it up.
                AdvanceAudio();
                return;
            }

            if (!_frameSource.TryReadFrame(_frameTexture))
            {
                SkipFrames(due);
                AdvanceAudio();
                return;
            }

            // Analyzed once per captured frame, before the repeats below: a slow Editor repeats the
            // same frame to keep pace, and counting those repeats as still frames would read as stutter.
            _analyzer.OnCapturedFrame(_frameTexture, _encodedFrameCount, elapsed);
            EncodeFrames(due);
            // After the frames, so this tick's slots can take their audio and free room in the queue.
            AdvanceAudio();
        }

        // Reads the clock again instead of taking the tick's start time: encoding the first frame alone took 0.15 s,
        // and the sound that arrived meanwhile would look ahead of the recording and be dropped.
        private void AdvanceAudio()
        {
            _audio?.Advance(_clock() - _startedAt);
        }

        private void SkipFrames(int count)
        {
            _skippedFrameCount += count;
            for (int i = 0; i < count; i++)
            {
                _audio?.OnSlot(false);
            }
        }

        private void EncodeFrames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                bool encoded = _encoder.AddFrame(_frameTexture);
                if (encoded)
                {
                    _encodedFrameCount++;
                }
                else
                {
                    _skippedFrameCount++;
                }

                _audio?.OnSlot(encoded);
            }
        }

        internal void Stop(string reason)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            _stoppedBy = reason;
            _elapsedAtStop = _clock() - _startedAt;
            // Why before the encoder: closing the encoder can throw, and the source may hold a window open.
            _frameSource.Dispose();
            try
            {
                // Before the encoder closes, so the last frames' audio still reaches the file.
                _audio?.Finish();
            }
            finally
            {
                _encoder.Dispose();
            }

            FinishAnalysis();
            UnityEngine.Object.DestroyImmediate(_frameTexture);
            _frameTexture = null;
        }

        internal void Mark()
        {
            if (_stopped)
            {
                return;
            }

            double elapsed = _clock() - _startedAt;
            _markSeconds.Add(elapsed);
            _analyzer.Mark(elapsed);
        }

        private void FinishAnalysis()
        {
            // The analysis is newer than the recording itself, so its failure must not cost the video.
            try
            {
                _analysis = _analyzer.Finish(_outputPath, _encoder.Width, _encoder.Height, _frameRate);
            }
            catch (Exception exception)
            {
                VibeLogger.LogError(
                    "record_video_analysis_failed",
                    "Analyzing the recorded frames failed; the video was kept without the analysis.",
                    new { Error = exception.Message });
                _analysis = null;
            }
        }

        internal Texture2D FrameTextureForTests => _frameTexture;

        internal VideoRecordingSnapshot Snapshot()
        {
            double elapsed = _stopped ? _elapsedAtStop : _clock() - _startedAt;
            return new VideoRecordingSnapshot(
                _outputPath,
                _encoder.Width,
                _encoder.Height,
                _frameRate,
                _encodedFrameCount,
                _skippedFrameCount,
                elapsed,
                _stoppedBy,
                !_stopped,
                _quality.ToString(),
                _analysis,
                _markSeconds.ToArray(),
                _audio?.Summary);
        }
    }
}
