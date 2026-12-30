using System.Collections.Generic;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds screenshot timeout, coordinate, and elements-only response payloads.
    /// </summary>
    internal static class ScreenshotCaptureResults
    {
        /// <summary>
        /// Timeout of a rendering capture, naming the frames it waited for: outside Play Mode it reads no Play Mode view.
        /// </summary>
        internal static ScreenshotResponse CreateRenderingTimedOutResult(bool isPlaying, string correlationId)
        {
            string waitName = isPlaying ? "Play Mode view rendering capture" : "Editor update";
            return CreateTimedOutResult(waitName, correlationId, new List<ScreenshotInfo>());
        }

        internal static ScreenshotResponse CreateTimedOutResult(
            string waitName,
            string correlationId,
            List<ScreenshotInfo> screenshots)
        {
            string message =
                $"Timed out after {UnityCliLoopConstants.EDITOR_FRAME_WAIT_TIMEOUT_MS}ms while waiting for {waitName} frames.";
            VibeLogger.LogWarning(
                "screenshot_timeout",
                message,
                new { WaitName = waitName, TimeoutMilliseconds = UnityCliLoopConstants.EDITOR_FRAME_WAIT_TIMEOUT_MS },
                correlationId: correlationId
            );

            return new ScreenshotResponse
            {
                Success = false,
                TimedOut = true,
                Message = message,
                NextActions = new[] { "Retry the screenshot after Unity finishes rendering the requested frame." },
                Screenshots = screenshots,
            };
        }

        /// <summary>
        /// Failure of a capture that renders, in a batch Editor without a graphics device.
        /// </summary>
        internal static ScreenshotResponse CreateNoGraphicsDeviceResult(string correlationId)
        {
            VibeLogger.LogError(
                "screenshot_rendering_requires_graphics_device",
                OffscreenGameRender.NoGraphicsDeviceMessage,
                correlationId: correlationId
            );
            return new ScreenshotResponse
            {
                Success = false,
                Message = OffscreenGameRender.NoGraphicsDeviceMessage,
                NextActions = new[] { "Start the Editor with graphics: on Linux, first set DISPLAY to an X display (a virtual one such as Xvfb works). Then run `uloop launch --restart --batch` and retry the rendering screenshot." }
            };
        }

        // Copies when a rendering capture started and when it read its image onto info; an unknown read moment
        // adds nothing, since a start without an image says nothing about the image.
        internal static void ApplyCaptureMoment(ScreenshotInfo info, GameCaptureMoment requested, GameCaptureMoment captured)
        {
            if (!captured.IsKnown)
            {
                return;
            }

            info.CapturedAtGameTime = captured.GameTime;
            info.CapturedAtFrame = captured.FrameCount;
            if (requested.IsKnown)
            {
                info.RequestedAtGameTime = requested.GameTime;
            }
        }

        internal static void ApplyRenderingCoordinateMetadata(
            ScreenshotInfo info,
            Vector2 gameViewSize,
            int imageToInputOffsetY = 0)
        {
            ScreenshotCoordinateMetadata.ApplyRendering(info, gameViewSize, imageToInputOffsetY);
        }

        internal static void ApplyWindowCoordinateMetadata(ScreenshotInfo info)
        {
            ScreenshotCoordinateMetadata.ApplyWindow(info);
        }

        internal static List<UIElementInfo> CreateResponseAnnotatedElements(
            List<UIElementInfo> uiElements,
            List<UIElementInfo> physicsColliderElements)
        {
            return ScreenshotResponseFactory.CreateResponseAnnotatedElements(uiElements, physicsColliderElements);
        }

        // why: ElementsOnly must use the capture-time measured GameViewSize, not the flow-start sample,
        // so SimY and GameViewHeight stay consistent with the full rendering capture path.
        internal static ScreenshotResponse BuildElementsOnlyScreenshotInfo(
            List<UIElementInfo> annotatedElements,
            List<UIElementInfo> physicsColliderElements,
            List<RaycastLayerSummaryInfo> raycastLayerSummaries,
            List<string> raycastLayerNamesChecked,
            float resolutionScale,
            GameRenderingImageInfo renderingInfo)
        {
            UIElementAnnotator.ConvertToSimCoordinates(
                annotatedElements,
                Mathf.RoundToInt(renderingInfo.GameViewSize.y));
            List<UIElementInfo> elementsOnlyAnnotatedElements =
                CreateResponseAnnotatedElements(annotatedElements, physicsColliderElements);
            ScreenshotInfo elementsOnlyInfo = new() { ResolutionScale = resolutionScale };
            ApplyRenderingCoordinateMetadata(
                elementsOnlyInfo,
                renderingInfo.GameViewSize,
                renderingInfo.ImageToInputOffsetY);
            elementsOnlyInfo.AnnotatedElements = elementsOnlyAnnotatedElements;
            elementsOnlyInfo.RaycastLayerSummaries = raycastLayerSummaries;
            elementsOnlyInfo.RaycastLayerNamesChecked = raycastLayerNamesChecked;
            return new ScreenshotResponse
            {
                Screenshots = new List<ScreenshotInfo> { elementsOnlyInfo }
            };
        }

        internal static string CreateInvalidRaycastLayerMaskMessage(
            RaycastLayerMaskResolution raycastLayerMaskResolution)
        {
            return ScreenshotParameterValidator.CreateInvalidRaycastLayerMaskMessage(raycastLayerMaskResolution);
        }

        internal static string SanitizeFileName(string name)
        {
            return ScreenshotFileWriter.SanitizeFileName(name);
        }
    }
}
