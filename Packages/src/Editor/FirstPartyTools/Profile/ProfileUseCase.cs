using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Starts and stops the measurements of the profile tool.
    /// </summary>
    internal sealed class ProfileUseCase
    {
        private const string PausedActionDescription = "measuring it";
        private const string StartedMessage =
            "Measuring. uloop profile --action stop ends it and returns the numbers; without it the measurement ends by "
            + "itself after 60 s.";
        private const string StartedThrottledMessage =
            "Measuring, but Unity updates too slowly behind other windows, so there are fewer frames than in the game. "
            + "uloop profile --seconds brings Unity to the front while it measures and then gives the front back.";
        private const string AlreadyMeasuringMessage =
            "A measurement is already running. End it with uloop profile --action stop, then start the next one.";
        private const string NothingToStopMessage =
            "No measurement is running, and none has ended since the last stop. Start one with uloop profile --seconds 5 or "
            + "uloop profile --action start.";
        private const string NoAnswerMessage =
            "The measurement ended, but its frames could not be evaluated. uloop get-logs shows the reason.";

        private readonly ProfileSessionHost _host;
        private readonly IProfileAnswerStore _answers;

        internal ProfileUseCase(ProfileSessionHost host, IProfileAnswerStore answers)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _answers = answers ?? throw new ArgumentNullException(nameof(answers));
        }

        internal async Task<ProfileResponse> ExecuteAsync(ProfileSchema parameters, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            string problem = ProfileOptions.FindProblem(parameters);
            if (problem != null)
            {
                return Failure(problem);
            }

            return parameters.Action == ProfileAction.stop
                ? await StopAsync(parameters.Interrupted, ct).ConfigureAwait(false)
                : await StartAsync(ProfileOptions.FromStart(parameters), ct).ConfigureAwait(false);
        }

        private async Task<ProfileResponse> StartAsync(ProfileOptions options, CancellationToken ct)
        {
            // First, because it is the reason a caller has to know: a paused or ended Play Mode can also have a
            // measurement that is still open.
            if (_host.IsBusy)
            {
                return Failure(AlreadyMeasuringMessage);
            }

            PlayModeToolPreflightResult preflight =
                PlayModeToolPreflightService.RequireActiveAndNotPaused(PausedActionDescription);
            if (!preflight.IsValid)
            {
                return Failure(preflight.ErrorMessage);
            }

            string refusal = options.LinesMethod == null ? StartFrames(options) : StartLines(options.LinesMethod);
            if (refusal != null)
            {
                return Failure(refusal);
            }

            bool isThrottled = await IsThrottledAsync(ct).ConfigureAwait(false);
            return new ProfileResponse
            {
                Message = isThrottled ? StartedThrottledMessage : StartedMessage,
                ThrottledInBackground = isThrottled ? true : (bool?)null
            };
        }

        private string StartFrames(ProfileOptions options)
        {
            string problem = FrameRecording.FindProblem();
            if (problem != null)
            {
                return problem;
            }

            _host.Start(() => new FrameRecording(options, ProfileMeasurementStore.ForProject()));
            return null;
        }

        private string StartLines(string methodName)
        {
            LineTimingStart start = LineTimingSession.Start(methodName);
            if (start.Session == null)
            {
                return start.Refusal;
            }

            try
            {
                _host.Start(() => new LineRecording(start.Session));
            }
            catch
            {
                // The host owns the session only once it has started, and the method would stay instrumented otherwise.
                start.Session.Dispose();
                throw;
            }

            return null;
        }

        private async Task<bool> IsThrottledAsync(CancellationToken ct)
        {
            using (EditorIdleClock clock = new EditorIdleClock())
            {
                try
                {
                    return await EditorBackgroundThrottle.IsThrottledAsync(
                        new EditorFocusStateProvider(),
                        ProfileEditor.WakeFrameRate,
                        UnityEngine.Application.targetFrameRate,
                        clock.ReadSeconds,
                        callback => EditorApplication.update += callback,
                        callback => EditorApplication.update -= callback,
                        ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // The caller went away before it got an answer, so nobody knows that this measurement has to be stopped.
                    await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                    _host.Abandon();
                    throw;
                }
                finally
                {
                    // The clock belongs to the main thread, and so does everything after this.
                    await MainThreadSwitcher.SwitchToMainThread(CancellationToken.None);
                }
            }
        }

        private async Task<ProfileResponse> StopAsync(bool isInterrupted, CancellationToken ct)
        {
            bool wasMeasuring = _host.IsBusy;
            _host.End(isInterrupted ? ProfileEndReason.Interrupted : ProfileEndReason.StopCommand);
            while (_host.IsBusy)
            {
                await EditorFrameWaiter
                    .WaitFramesOrTimeoutAsync(1, UnityCliLoopConstants.EDITOR_FRAME_WAIT_TIMEOUT_MS, ct)
                    .ConfigureAwait(false);
                await MainThreadSwitcher.SwitchToMainThread(ct);
            }

            return _answers.Take() ?? Failure(wasMeasuring ? NoAnswerMessage : NothingToStopMessage);
        }

        private static ProfileResponse Failure(string message)
        {
            return new ProfileResponse { Success = false, Message = message };
        }
    }
}
