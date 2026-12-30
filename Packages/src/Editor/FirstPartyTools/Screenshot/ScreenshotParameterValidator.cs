using System;
using System.Collections.Generic;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Validates ScreenshotSchema parameters before capture begins.
    /// </summary>
    internal static class ScreenshotParameterValidator
    {
        internal static void Validate(ScreenshotSchema request)
        {
            if (!string.IsNullOrEmpty(request.PrefabBackgroundColor))
            {
                throw new UnityCliLoopToolParameterValidationException("PrefabBackgroundColor requires PrefabPath");
            }

            if (request.CaptureMode != CaptureMode.rendering &&
                string.IsNullOrEmpty(request.WindowName))
            {
                throw new UnityCliLoopToolParameterValidationException("WindowName cannot be null or empty");
            }

            ValidateResolutionScale(request);
            ValidateOutputFileName(request);

            ValidateCaptureTarget(request);

            if (request.ElementsOnly &&
                !request.AnnotateElements &&
                !request.AnnotateRaycastGrid)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    "ElementsOnly requires AnnotateElements=true or AnnotateRaycastGrid=true");
            }

            RaycastLayerMaskResolution raycastLayerMaskResolution = ResolveRaycastLayerMask(request);
            if (raycastLayerMaskResolution.HasLayerNames && !request.AnnotateRaycastGrid)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    "RaycastLayerMask requires AnnotateRaycastGrid=true");
            }

            if (!raycastLayerMaskResolution.IsValid)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    CreateInvalidRaycastLayerMaskMessage(raycastLayerMaskResolution));
            }
        }

        // Rejects options that ask for the game and for another window at once. Why reject: the capture can show only one
        // of them, and the image does not say which option was ignored.
        private static void ValidateCaptureTarget(ScreenshotSchema request)
        {
            string gameOnlyOption = ScreenshotGameOnlyOptions.FindFirst(request);
            bool namesAnotherWindow = ScreenshotWindowNameResolver.NamesAnotherWindow(request.WindowName);
            if (gameOnlyOption != null && namesAnotherWindow)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"{gameOnlyOption} works only on the game's picture, but --window-name names the window '{request.WindowName}'. Drop --window-name.");
            }

            if (gameOnlyOption != null && request.CaptureMode != CaptureMode.rendering)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"{gameOnlyOption} cannot be combined with --capture-mode window, because it works only on the game's picture. Drop --capture-mode or use --capture-mode rendering.");
            }

            if (request.CaptureMode == CaptureMode.rendering && namesAnotherWindow)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"--capture-mode rendering (or GameView) captures only the game, but --window-name names the window '{request.WindowName}'. Drop --capture-mode to capture that window, or drop --window-name to capture the game.");
            }
        }

        // Why reject with ElementsOnly: that request writes no file, so a chosen name would silently name nothing.
        private static void ValidateOutputFileName(ScreenshotSchema request)
        {
            string problem = ScreenshotFileNames.FindProblem(request.OutputFileName);
            if (problem != null)
            {
                throw new UnityCliLoopToolParameterValidationException(problem);
            }

            if (request.ElementsOnly && !string.IsNullOrEmpty(request.OutputFileName))
            {
                throw new UnityCliLoopToolParameterValidationException(
                    "OutputFileName cannot be combined with ElementsOnly, which writes no image file");
            }
        }

        /// <summary>
        /// Validates a request for the picture of one camera; callers route here only when Camera is set.
        /// </summary>
        internal static void ValidateCamera(ScreenshotSchema request)
        {
            if (string.IsNullOrEmpty(request.Camera))
            {
                throw new ArgumentException("ValidateCamera requires Camera", nameof(request));
            }

            string otherPicture = FindOptionForAnotherPicture(request);
            if (otherPicture != null)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"{otherPicture} cannot be combined with --camera, which captures only what that camera sees. Drop one of them.");
            }

            ValidateResolutionScale(request);
            ValidateOutputFileName(request);
        }

        // The first option that asks for something else than the picture of one camera, spelled as the caller types it, or
        // null when there is none.
        private static string FindOptionForAnotherPicture(ScreenshotSchema request)
        {
            string gameOnlyOption = ScreenshotGameOnlyOptions.FindFirst(request);
            if (gameOnlyOption != null)
            {
                return gameOnlyOption;
            }

            if (!string.IsNullOrEmpty(request.RaycastLayerMask))
            {
                return "--raycast-layer-mask";
            }

            if (!string.IsNullOrEmpty(request.PrefabPath))
            {
                return "--prefab-path";
            }

            if (!string.IsNullOrEmpty(request.PrefabBackgroundColor))
            {
                return "--prefab-background-color";
            }

            if (request.CaptureMode == CaptureMode.window)
            {
                return "--capture-mode window";
            }

            return ScreenshotWindowNameResolver.NamesAnotherWindow(request.WindowName) ? "--window-name" : null;
        }

        /// <summary>
        /// Validates a prefab capture request; callers route here only when PrefabPath is set.
        /// </summary>
        internal static void ValidatePrefab(ScreenshotSchema request)
        {
            if (string.IsNullOrEmpty(request.PrefabPath))
            {
                throw new ArgumentException("ValidatePrefab requires PrefabPath", nameof(request));
            }

            if (request.CaptureMode != CaptureMode.auto)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    "CaptureMode cannot be combined with PrefabPath; prefab screenshots always render the asset in a preview scene");
            }

            if (request.AnnotateElements)
            {
                throw new UnityCliLoopToolParameterValidationException("AnnotateElements cannot be combined with PrefabPath");
            }

            if (request.ElementsOnly)
            {
                throw new UnityCliLoopToolParameterValidationException("ElementsOnly cannot be combined with PrefabPath");
            }

            if (request.AnnotateRaycastGrid)
            {
                throw new UnityCliLoopToolParameterValidationException("AnnotateRaycastGrid cannot be combined with PrefabPath");
            }

            if (!string.IsNullOrEmpty(request.RaycastLayerMask))
            {
                throw new UnityCliLoopToolParameterValidationException("RaycastLayerMask cannot be combined with PrefabPath");
            }

            ValidateResolutionScale(request);
            ValidateOutputFileName(request);

            if (!PrefabBackgroundColorParser.IsValid(request.PrefabBackgroundColor))
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"PrefabBackgroundColor must be #RRGGBB or #RRGGBBAA, got: {request.PrefabBackgroundColor}");
            }
        }

        private static void ValidateResolutionScale(ScreenshotSchema request)
        {
            if (request.ResolutionScale < 0.1f || request.ResolutionScale > 1.0f)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"ResolutionScale must be between 0.1 and 1.0, got: {request.ResolutionScale}");
            }
        }

        internal static RaycastLayerMaskResolution ResolveRaycastLayerMask(ScreenshotSchema request)
        {
            string raycastLayerMask = request.RaycastLayerMask ?? "";
            return RaycastLayerMaskResolver.Resolve(
                raycastLayerMask,
                GetAvailableLayerDefinitions());
        }

        internal static List<RaycastLayerDefinition> GetAvailableLayerDefinitions()
        {
            List<RaycastLayerDefinition> layerDefinitions = new();
            for (int layerIndex = 0; layerIndex <= 31; layerIndex++)
            {
                string layerName = LayerMask.LayerToName(layerIndex);
                if (string.IsNullOrEmpty(layerName))
                {
                    continue;
                }

                layerDefinitions.Add(new RaycastLayerDefinition
                {
                    Name = layerName,
                    Index = layerIndex
                });
            }

            return layerDefinitions;
        }

        internal static string CreateInvalidRaycastLayerMaskMessage(
            RaycastLayerMaskResolution raycastLayerMaskResolution)
        {
            string invalidLayerNames = string.Join(", ", raycastLayerMaskResolution.InvalidLayerNames);
            string validLayerNames = string.Join(", ", raycastLayerMaskResolution.ValidLayerNames);
            if (string.IsNullOrEmpty(validLayerNames))
            {
                validLayerNames = "(none)";
            }

            return $"RaycastLayerMask contains unknown layer name(s): {invalidLayerNames}. Valid layers: {validLayerNames}";
        }
    }
}
