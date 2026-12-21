using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Persists the last automatically stopped recording across domain reload.
    /// </summary>
    internal static class LastCompletedRecordingStore
    {
        private const string KeyPrefix = "io.github.hatayama.uloopmcp.recordVideo.lastCompleted.";
        private const string OutputPathKey = KeyPrefix + "outputPath";
        private const string WidthKey = KeyPrefix + "width";
        private const string HeightKey = KeyPrefix + "height";
        private const string FrameRateKey = KeyPrefix + "frameRate";
        private const string EncodedFrameCountKey = KeyPrefix + "encodedFrameCount";
        private const string SkippedFrameCountKey = KeyPrefix + "skippedFrameCount";
        private const string ElapsedSecondsKey = KeyPrefix + "elapsedSeconds";
        private const string StoppedByKey = KeyPrefix + "stoppedBy";
        private const string QualityKey = KeyPrefix + "quality";
        private const string ReportedKey = KeyPrefix + "reported";
        // Only the sidecar path is kept: the analysis itself lives in that file and is read back from it.
        private const string AnalysisPathKey = KeyPrefix + "analysisPath";
        // The audio summary exists only in memory, so it is kept whole as JSON; empty means no audio track.
        private const string AudioKey = KeyPrefix + "audio";
        // Kept apart from the sidecar so the encoded size stays explainable even when the analysis failed.
        private const string TrackBandHeightKey = KeyPrefix + "trackBandHeight";

        internal static void Save(VideoRecordingSnapshot snapshot)
        {
            Debug.Assert(!string.IsNullOrEmpty(snapshot.OutputPath), "snapshot output path must not be empty.");
            Debug.Assert(!string.IsNullOrEmpty(snapshot.StoppedBy), "snapshot stop reason must not be empty.");

            SessionState.SetString(OutputPathKey, snapshot.OutputPath);
            SessionState.SetInt(WidthKey, snapshot.Width);
            SessionState.SetInt(HeightKey, snapshot.Height);
            SessionState.SetInt(FrameRateKey, snapshot.FrameRate);
            SessionState.SetInt(EncodedFrameCountKey, snapshot.EncodedFrameCount);
            SessionState.SetInt(SkippedFrameCountKey, snapshot.SkippedFrameCount);
            SessionState.SetFloat(ElapsedSecondsKey, (float)snapshot.ElapsedSeconds);
            SessionState.SetString(StoppedByKey, snapshot.StoppedBy);
            SessionState.SetString(QualityKey, snapshot.Quality);
            SessionState.SetString(AnalysisPathKey, snapshot.Analysis?.Path ?? string.Empty);
            SessionState.SetString(
                AudioKey,
                snapshot.Audio == null ? string.Empty : JsonConvert.SerializeObject(snapshot.Audio));
            SessionState.SetInt(TrackBandHeightKey, snapshot.TrackBandHeight);
            SessionState.SetInt(ReportedKey, 0);
        }

        internal static LastCompletedRecording TryRead()
        {
            string outputPath = SessionState.GetString(OutputPathKey, string.Empty);
            if (string.IsNullOrEmpty(outputPath))
            {
                return LastCompletedRecording.Empty;
            }

            RecordingAnalysisResult analysis = ReadAnalysis(SessionState.GetString(AnalysisPathKey, string.Empty));
            VideoRecordingSnapshot snapshot = new VideoRecordingSnapshot(
                outputPath,
                SessionState.GetInt(WidthKey, 0),
                SessionState.GetInt(HeightKey, 0),
                SessionState.GetInt(FrameRateKey, 0),
                SessionState.GetInt(EncodedFrameCountKey, 0),
                SessionState.GetInt(SkippedFrameCountKey, 0),
                SessionState.GetFloat(ElapsedSecondsKey, 0f),
                SessionState.GetString(StoppedByKey, string.Empty),
                false,
                SessionState.GetString(QualityKey, string.Empty),
                analysis,
                analysis?.Document.MarkSeconds,
                ReadAudio(SessionState.GetString(AudioKey, string.Empty)),
                SessionState.GetInt(TrackBandHeightKey, 0));
            bool isReported = SessionState.GetInt(ReportedKey, 0) != 0;
            return new LastCompletedRecording(snapshot, isReported);
        }

        internal static void MarkReported()
        {
            SessionState.SetInt(ReportedKey, 1);
        }

        internal static void Clear()
        {
            SessionState.SetString(OutputPathKey, string.Empty);
            SessionState.SetInt(WidthKey, 0);
            SessionState.SetInt(HeightKey, 0);
            SessionState.SetInt(FrameRateKey, 0);
            SessionState.SetInt(EncodedFrameCountKey, 0);
            SessionState.SetInt(SkippedFrameCountKey, 0);
            SessionState.SetFloat(ElapsedSecondsKey, 0f);
            SessionState.SetString(StoppedByKey, string.Empty);
            SessionState.SetString(QualityKey, string.Empty);
            SessionState.SetString(AnalysisPathKey, string.Empty);
            SessionState.SetString(AudioKey, string.Empty);
            SessionState.SetInt(TrackBandHeightKey, 0);
            SessionState.SetInt(ReportedKey, 0);
        }

        private static RecordedAudioSummary ReadAudio(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            return JsonConvert.DeserializeObject<RecordedAudioSummary>(json);
        }

        private static RecordingAnalysisResult ReadAnalysis(string analysisPath)
        {
            RecordingAnalysisDocument document = RecordingAnalysisDocument.TryRead(analysisPath);
            if (document == null)
            {
                return null;
            }

            return new RecordingAnalysisResult(analysisPath, document);
        }
    }

    /// <summary>
    /// SessionState view of the last automatically stopped recording.
    /// </summary>
    internal readonly struct LastCompletedRecording
    {
        internal static LastCompletedRecording Empty => new LastCompletedRecording(default, false);

        internal LastCompletedRecording(VideoRecordingSnapshot snapshot, bool isReported)
        {
            Snapshot = snapshot;
            IsReported = isReported;
            HasValue = !string.IsNullOrEmpty(snapshot.OutputPath);
        }

        internal VideoRecordingSnapshot Snapshot { get; }

        internal bool IsReported { get; }

        internal bool HasValue { get; }
    }
}
