using System;
using System.IO;
using System.Threading;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Static facade for the Editor-resident video recording session.
    /// </summary>
    internal static class RecordVideoService
    {
        private static readonly RecordVideoSessionHost ServiceValue = new RecordVideoSessionHost(
            (outputPath, width, height, frameRate, useVp8, quality, audioSampleRate) => new MediaEncoderVideoFrameEncoder(
                outputPath,
                width,
                height,
                frameRate,
                useVp8,
                quality,
                audioSampleRate),
            () => EditorApplication.timeSinceStartup,
            callback => EditorApplication.update += callback,
            callback => EditorApplication.update -= callback,
            ApplyDefaultDirectoryRetention,
            (width, height) => new RecordingFrameAnalyzer(width, height),
            frameRate => RecordingEditorWaker.Start(frameRate, EditorApplicationTickBridge.SignalTick, StartTimer),
            RecordVideoAudioModule.CreateRecordingAudio);

        internal static bool IsRecording => ServiceValue.IsRecording;

        internal static void InitializeForEditorStartup()
        {
            EditorApplication.playModeStateChanged -= ServiceValue.OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += ServiceValue.OnPlayModeStateChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= ServiceValue.OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += ServiceValue.OnBeforeAssemblyReload;
            EditorApplication.quitting -= ServiceValue.OnEditorQuitting;
            EditorApplication.quitting += ServiceValue.OnEditorQuitting;
        }

        internal static VideoRecordingSnapshot Start(
            int frameRate,
            int maxDurationSeconds,
            string outputPath,
            bool usedDefaultOutputPath,
            int width,
            int height,
            IGameViewFrameSource frameSource,
            bool stopOnPlayModeExit,
            RecordVideoQuality quality,
            bool recordAudio,
            RecordingTrackPipeline tracks)
        {
            // Read once here so the encoder's audio track and the captured audio share one rate.
            int audioSampleRate = recordAudio ? RecordVideoAudioModule.ReadOutputSampleRate() : 0;
            return ServiceValue.Start(
                frameRate,
                maxDurationSeconds,
                outputPath,
                usedDefaultOutputPath,
                width,
                height,
                frameSource,
                stopOnPlayModeExit,
                quality,
                audioSampleRate,
                tracks);
        }

        internal static VideoRecordingSnapshot Stop(string reason)
        {
            return ServiceValue.Stop(reason);
        }

        internal static bool Mark()
        {
            return ServiceValue.Mark();
        }

        internal static VideoRecordingSnapshot GetSnapshot()
        {
            return ServiceValue.GetSnapshot();
        }

        // Disposing the timer does not wait for a callback that is already running. That is fine here: a late wake-up
        // only makes the Editor run its next update sooner.
        private static IDisposable StartTimer(Action callback, int intervalMilliseconds)
        {
            return new Timer(_ => callback(), null, intervalMilliseconds, intervalMilliseconds);
        }

        private static void ApplyDefaultDirectoryRetention()
        {
            string directory = Path.Combine(
                UnityCliLoopPathResolver.GetProjectRoot(),
                UnityCliLoopConstants.OUTPUT_ROOT_DIR,
                UnityCliLoopConstants.VIDEOS_DIR);
            OutputFileRetention.DeleteOldestBeyondLimit(directory, RecordVideoConstants.Mp4SearchPattern);
            OutputFileRetention.DeleteOldestBeyondLimit(directory, RecordVideoConstants.WebmSearchPattern);
            RecordVideoSidecarRetention.DeleteOrphans(directory);
        }
    }
}
