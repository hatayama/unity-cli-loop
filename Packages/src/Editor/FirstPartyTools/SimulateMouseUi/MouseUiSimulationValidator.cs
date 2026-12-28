#nullable enable
using io.github.hatayama.UnityCliLoop.Runtime;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Validates mouse UI simulation preconditions and request options.
    /// </summary>
    internal static class MouseUiSimulationValidator
    {
        internal static SimulateMouseUiResponse? ValidateSimulationStart(
            MouseUiSimulationCommand parameters,
            string pausedActionDescription)
        {
            PlayModeToolPreflightResult playModeResult =
                PlayModeToolPreflightService.RequireActiveAndNotPaused(pausedActionDescription);
            if (!playModeResult.IsValid)
            {
                return MouseUiSimulationResponseFactory.CreatePreflightFailure(parameters, playModeResult);
            }

            return ValidateSimulationRequestOptions(parameters);
        }

        internal static SimulateMouseUiResponse? ValidateActiveDragState(MouseUiSimulationCommand parameters)
        {
            if (!MouseDragState.IsDragging || !RequiresIdlePointer(parameters.Action))
            {
                return null;
            }

            return MouseUiSimulationResponseFactory.CreateFailure(
                parameters,
                $"Cannot {parameters.Action.ToString()} while a split drag is active. Call DragEnd first.");
        }

        private static SimulateMouseUiResponse? ValidateSimulationRequestOptions(
            MouseUiSimulationCommand parameters)
        {
            if (parameters.Action != MouseAction.Click && parameters.Action != MouseAction.LongPress && parameters.DragSpeed < 0f)
            {
                return MouseUiSimulationResponseFactory.CreateFailure(parameters, $"DragSpeed must be non-negative, got: {parameters.DragSpeed}");
            }

            if (IsDragAction(parameters.Action) && parameters.Button != MouseButton.Left)
            {
                return MouseUiSimulationResponseFactory.CreateFailure(
                    parameters,
                    $"Drag actions only support Left button (uGUI ignores non-left drags), got: {parameters.Button}");
            }

            if (parameters.BypassRaycast &&
                RequiresBypassTargetPath(parameters.Action) &&
                string.IsNullOrWhiteSpace(parameters.TargetPath))
            {
                return MouseUiSimulationResponseFactory.CreateFailure(
                    parameters,
                    "TargetPath is required when BypassRaycast is true for Click, LongPress, Drag, or DragStart.");
            }

            if (!string.IsNullOrWhiteSpace(parameters.DropTargetPath) &&
                parameters.Action != MouseAction.Drag &&
                parameters.Action != MouseAction.DragEnd)
            {
                return MouseUiSimulationResponseFactory.CreateFailure(parameters, "DropTargetPath supports Drag and DragEnd only.");
            }

            return ValidatePositionSource(parameters);
        }

        // Without these checks a request that does not say where to act would act at (0, 0) and report success.
        private static SimulateMouseUiResponse? ValidatePositionSource(MouseUiSimulationCommand parameters)
        {
            if (!parameters.BypassRaycast && !string.IsNullOrWhiteSpace(parameters.TargetPath))
            {
                return MouseUiSimulationResponseFactory.CreateFailure(parameters, DescribeUnusedTargetPath(parameters.Action));
            }

            if (parameters.MissingCoordinateOptions.Count > 0)
            {
                return MouseUiSimulationResponseFactory.CreateFailure(
                    parameters,
                    $"--action {parameters.Action} needs coordinates, but these are missing: "
                    + $"{string.Join(", ", parameters.MissingCoordinateOptions)}. "
                    + "Pass them in screen pixels from the top-left corner, for example the SimX and SimY that "
                    + "`uloop screenshot --capture-mode rendering --annotate-elements` reports.");
            }

            return null;
        }

        private static string DescribeUnusedTargetPath(MouseAction action)
        {
            if (action == MouseAction.DragMove || action == MouseAction.DragEnd)
            {
                return $"--action {action} does not use --target-path, because DragStart already picked the object. "
                    + "Drop --target-path and pass --x and --y.";
            }

            string coordinateOptions = action == MouseAction.Drag
                ? "--from-x, --from-y, --x and --y"
                : "--x and --y";
            return "--target-path is only used with --bypass-raycast. Pass --bypass-raycast to act on that object, "
                + $"or drop --target-path and pass {coordinateOptions}.";
        }

        private static bool RequiresIdlePointer(MouseAction action)
        {
            return action == MouseAction.Click || action == MouseAction.Drag || action == MouseAction.LongPress;
        }

        private static bool RequiresBypassTargetPath(MouseAction action)
        {
            return action == MouseAction.Click
                || action == MouseAction.LongPress
                || action == MouseAction.Drag
                || action == MouseAction.DragStart;
        }

        internal static bool IsDragAction(MouseAction action)
        {
            return action == MouseAction.Drag
                || action == MouseAction.DragStart
                || action == MouseAction.DragMove
                || action == MouseAction.DragEnd;
        }
    }
}
