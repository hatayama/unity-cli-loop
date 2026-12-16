#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

using RuntimeMouseButton = io.github.hatayama.UnityCliLoop.Runtime.MouseButton;
using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Executes click and long-press mouse input actions.
    /// </summary>
    internal static class MouseInputPressActionExecutor
    {
        // Uses the Game View's target resolution (not the runtime window's Screen.height) so the
        // Y-flip matches what a `screenshot --capture-mode rendering` image represents.
        private static GameViewCoordinateConversion ConvertInputToUnity(Vector2 inputPos)
        {
            Vector2 gameViewSize = GameViewCoordinateUtility.GetMainGameViewSize();
            return GameViewCoordinateUtility.ConvertInputToUnity(inputPos, gameViewSize);
        }

        internal static async Task<SimulateMouseInputResponse> ExecuteClick(
            Mouse mouse, SimulateMouseInputSchema request, CancellationToken ct)
        {
            if (request.Duration < 0f || float.IsNaN(request.Duration) || float.IsInfinity(request.Duration))
            {
                return new SimulateMouseInputResponse
                {
                    Success = false,
                    Message = $"Duration must be non-negative, got: {request.Duration}",
                    Action = UnityCliLoopMouseInputAction.Click.ToString()
                };
            }

            if (request.Duration > SimulateInputConstants.MaxDurationSeconds)
            {
                return new SimulateMouseInputResponse
                {
                    Success = false,
                    Message =
                        $"Duration must be {SimulateInputConstants.MaxDurationSeconds} seconds or less, got: {request.Duration}. The unit is seconds, not milliseconds.",
                    Action = UnityCliLoopMouseInputAction.Click.ToString()
                };
            }

            Vector2 inputPos = new(request.X, request.Y);
            GameViewCoordinateConversion conversion = ConvertInputToUnity(inputPos);
            RuntimeMouseButton button = ToRuntimeMouseButton(request.Button);
            string buttonName = button.ToString();

            // Set mouse position before clicking
            InputSimulationWaitOutcome positionOutcome = await InputSystemUpdateHelper.ApplyOnNextConfiguredUpdate(
                () => MouseInputState.SetPositionState(mouse, conversion.InjectedUnityPosition), ct).ConfigureAwait(false);
            if (positionOutcome == InputSimulationWaitOutcome.TimedOut)
            {
                return MouseInputSimulationResponseFactory.TimedOutButtonResult(
                    UnityCliLoopMouseInputAction.Click,
                    buttonName,
                    inputPos);
            }

            // Press button
            await InputSystemUpdateHelper.SwitchToMainThreadIfNeeded(ct);
            MouseInputState.SetButtonDown(button);
            SimulateMouseInputOverlayState.SetButtonHeld(button, true);
            bool pressWasApplied = false;
            InputSimulationWaitOutcome waitOutcome = InputSimulationWaitOutcome.Completed;

            try
            {
                waitOutcome = await InputSystemUpdateHelper.ApplyOnNextConfiguredUpdate(
                    () => MouseInputState.SetButtonState(mouse, button, true), ct)
                    .ConfigureAwait(false);
                if (waitOutcome == InputSimulationWaitOutcome.Completed)
                {
                    pressWasApplied = true;
                    waitOutcome = await InputSystemUpdateHelper.WaitForPressLifetime(request.Duration, ct)
                        .ConfigureAwait(false);
                }
            }
            finally
            {
                // The release must still run when the command itself was cancelled, or the button stays held.
                waitOutcome = await FinishHeldButton(
                        mouse, button, waitOutcome, pressWasApplied, CancellationToken.None)
                    .ConfigureAwait(false);
            }

            if (waitOutcome == InputSimulationWaitOutcome.Paused)
            {
                return MouseInputSimulationResponseFactory.InterruptedButtonResult(
                    UnityCliLoopMouseInputAction.Click,
                    buttonName,
                    inputPos,
                    pressWasApplied);
            }

            if (waitOutcome == InputSimulationWaitOutcome.TimedOut)
            {
                return MouseInputSimulationResponseFactory.TimedOutButtonResult(
                    UnityCliLoopMouseInputAction.Click,
                    buttonName,
                    inputPos);
            }

            string durationText = request.Duration > 0f ? $" for {InputSimulationDurationFormatter.FormatSeconds(request.Duration)}s" : "";
            return MouseInputSimulationResponseFactory.SuccessButtonResult(
                UnityCliLoopMouseInputAction.Click,
                $"Clicked {buttonName} at ({inputPos.x:F1}, {inputPos.y:F1}){durationText}",
                buttonName,
                inputPos,
                conversion);
        }

        internal static async Task<SimulateMouseInputResponse> ExecuteLongPress(
            Mouse mouse, SimulateMouseInputSchema request, CancellationToken ct)
        {
            if (request.Duration <= 0f || float.IsNaN(request.Duration) || float.IsInfinity(request.Duration))
            {
                return new SimulateMouseInputResponse
                {
                    Success = false,
                    Message = $"Duration must be positive for LongPress, got: {request.Duration}",
                    Action = UnityCliLoopMouseInputAction.LongPress.ToString()
                };
            }

            if (request.Duration > SimulateInputConstants.MaxDurationSeconds)
            {
                return new SimulateMouseInputResponse
                {
                    Success = false,
                    Message =
                        $"Duration must be {SimulateInputConstants.MaxDurationSeconds} seconds or less, got: {request.Duration}. The unit is seconds, not milliseconds.",
                    Action = UnityCliLoopMouseInputAction.LongPress.ToString()
                };
            }

            Vector2 inputPos = new(request.X, request.Y);
            GameViewCoordinateConversion conversion = ConvertInputToUnity(inputPos);
            RuntimeMouseButton button = ToRuntimeMouseButton(request.Button);
            string buttonName = button.ToString();

            // Set mouse position before pressing
            InputSimulationWaitOutcome positionOutcome = await InputSystemUpdateHelper.ApplyOnNextConfiguredUpdate(
                () => MouseInputState.SetPositionState(mouse, conversion.InjectedUnityPosition), ct).ConfigureAwait(false);
            if (positionOutcome == InputSimulationWaitOutcome.TimedOut)
            {
                return MouseInputSimulationResponseFactory.TimedOutButtonResult(
                    UnityCliLoopMouseInputAction.LongPress,
                    buttonName,
                    inputPos);
            }

            // Press button
            await InputSystemUpdateHelper.SwitchToMainThreadIfNeeded(ct);
            MouseInputState.SetButtonDown(button);
            SimulateMouseInputOverlayState.SetButtonHeld(button, true);
            bool pressWasApplied = false;
            InputSimulationWaitOutcome waitOutcome = InputSimulationWaitOutcome.Completed;

            try
            {
                waitOutcome = await InputSystemUpdateHelper.ApplyOnNextConfiguredUpdate(
                    () => MouseInputState.SetButtonState(mouse, button, true), ct)
                    .ConfigureAwait(false);

                // Hold for at least the minimum observation frames so the press
                // is visible to game code, then continue until duration elapses.
                if (waitOutcome == InputSimulationWaitOutcome.Completed)
                {
                    pressWasApplied = true;
                    waitOutcome = await InputSystemUpdateHelper.WaitForPressLifetime(request.Duration, ct)
                        .ConfigureAwait(false);
                }
            }
            finally
            {
                // The release must still run when the command itself was cancelled, or the button stays held.
                waitOutcome = await FinishHeldButton(
                        mouse, button, waitOutcome, pressWasApplied, CancellationToken.None)
                    .ConfigureAwait(false);
            }

            if (waitOutcome == InputSimulationWaitOutcome.Paused)
            {
                return MouseInputSimulationResponseFactory.InterruptedButtonResult(
                    UnityCliLoopMouseInputAction.LongPress,
                    buttonName,
                    inputPos,
                    pressWasApplied);
            }

            if (waitOutcome == InputSimulationWaitOutcome.TimedOut)
            {
                return MouseInputSimulationResponseFactory.TimedOutButtonResult(
                    UnityCliLoopMouseInputAction.LongPress,
                    buttonName,
                    inputPos);
            }

            return MouseInputSimulationResponseFactory.SuccessButtonResult(
                UnityCliLoopMouseInputAction.LongPress,
                $"Long-pressed {buttonName} at ({inputPos.x:F1}, {inputPos.y:F1}) for {InputSimulationDurationFormatter.FormatSeconds(request.Duration)}s",
                buttonName,
                inputPos,
                conversion);
        }

        /// <summary>
        /// Releases a button that a finished press left held and returns the outcome the caller must
        /// report; a release that timed out downgrades the outcome to TimedOut.
        /// </summary>
        private static async Task<InputSimulationWaitOutcome> FinishHeldButton(
            Mouse mouse,
            RuntimeMouseButton button,
            InputSimulationWaitOutcome waitOutcome,
            bool pressWasApplied,
            CancellationToken ct)
        {
            if (waitOutcome == InputSimulationWaitOutcome.TimedOut)
            {
                MouseInputMainThreadCleanup.ScheduleTimedOutButtonCleanup(mouse, button, pressWasApplied);
                return waitOutcome;
            }

            if (waitOutcome == InputSimulationWaitOutcome.Paused && pressWasApplied)
            {
                return await ReleaseHeldButtonAfterPause(mouse, button, ct).ConfigureAwait(false);
            }

            if (pressWasApplied)
            {
                InputSimulationWaitOutcome releaseOutcome =
                    await MouseInputMainThreadCleanup.ReleaseButtonIfPossible(
                        mouse,
                        button,
                        ct).ConfigureAwait(false);
                if (releaseOutcome == InputSimulationWaitOutcome.TimedOut)
                {
                    MouseInputMainThreadCleanup.ScheduleTimedOutButtonCleanup(mouse, button, false);
                    return InputSimulationWaitOutcome.TimedOut;
                }

                // The pause can also arrive while this release is queued, which discards it the same way.
                if (releaseOutcome == InputSimulationWaitOutcome.Paused)
                {
                    return await ReleaseHeldButtonAfterPause(mouse, button, ct).ConfigureAwait(false);
                }
            }

            await InputSystemUpdateHelper.SwitchToMainThreadIfNeeded(ct);
            MouseInputState.SetButtonUp(button);
            if (waitOutcome == InputSimulationWaitOutcome.Paused)
            {
                SimulateMouseInputOverlayState.Clear();
            }
            else
            {
                SimulateMouseInputOverlayState.SetButtonHeld(button, false);
            }

            return waitOutcome;
        }

        /// <summary>
        /// Queues the release for the first input update after the pause that gameplay reads, because the pause
        /// discarded the configured-update apply, and reports the paused outcome.
        /// </summary>
        private static async Task<InputSimulationWaitOutcome> ReleaseHeldButtonAfterPause(
            Mouse mouse,
            RuntimeMouseButton button,
            CancellationToken ct)
        {
            // Why: ApplyOnNextConfiguredUpdate already disposed the pending apply subscription when it
            // returned Paused, so a release routed through it again is discarded and the button stays
            // held until the next command. Queuing the release after that dispose also keeps a queued edge
            // from re-applying the press once the Editor resumes.
            await InputSystemUpdateHelper.SwitchToMainThreadIfNeeded(ct);
            MouseInputMainThreadCleanup.ReleaseButtonOnNextPlayerUpdate(mouse, button);
            MouseInputState.SetButtonUp(button);
            SimulateMouseInputOverlayState.Clear();
            return InputSimulationWaitOutcome.Paused;
        }

        private static RuntimeMouseButton ToRuntimeMouseButton(UnityCliLoopMouseButton button)
        {
            switch (button)
            {
                case UnityCliLoopMouseButton.Right:
                    return RuntimeMouseButton.Right;
                case UnityCliLoopMouseButton.Middle:
                    return RuntimeMouseButton.Middle;
                default:
                    Debug.Assert(button == UnityCliLoopMouseButton.Left, $"Unexpected mouse button value: {button}");
                    return RuntimeMouseButton.Left;
            }
        }
    }
}
#endif
