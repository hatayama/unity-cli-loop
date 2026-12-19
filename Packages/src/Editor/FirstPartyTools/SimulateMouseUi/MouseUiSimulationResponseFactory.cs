#nullable enable
using System.Collections.Generic;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Creates wire-visible responses for mouse UI simulation outcomes.
    /// </summary>
    internal static class MouseUiSimulationResponseFactory
    {
        internal static SimulateMouseUiResponse CreateFailure(
            MouseUiSimulationCommand parameters,
            string message)
        {
            return new SimulateMouseUiResponse
            {
                Success = false,
                Message = message,
                Action = parameters.Action.ToString()
            };
        }

        /// <summary>
        /// Creates the failure response for a rejected PlayMode preflight, carrying the rejecting
        /// pause point's id through to the wire. Separate from CreateFailure (rather than an optional
        /// argument on it) so the other failure sites cannot accidentally claim a pause-point cause.
        /// </summary>
        internal static SimulateMouseUiResponse CreatePreflightFailure(
            MouseUiSimulationCommand parameters,
            PlayModeToolPreflightResult preflight)
        {
            Debug.Assert(!preflight.IsValid, "CreatePreflightFailure must only be called for a rejected preflight");
            return new SimulateMouseUiResponse
            {
                Success = false,
                Message = preflight.ErrorMessage,
                Action = parameters.Action.ToString(),
                RejectedByActivePausePointId = preflight.RejectedByActivePausePointId,
                RejectedBeforeExecution = true
            };
        }

        internal static SimulateMouseUiResponse CreateFrameTimeoutResult(
            MouseAction action,
            Vector2 position,
            Vector2? endPosition,
            string? hitGameObjectName)
        {
            return new SimulateMouseUiResponse
            {
                Success = false,
                Message = $"Timed out after {UnityCliLoopConstants.EDITOR_FRAME_WAIT_TIMEOUT_MS}ms while waiting for an editor frame.",
                Action = action.ToString(),
                HitGameObjectName = hitGameObjectName,
                PositionX = position.x,
                PositionY = position.y,
                EndPositionX = endPosition.HasValue ? endPosition.Value.x : null,
                EndPositionY = endPosition.HasValue ? endPosition.Value.y : null
            };
        }

        /// <summary>
        /// Creates the failure for a bypass press whose path leads to nothing that takes it.
        /// </summary>
        internal static SimulateMouseUiResponse CreateMissingHandlerFailure(
            MouseUiSimulationCommand parameters,
            Vector2 position,
            MouseUiHitReport hit)
        {
            string handlers = parameters.Action == MouseAction.LongPress
                ? "pointer down or pointer click"
                : "pointer click or pointer down";
            return AddPressDiagnosis(
                new SimulateMouseUiResponse
                {
                    Success = false,
                    Message = $"TargetPath '{parameters.TargetPath}' has no {handlers} handler.{DescribeReasonSentence(hit)}",
                    Action = parameters.Action.ToString(),
                    PositionX = position.x,
                    PositionY = position.y
                },
                hit);
        }

        /// <summary>
        /// Copies what is known about a press that did nothing into a response that was cut short after the press was
        /// sent, so the interruption does not hide it.
        /// </summary>
        internal static SimulateMouseUiResponse AddPressDiagnosis(SimulateMouseUiResponse response, MouseUiHitReport hit)
        {
            response.NotInteractableReason = hit.NotInteractableReason;
            response.BlockedTargetPath = hit.BlockedTargetPath;
            return response;
        }

        internal static SimulateMouseUiResponse CreateClickResult(
            MouseUiSimulationCommand parameters,
            Vector2 inputPos,
            MouseUiHitReport hit)
        {
            string? targetName = hit.Name;
            return new SimulateMouseUiResponse
            {
                Success = true,
                Message = hit.HasHit
                    ? (parameters.BypassRaycast
                        ? $"Bypass-clicked '{targetName}' at ({inputPos.x:F1}, {inputPos.y:F1}) via '{parameters.TargetPath}'"
                        : $"Clicked {DescribeHit(hit)} at ({inputPos.x:F1}, {inputPos.y:F1})") + DescribeNoReaction(hit)
                    : $"Clicked at ({inputPos.x:F1}, {inputPos.y:F1}) - {DescribeNoHit(hit, "clicks")}",
                Action = MouseAction.Click.ToString(),
                HitGameObjectName = targetName,
                UiSystem = hit.UiSystem,
                HitPath = hit.Path,
                NotInteractableReason = hit.NotInteractableReason,
                BlockedTargetPath = hit.BlockedTargetPath,
                PositionX = inputPos.x,
                PositionY = inputPos.y
            };
        }

        internal static SimulateMouseUiResponse CreateLongPressResult(
            MouseUiSimulationCommand parameters,
            Vector2 inputPos,
            MouseUiHitReport hit)
        {
            string? targetName = hit.Name;
            return new SimulateMouseUiResponse
            {
                Success = true,
                Message = hit.HasHit
                    ? (parameters.BypassRaycast
                        ? $"Bypass-long-pressed '{targetName}' at ({inputPos.x:F1}, {inputPos.y:F1}) via '{parameters.TargetPath}' for {parameters.Duration:F1}s"
                        : $"Long-pressed {DescribeHit(hit)} at ({inputPos.x:F1}, {inputPos.y:F1}) for {parameters.Duration:F1}s") + DescribeNoReaction(hit)
                    : $"Long-pressed at ({inputPos.x:F1}, {inputPos.y:F1}) for {parameters.Duration:F1}s - {DescribeNoHit(hit, "presses")}",
                Action = MouseAction.LongPress.ToString(),
                HitGameObjectName = targetName,
                UiSystem = hit.UiSystem,
                HitPath = hit.Path,
                NotInteractableReason = hit.NotInteractableReason,
                BlockedTargetPath = hit.BlockedTargetPath,
                PositionX = inputPos.x,
                PositionY = inputPos.y
            };
        }

        // Why name the element under the pointer: without it a click on a drag-only box reads as a miss, and the
        // caller cannot tell a wrong point from a wrong action.
        private static string DescribeNoHit(MouseUiHitReport hit, string pressNoun)
        {
            string? name = hit.UnpressedTargetName;
            if (name == null)
            {
                return "no UI element hit";
            }

            string blocked = hit.BlockedTargetPath != null
                ? $" It covers '{hit.BlockedTargetPath}', which takes {pressNoun}."
                : "";
            return $"no UI element hit: '{name}' under the pointer {DescribeUnpressedInput(hit.UnpressedTargetInput, pressNoun)}{blocked}{DescribeReasonSentence(hit)}";
        }

        private static string DescribeReasonSentence(MouseUiHitReport hit)
        {
            return hit.NotInteractableReason != null ? $" {hit.NotInteractableReason}." : "";
        }

        private static string DescribeNoReaction(MouseUiHitReport hit)
        {
            return hit.NotInteractableReason != null ? $" - {hit.NotInteractableReason}" : "";
        }

        private static string DescribeUnpressedInput(MouseUiUnpressedTargetInput input, string pressNoun)
        {
            switch (input)
            {
                case MouseUiUnpressedTargetInput.Drag:
                    return $"takes drags, not {pressNoun}. Use --action Drag.";
                case MouseUiUnpressedTargetInput.Drop:
                    return $"takes drops, not {pressNoun}. Drag something onto it with --action Drag.";
                default:
                    return $"takes no {pressNoun}.";
            }
        }

        internal static string DescribeHit(MouseUiHitReport hit)
        {
            return hit.UiSystem == MouseUiHitSystem.UIToolkit
                ? $"UI Toolkit element '{hit.Name}'"
                : $"'{hit.Name}'";
        }

        internal static SimulateMouseUiResponse CreateDragResult(
            MouseUiSimulationCommand parameters,
            Vector2 inputStart,
            Vector2 inputEnd,
            MouseUiHitReport hit)
        {
            return new SimulateMouseUiResponse
            {
                Success = true,
                Message = parameters.BypassRaycast
                    ? $"Bypass-dragged '{hit.Name}' from ({inputStart.x:F1}, {inputStart.y:F1}) to ({inputEnd.x:F1}, {inputEnd.y:F1}) via '{parameters.TargetPath}' at {parameters.DragSpeed:F0} px/s"
                    : $"Dragged {DescribeHit(hit)} from ({inputStart.x:F1}, {inputStart.y:F1}) to ({inputEnd.x:F1}, {inputEnd.y:F1}) at {parameters.DragSpeed:F0} px/s",
                Action = MouseAction.Drag.ToString(),
                HitGameObjectName = hit.Name,
                UiSystem = hit.UiSystem,
                HitPath = hit.Path,
                PositionX = inputStart.x,
                PositionY = inputStart.y,
                EndPositionX = inputEnd.x,
                EndPositionY = inputEnd.y
            };
        }

        internal static SimulateMouseUiResponse CreateDragEndResult(
            MouseUiSimulationCommand parameters,
            Vector2 inputEnd,
            MouseUiHitReport hit)
        {
            return new SimulateMouseUiResponse
            {
                Success = true,
                Message = $"Drag ended on {DescribeHit(hit)} at ({inputEnd.x:F1}, {inputEnd.y:F1}) at {parameters.DragSpeed:F0} px/s",
                Action = MouseAction.DragEnd.ToString(),
                HitGameObjectName = hit.Name,
                UiSystem = hit.UiSystem,
                HitPath = hit.Path,
                PositionX = inputEnd.x,
                PositionY = inputEnd.y
            };
        }

        // Message must state whether the pointer event was already dispatched, since AI
        // callers rely on this text to decide whether the click/press actually reached the
        // target instead of only its overlay animation being interrupted.
        internal static SimulateMouseUiResponse CreateInterruptedResult(
            MouseAction action,
            Vector2 position,
            string? hitGameObjectName,
            string message)
        {
            SimulateMouseUiResponse result = new()
            {
                Success = true,
                Message = message,
                Action = action.ToString(),
                HitGameObjectName = hitGameObjectName,
                PositionX = position.x,
                PositionY = position.y,
                InterruptedByPausePoint = true
            };
            AttachPausePointHit(result);
            return result;
        }

        private static void AttachPausePointHit(SimulateMouseUiResponse result)
        {
            if (result == null)
            {
                Debug.Assert(false, "result must not be null");
                return;
            }

            UloopPausePointSnapshot? snapshot = UloopPausePointRegistry.GetLatestHitSnapshot();
            if (snapshot == null)
            {
                return;
            }

            if (!snapshot.IsHit)
            {
                return;
            }

            string? snapshotId = snapshot.Id;
            if (string.IsNullOrEmpty(snapshotId))
            {
                return;
            }

            result.PausePointId = snapshotId;
            result.PausePointHitCount = snapshot.HitCount;
            result.PausePointHits = CollectPausePointHits();
        }

        // One input can hit several markers in the same frame; the representative
        // PausePointId alone forced agents into extra status calls to find the others.
        private static List<UnityCliLoopPausePointHit> CollectPausePointHits()
        {
            List<UnityCliLoopPausePointHit> hits = new();
            foreach (UloopPausePointSnapshot snapshot in UloopPausePointRegistry.GetHitSnapshots())
            {
                if (!snapshot.IsHit || string.IsNullOrEmpty(snapshot.Id))
                {
                    continue;
                }
                hits.Add(new UnityCliLoopPausePointHit
                {
                    Id = snapshot.Id,
                    HitCount = snapshot.HitCount
                });
            }
            return hits;
        }
    }
}
