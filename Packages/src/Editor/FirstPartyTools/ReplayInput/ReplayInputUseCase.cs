#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
#if ULOOP_HAS_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Coordinates Input System playback for the bundled replay-input tool.
    /// </summary>
    public class ReplayInputUseCase
    {
        // Wire-visible fragment of the paused preflight message; tests pin the composed string.
        public const string PausedActionDescription = "replaying input";
        private readonly bool _isInputSystemEnabled;

        public ReplayInputUseCase(
            bool isInputSystemEnabled = ActiveInputHandlingRequirement.IsInputSystemEnabled)
        {
            _isInputSystemEnabled = isInputSystemEnabled;
        }

#if !ULOOP_HAS_INPUT_SYSTEM
#pragma warning disable CS1998
#endif
        public async Task<ReplayInputResponse> ReplayInputAsync(
            ReplayInputSchema request,
            CancellationToken ct)
#if !ULOOP_HAS_INPUT_SYSTEM
#pragma warning restore CS1998
#endif
        {
            ct.ThrowIfCancellationRequested();

#if !ULOOP_HAS_INPUT_SYSTEM
            return new ReplayInputResponse
            {
                Success = false,
                Message = InputSystemPackageRequirementMessage.Format("replay-input"),
                Action = request.Action.ToString()
            };
#else
            if (!_isInputSystemEnabled)
            {
                return ReplayInputResponseFactory.PreflightRejectedResult(
                    request.Action,
                    PlayModeToolPreflightResult.Failure(ActiveInputHandlingRequirement.Format("replay-input")));
            }

            string correlationId = UnityCliLoopConstants.GenerateCorrelationId();

            VibeLogger.LogInfo(
                "replay_input_start",
                "Replay input started",
                new { Action = request.Action.ToString() },
                correlationId: correlationId
            );

            ReplayInputResponse response;

            switch (request.Action)
            {
                case ReplayInputAction.start:
                    response = ExecuteStart(request);
                    break;

                case ReplayInputAction.stop:
                    response = ExecuteStop();
                    break;

                case ReplayInputAction.status:
                    response = ExecuteStatus();
                    break;

                default:
                    // Only reachable when an out-of-range enum value is cast from an integer;
                    // surface as a Success=false response so the CLI treats it as a validation failure.
                    response = new ReplayInputResponse
                    {
                        Success = false,
                        Message = $"Unknown replay-input action: {request.Action}",
                        Action = request.Action.ToString()
                    };
                    break;
            }

            VibeLogger.LogInfo(
                "replay_input_complete",
                $"Replay input completed: {response.Message}",
                new { Action = request.Action.ToString(), Success = response.Success },
                correlationId: correlationId
            );

            await Task.CompletedTask.ConfigureAwait(false);
            return response;
#endif
        }

#if ULOOP_HAS_INPUT_SYSTEM
        // Only the first few problems are listed, because one systematic mistake repeats on every frame.
        private const int MaxListedRecordingProblems = 5;

        private static string DescribeRecordingProblems(string inputPath, List<string> problems)
        {
            int listed = problems.Count < MaxListedRecordingProblems ? problems.Count : MaxListedRecordingProblems;
            string message = $"The recording has {problems.Count} event problem(s), so nothing was replayed: {inputPath}. "
                + string.Join("; ", problems.GetRange(0, listed));
            return problems.Count > listed ? message + $"; and {problems.Count - listed} more." : message + ".";
        }

        private static ReplayInputResponse ExecuteStart(ReplayInputSchema request)
        {
            PlayModeToolPreflightResult preflight = PlayModeToolPreflightService.RequireActiveAndNotPaused(PausedActionDescription);
            if (!preflight.IsValid)
            {
                return ReplayInputResponseFactory.PreflightRejectedResult(ReplayInputAction.start, preflight);
            }

            if (InputReplayer.IsReplaying)
            {
                return new ReplayInputResponse
                {
                    Success = false,
                    Message = "Already replaying. Stop the current replay first.",
                    Action = ReplayInputAction.start.ToString()
                };
            }

            if (InputRecorder.IsRecording)
            {
                return new ReplayInputResponse
                {
                    Success = false,
                    Message = "Cannot replay while recording. Stop the recording first.",
                    Action = ReplayInputAction.start.ToString()
                };
            }

            string inputPath = InputRecordingFileHelper.ResolveLatestRecording(request.InputPath);
            if (string.IsNullOrEmpty(inputPath))
            {
                return new ReplayInputResponse
                {
                    Success = false,
                    Message = $"No recording files found in {RecordInputConstants.DEFAULT_OUTPUT_DIR}/",
                    Action = ReplayInputAction.start.ToString()
                };
            }

            if (!File.Exists(inputPath))
            {
                return new ReplayInputResponse
                {
                    Success = false,
                    Message = $"Recording file not found: {inputPath}",
                    Action = ReplayInputAction.start.ToString()
                };
            }

            InputRecordingData? data = InputRecordingFileHelper.Load(inputPath);

            if (data == null || data.Metadata == null)
            {
                return new ReplayInputResponse
                {
                    Success = false,
                    Message = $"Failed to parse recording file: {inputPath}",
                    Action = ReplayInputAction.start.ToString()
                };
            }

            List<string> problems = InputRecordingValidator.FindProblems(data);
            if (problems.Count > 0)
            {
                return new ReplayInputResponse
                {
                    Success = false,
                    Message = DescribeRecordingProblems(inputPath, problems),
                    Action = ReplayInputAction.start.ToString()
                };
            }

            OverlayCanvasFactory.EnsureExists();
            RecordReplayOverlayFactory.EnsureReplayOverlay();
            InputReplayer.StartReplay(data, request.Loop, request.ShowOverlay);

            int eventCount = data.GetTotalEventCount();

            return new ReplayInputResponse
            {
                Success = true,
                Message = $"Replay started: {eventCount} events across {data.Metadata.TotalFrames} frames" +
                          (request.Loop ? " (looping)" : ""),
                Action = ReplayInputAction.start.ToString(),
                InputPath = inputPath,
                TotalFrames = data.Metadata.TotalFrames,
                IsReplaying = true
            };
        }

        private static ReplayInputResponse ExecuteStop()
        {
            if (!InputReplayer.IsReplaying)
            {
                return new ReplayInputResponse
                {
                    Success = false,
                    Message = "Not currently replaying.",
                    Action = ReplayInputAction.stop.ToString()
                };
            }

            int stoppedFrame = InputReplayer.CurrentFrame;
            int totalFrames = InputReplayer.TotalFrames;
            InputReplayer.StopReplay();

            return new ReplayInputResponse
            {
                Success = true,
                Message = $"Replay stopped at frame {stoppedFrame}/{totalFrames}",
                Action = ReplayInputAction.stop.ToString(),
                CurrentFrame = stoppedFrame,
                TotalFrames = totalFrames,
                IsReplaying = false
            };
        }

        private static ReplayInputResponse ExecuteStatus()
        {
            if (!InputReplayer.IsReplaying)
            {
                return new ReplayInputResponse
                {
                    Success = true,
                    Message = "Not replaying.",
                    Action = ReplayInputAction.status.ToString(),
                    IsReplaying = false
                };
            }

            return new ReplayInputResponse
            {
                Success = true,
                Message = $"Replaying: frame {InputReplayer.CurrentFrame}/{InputReplayer.TotalFrames} ({InputReplayer.Progress:P0})",
                Action = ReplayInputAction.status.ToString(),
                CurrentFrame = InputReplayer.CurrentFrame,
                TotalFrames = InputReplayer.TotalFrames,
                Progress = InputReplayer.Progress,
                IsReplaying = true
            };
        }
#endif
    }
}
