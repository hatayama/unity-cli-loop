using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Executes Start, Stop, Status, and Mark for the record-video tool.
    /// </summary>
    public sealed class RecordVideoUseCase
    {
        private const int WindowLayoutWaitFrames = 2;

        public Task<RecordVideoResponse> ExecuteAsync(RecordVideoSchema parameters, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            if (!Enum.IsDefined(typeof(RecordVideoAction), parameters.Action))
            {
                return Task.FromResult(
                    CreateFailure(parameters.Action, RecordVideoConstants.InvalidActionMessage));
            }

            string trackProblem = RecordingTrackPreflight.FindActionProblem(parameters.Action, parameters.Track);
            if (trackProblem != null)
            {
                return Task.FromResult(CreateFailure(parameters.Action, trackProblem));
            }

            bool isLinux = Application.platform == RuntimePlatform.LinuxEditor;
            if (parameters.Action == RecordVideoAction.stop)
            {
                return Task.FromResult(ExecuteStop());
            }

            if (parameters.Action == RecordVideoAction.status)
            {
                return Task.FromResult(ExecuteStatus());
            }

            if (parameters.Action == RecordVideoAction.mark)
            {
                return Task.FromResult(ExecuteMark());
            }

            return ExecuteStartAsync(parameters, isLinux, ct);
        }

        private static async Task<RecordVideoResponse> ExecuteStartAsync(
            RecordVideoSchema parameters,
            bool isLinux,
            CancellationToken ct)
        {
            bool isWindowRecording = !string.IsNullOrEmpty(parameters.WindowName);
            string audioProblem = RecordVideoAudioPreflight.CheckParameters(
                parameters.Audio,
                isWindowRecording,
                RecordVideoAudioModule.IsAvailable);
            if (audioProblem != null)
            {
                return CreateFailure(RecordVideoAction.start, audioProblem);
            }

            string playModeProblem = FindPlayModeProblem(isWindowRecording);
            if (playModeProblem != null)
            {
                return CreateFailure(RecordVideoAction.start, playModeProblem);
            }

            if (RecordVideoService.IsRecording)
            {
                return CreateResponse(
                    false,
                    RecordVideoConstants.AlreadyRecordingMessage,
                    RecordVideoAction.start,
                    RecordVideoService.GetSnapshot());
            }

            ValidationResult validation = RecordVideoParameterValidator.Validate(
                parameters.FrameRate,
                parameters.MaxDurationSeconds,
                parameters.OutputPath,
                isLinux,
                parameters.ResolutionScale,
                parameters.Quality,
                parameters.MatchMode);
            if (!validation.IsValid)
            {
                return CreateFailure(RecordVideoAction.start, validation.ErrorMessage);
            }

            // Before any source or file work, so a bad spec leaves nothing behind.
            RecordingTrackPlan trackPlan = RecordingTrackPreflight.Prepare(parameters.Track, out string trackError);
            if (trackError != null)
            {
                return CreateFailure(RecordVideoAction.start, trackError);
            }

            if (parameters.Audio)
            {
                audioProblem = await RecordVideoAudioModule.CheckPlayModeAudioAsync(ct).ConfigureAwait(false);
                // The source resolution below touches Editor state before its first await.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                if (audioProblem != null)
                {
                    return CreateFailure(RecordVideoAction.start, audioProblem);
                }
            }

            RecordVideoSourceResolution source = isWindowRecording
                ? await ResolveWindowSourceAsync(parameters, ct).ConfigureAwait(false)
                : await ResolvePlayModeViewSourceAsync(parameters, ct).ConfigureAwait(false);
            return await StartFromSourceAsync(parameters, source, trackPlan, isWindowRecording, isLinux, ct)
                .ConfigureAwait(false);
        }

        // Null when the recording can run. A window recording paints through the Editor loop, so it does not need Play Mode.
        private static string FindPlayModeProblem(bool isWindowRecording)
        {
            if (isWindowRecording)
            {
                return null;
            }

            PlayModeToolPreflightResult preflight = PlayModeToolPreflightService.RequireActive();
            return preflight.IsValid ? null : preflight.ErrorMessage;
        }

        // Owns source.FrameSource until RecordVideoService.Start takes it, so every way out before that releases it.
        private static async Task<RecordVideoResponse> StartFromSourceAsync(
            RecordVideoSchema parameters,
            RecordVideoSourceResolution source,
            RecordingTrackPlan trackPlan,
            bool isWindowRecording,
            bool isLinux,
            CancellationToken ct)
        {
            VideoRecordingSnapshot snapshot;
            bool handedOver = false;
            string sizeNote = null;
            try
            {
                // The source was resolved with ConfigureAwait(false), which leaves the continuation off Unity's context,
                // and everything below touches Editor state.
                await MainThreadSwitcher.SwitchToMainThread(ct);

                if (source.FailureMessage != null)
                {
                    return CreateFailure(RecordVideoAction.start, source.FailureMessage);
                }

                // Re-checked because measuring the audio clock and showing a tab wait, and Play Mode can end meanwhile.
                string playModeProblem = FindPlayModeProblem(isWindowRecording);
                if (playModeProblem != null)
                {
                    return CreateFailure(RecordVideoAction.start, playModeProblem);
                }

                // Re-checked for the same reason: another command can have started its own recording.
                if (RecordVideoService.IsRecording)
                {
                    return CreateResponse(
                        false,
                        RecordVideoConstants.AlreadyRecordingMessage,
                        RecordVideoAction.start,
                        RecordVideoService.GetSnapshot());
                }

                (int width, int height) size = VideoFrameSizePolicy.Resolve(
                    source.SourceWidth,
                    source.SourceHeight,
                    parameters.ResolutionScale);
                int width = size.width;
                int height = size.height;
                sizeNote = VideoFrameSizePolicy.DescribePadding(source.SourceWidth, source.SourceHeight, width, height);
                if (width == 0 || height == 0)
                {
                    return CreateFailure(RecordVideoAction.start, RecordVideoConstants.FrameSizeTooSmallMessage);
                }

                // Built right before the handoff: the awaits above can let objects appear or duplicate.
                string trackError = null;
                RecordingTrackPipeline tracks = trackPlan?.CreatePipeline(
                    width,
                    height,
                    RecordingTrackPlan.CurrentMaxTextureSize,
                    out trackError);
                if (trackError != null)
                {
                    return CreateFailure(RecordVideoAction.start, trackError);
                }

                string outputPath = RecordVideoOutputPathResolver.Resolve(
                    parameters.OutputPath,
                    UnityCliLoopPathResolver.GetProjectRoot(),
                    DateTime.Now,
                    isLinux,
                    source.FileNamePrefix);
                bool usedDefaultOutputPath = string.IsNullOrEmpty(parameters.OutputPath);
                // Why before the call: from the call on, Start releases the source itself when it fails.
                handedOver = true;
                snapshot = RecordVideoService.Start(
                    parameters.FrameRate,
                    parameters.MaxDurationSeconds,
                    outputPath,
                    usedDefaultOutputPath,
                    width,
                    height,
                    source.FrameSource,
                    !isWindowRecording,
                    parameters.Quality,
                    parameters.Audio,
                    tracks);
            }
            finally
            {
                if (!handedOver)
                {
                    source.FrameSource?.Dispose();
                }
            }

            bool isThrottled = await MeasureStartedRecordingAsync(parameters.FrameRate, ct).ConfigureAwait(false);
            await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
            // The recording can end while it is measured, for example at a short --max-duration-seconds. Its update rate
            // says nothing then, because nothing wakes the Editor any more.
            bool isRecording = RecordVideoService.IsRecording;
            isThrottled = isThrottled && isRecording;
            RecordVideoResponse response = CreateResponse(
                true, GetStartedMessage(isRecording, isThrottled), RecordVideoAction.start, snapshot);
            response.IsRecording = isRecording;
            response.ThrottledInBackground = isThrottled;
            response.SizeNote = sizeNote;
            return response;
        }

        private static string GetStartedMessage(bool isRecording, bool isThrottled)
        {
            if (!isRecording)
            {
                return RecordVideoConstants.StartedAndEndedMessage;
            }

            return isThrottled ? RecordVideoConstants.StartedThrottledMessage : RecordVideoConstants.StartedMessage;
        }

        private static async Task<bool> MeasureStartedRecordingAsync(int frameRate, CancellationToken ct)
        {
            try
            {
                return await RecordingBackgroundThrottle.IsThrottledAsync(
                    new EditorFocusStateProvider(),
                    frameRate,
                    EditorApplication.isPlaying ? Application.targetFrameRate : 0,
                    () => EditorApplication.timeSinceStartup,
                    (EditorApplication.CallbackFunction callback) => EditorApplication.update += callback,
                    (EditorApplication.CallbackFunction callback) => EditorApplication.update -= callback,
                    ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The caller went away before it got an answer, so nobody knows that this recording has to be stopped.
                await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                RecordVideoService.Stop(RecordVideoConstants.StoppedByCli);
                throw;
            }
        }

        private static async Task<RecordVideoSourceResolution> ResolveWindowSourceAsync(
            RecordVideoSchema parameters,
            CancellationToken ct)
        {
            EditorWindow[] windows = EditorWindowFinder.FindWindowsByName(
                parameters.WindowName,
                parameters.MatchMode);
            if (windows.Length == 0)
            {
                return RecordVideoSourceResolution.Failure(WindowNotFoundMessage(parameters));
            }

            EditorWindow window = windows[0];
            window.ShowTab();
            // A background tab keeps its old position until the layout settles, and measuring it
            // then fixes the encoder to a size no later frame matches, which skips every frame.
            bool laidOut = await EditorFrameWaiter.WaitFramesOrTimeoutAsync(
                WindowLayoutWaitFrames,
                UnityCliLoopConstants.EDITOR_FRAME_WAIT_TIMEOUT_MS,
                ct).ConfigureAwait(false);
            await MainThreadSwitcher.SwitchToMainThread(ct);
            if (!laidOut)
            {
                return RecordVideoSourceResolution.Failure(RecordVideoConstants.WindowLayoutTimedOutMessage);
            }

            if (window == null)
            {
                return RecordVideoSourceResolution.Failure(WindowNotFoundMessage(parameters));
            }

            float pixelsPerPoint = EditorGUIUtility.pixelsPerPoint;
            return RecordVideoSourceResolution.Success(
                new EditorWindowFrameSource(window, parameters.ResolutionScale),
                Mathf.RoundToInt(window.position.width * pixelsPerPoint),
                Mathf.RoundToInt(window.position.height * pixelsPerPoint),
                RecordVideoConstants.DefaultWindowFileNamePrefix);
        }

        // Why name the Play Mode path: in a batch Editor it records the game offscreen, with no window to open.
        private const string RecordGameWithoutWindowSentence =
            "To record the game without a window, run record-video in Play Mode without --window-name.";

        private static string WindowNotFoundMessage(RecordVideoSchema parameters)
        {
            return DescribeMissingWindow(
                parameters.WindowName,
                parameters.MatchMode,
                EditorWindowFinder.GetOpenWindowNames(),
                UnityEngine.Application.isBatchMode);
        }

        /// <summary>
        /// Message for a --window-name recording whose window is not open. In a batch Editor it also says why no window
        /// is open and how to record the game without one.
        /// </summary>
        internal static string DescribeMissingWindow(
            string windowName,
            WindowMatchMode matchMode,
            IEnumerable<string> openWindowNames,
            bool isBatchMode)
        {
            string openWindows = string.Join(", ", openWindowNames);
            // Why "none": a batch Editor often has no window at all, and an empty list read as a cut-off message.
            if (openWindows.Length == 0)
            {
                openWindows = "none";
            }

            string message = BatchEditorWindowGuidance.DescribeMissingWindow(
                $"Window '{windowName}' not found (MatchMode: {matchMode}). Open windows: {openWindows}",
                isBatchMode);
            if (!isBatchMode)
            {
                return message;
            }

            return message + " " + RecordGameWithoutWindowSentence;
        }

        private static async Task<RecordVideoSourceResolution> ResolvePlayModeViewSourceAsync(
            RecordVideoSchema parameters,
            CancellationToken ct)
        {
            // Why before the offscreen check: without a graphics device no camera renders, and the Play Mode view
            // fallback below would blame the Game View instead of the device.
            if (OffscreenGameRender.IsBatchWithoutGraphicsDeviceForCurrentEditor())
            {
                return RecordVideoSourceResolution.Failure(OffscreenGameRender.NoGraphicsDeviceMessage);
            }

            // Why offscreen first: with no Play Mode view, as in a batch Editor or a GUI Editor whose Game view is
            // closed, the Play Mode view RT does not exist.
            if (OffscreenGameRender.IsActiveForCurrentEditor())
            {
                Vector2Int offscreenSize = OffscreenGameRender.GetRenderSize();
                return RecordVideoSourceResolution.Success(
                    new OffscreenGameViewFrameSource(parameters.ResolutionScale),
                    offscreenSize.x,
                    offscreenSize.y,
                    RecordVideoOutputPathResolver.DefaultFileNamePrefix);
            }

            if (GameViewBridge.ShowMainPlayModeViewTabIfCovered())
            {
                bool laidOut = await EditorFrameWaiter.WaitFramesOrTimeoutAsync(
                    WindowLayoutWaitFrames,
                    UnityCliLoopConstants.EDITOR_FRAME_WAIT_TIMEOUT_MS,
                    ct).ConfigureAwait(false);
                await MainThreadSwitcher.SwitchToMainThread(ct);
                if (!laidOut)
                {
                    return RecordVideoSourceResolution.Failure(RecordVideoConstants.WindowLayoutTimedOutMessage);
                }
            }

            RenderTexture renderTexture = GameViewBridge.GetRenderTexture();
            if (renderTexture == null)
            {
                return RecordVideoSourceResolution.Failure(
                    RecordVideoConstants.RenderTextureUnavailableMessage);
            }

            return RecordVideoSourceResolution.Success(
                new PlayModeViewFrameSource(parameters.ResolutionScale),
                renderTexture.width,
                renderTexture.height,
                RecordVideoOutputPathResolver.DefaultFileNamePrefix);
        }

        private static RecordVideoResponse ExecuteStop()
        {
            if (RecordVideoService.IsRecording)
            {
                VideoRecordingSnapshot stopped = RecordVideoService.Stop(RecordVideoConstants.StoppedByCli);
                return CreateResponse(
                    true,
                    RecordVideoConstants.StoppedMessage,
                    RecordVideoAction.stop,
                    stopped);
            }

            LastCompletedRecording lastCompleted = LastCompletedRecordingStore.TryRead();
            if (lastCompleted.HasValue && !lastCompleted.IsReported)
            {
                LastCompletedRecordingStore.MarkReported();
                return CreateResponse(
                    true,
                    RecordVideoConstants.StoppedMessage,
                    RecordVideoAction.stop,
                    lastCompleted.Snapshot);
            }

            return CreateFailure(RecordVideoAction.stop, RecordVideoConstants.NoRecordingMessage);
        }

        private static RecordVideoResponse ExecuteMark()
        {
            // Unlike stop, a mark does not report the last auto-stopped recording: a mark that arrives
            // after the recording ended marks nothing, and the caller must learn that.
            if (!RecordVideoService.Mark())
            {
                return CreateFailure(RecordVideoAction.mark, RecordVideoConstants.NoRecordingMessage);
            }

            VideoRecordingSnapshot snapshot = RecordVideoService.GetSnapshot();
            double markedAt = snapshot.MarkSeconds[snapshot.MarkSeconds.Count - 1];
            return CreateResponse(
                true,
                string.Format(CultureInfo.InvariantCulture, RecordVideoConstants.MarkedMessageFormat, markedAt),
                RecordVideoAction.mark,
                snapshot);
        }

        private static RecordVideoResponse ExecuteStatus()
        {
            if (RecordVideoService.IsRecording)
            {
                return CreateResponse(
                    true,
                    RecordVideoConstants.StatusRecordingMessage,
                    RecordVideoAction.status,
                    RecordVideoService.GetSnapshot());
            }

            LastCompletedRecording lastCompleted = LastCompletedRecordingStore.TryRead();
            if (lastCompleted.HasValue)
            {
                return CreateResponse(
                    true,
                    RecordVideoConstants.StatusIdleMessage,
                    RecordVideoAction.status,
                    lastCompleted.Snapshot);
            }

            return new RecordVideoResponse
            {
                Success = true,
                Message = RecordVideoConstants.StatusIdleMessage,
                Action = RecordVideoAction.status.ToString(),
                IsRecording = false
            };
        }

        private static RecordVideoResponse CreateFailure(RecordVideoAction action, string message)
        {
            return new RecordVideoResponse
            {
                Success = false,
                Message = message,
                Action = action.ToString(),
                IsRecording = RecordVideoService.IsRecording
            };
        }

        private static RecordVideoResponse CreateResponse(
            bool success,
            string message,
            RecordVideoAction action,
            VideoRecordingSnapshot snapshot)
        {
            RecordVideoResponse response = new RecordVideoResponse
            {
                Success = success,
                Message = message,
                Action = action.ToString(),
                IsRecording = snapshot.IsRecording,
                OutputPath = snapshot.OutputPath,
                Width = snapshot.Width,
                Height = snapshot.Height,
                FrameRate = snapshot.FrameRate,
                EncodedFrameCount = snapshot.EncodedFrameCount,
                SkippedFrameCount = snapshot.SkippedFrameCount,
                ElapsedSeconds = snapshot.ElapsedSeconds,
                StoppedBy = snapshot.StoppedBy,
                Quality = snapshot.Quality,
                Audio = snapshot.Audio
            };
            RecordVideoResponseAnalysisMapper.Apply(response, snapshot);
            return response;
        }
    }

    /// <summary>
    /// Carries the frame source, source size, and file name prefix chosen for one recording start.
    /// </summary>
    internal readonly struct RecordVideoSourceResolution
    {
        internal IGameViewFrameSource FrameSource { get; }

        internal int SourceWidth { get; }

        internal int SourceHeight { get; }

        internal string FileNamePrefix { get; }

        internal string FailureMessage { get; }

        private RecordVideoSourceResolution(
            IGameViewFrameSource frameSource,
            int sourceWidth,
            int sourceHeight,
            string fileNamePrefix,
            string failureMessage)
        {
            FrameSource = frameSource;
            SourceWidth = sourceWidth;
            SourceHeight = sourceHeight;
            FileNamePrefix = fileNamePrefix;
            FailureMessage = failureMessage;
        }

        internal static RecordVideoSourceResolution Success(
            IGameViewFrameSource frameSource,
            int sourceWidth,
            int sourceHeight,
            string fileNamePrefix)
        {
            return new RecordVideoSourceResolution(frameSource, sourceWidth, sourceHeight, fileNamePrefix, null);
        }

        internal static RecordVideoSourceResolution Failure(string failureMessage)
        {
            return new RecordVideoSourceResolution(null, 0, 0, null, failureMessage);
        }
    }
}
