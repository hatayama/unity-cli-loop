using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Saves what one camera of the loaded scenes sees as a PNG, whether the game draws that camera now or not. A name that
    /// several cameras have captures none of them: the answer tells them apart instead.
    /// </summary>
    internal sealed class CameraScreenshotUseCase
    {
        private readonly ISceneCameraRenderer _renderer;
        private readonly Func<CancellationToken, Task<bool>> _settleScene;
        private readonly Func<bool> _cannotRender;

        /// <param name="settleScene">Brings the scenes up to date before the capture; false when that took too long</param>
        /// <param name="cannotRender">Whether the Editor has no graphics device to draw with</param>
        internal CameraScreenshotUseCase(
            ISceneCameraRenderer renderer = null,
            Func<CancellationToken, Task<bool>> settleScene = null,
            Func<bool> cannotRender = null)
        {
            _renderer = renderer ?? new SceneCameraRenderer();
            _settleScene = settleScene ?? SettleSceneAsync;
            _cannotRender = cannotRender ?? OffscreenGameRender.IsBatchWithoutGraphicsDeviceForCurrentEditor;
        }

        /// <summary>
        /// Must start on the editor main thread. Invalid input is rejected before anything is drawn.
        /// </summary>
        internal async Task<ScreenshotResponse> CaptureAsync(ScreenshotSchema request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ScreenshotParameterValidator.ValidateCamera(request);
            string correlationId = UnityCliLoopConstants.GenerateCorrelationId();
            if (_cannotRender())
            {
                return ScreenshotCaptureResults.CreateNoGraphicsDeviceResult(correlationId);
            }

            VibeLogger.LogInfo("screenshot_camera_start", "Camera screenshot started", new { request.Camera }, correlationId: correlationId);
            SynchronizationContext editorContext = CapturedEditorSynchronizationContext.RequireCurrent("camera screenshot");
            bool sceneSettled = await _settleScene(ct).ConfigureAwait(false);
            if (!sceneSettled)
            {
                return ScreenshotCaptureResults.CreateTimedOutResult("Editor update", correlationId, new List<ScreenshotInfo>());
            }

            await CapturedEditorSynchronizationContext.SwitchTo(editorContext, ct);
            ScreenshotResponse response = Capture(request);
            VibeLogger.LogInfo("screenshot_camera_complete", response.Message, new { response.Success }, correlationId: correlationId);
            return response;
        }

        // Play Mode keeps its scenes up to date by itself, and a paused game must stay at the moment it was stopped at.
        private static Task<bool> SettleSceneAsync(CancellationToken ct)
        {
            return EditorApplication.isPlaying
                ? Task.FromResult(true)
                : EditModeSceneSettler.SettleAsync(UnityCliLoopConstants.EDITOR_FRAME_WAIT_TIMEOUT_MS, ct);
        }

        private ScreenshotResponse Capture(ScreenshotSchema request)
        {
            Camera[] cameras = SceneCameraFinder.FindAll();
            SceneCameraEntry[] entries = cameras.Select(SceneCameraFinder.Describe).ToArray();
            SceneCameraSelector selector = new(entries);
            SceneCameraAnswers answers = new(entries, selector);
            int[] matches = selector.FindMatches(request.Camera);
            if (matches.Length != 1)
            {
                return answers.CreateNotChosen(request.Camera, matches, EditorApplication.isPlaying);
            }

            int chosen = matches[0];
            Camera camera = cameras[chosen];
            if (UrpCameraRules.IsOverlay(camera))
            {
                int[] baseCameras = UrpCameraRules.FindBaseCameras(camera, cameras)
                    .Select(baseCamera => Array.IndexOf(cameras, baseCamera))
                    .ToArray();
                return answers.CreateOnlyOnTopOfOthers(chosen, baseCameras);
            }

            Texture2D image = _renderer.Render(camera, OffscreenGameRender.GetRenderSize());
            if (image == null)
            {
                return answers.CreateNothingDrawn(chosen);
            }

            ScreenshotInfo info = Save(image, camera.name, request);
            return new ScreenshotResponse
            {
                Success = true,
                ResolvedCaptureMode = UnityCliLoopConstants.SCREENSHOT_RESOLVED_CAPTURE_MODE_CAMERA,
                Message = answers.DescribeCapture(
                    chosen,
                    DrawsOverOthers(camera.clearFlags, GraphicsSettings.currentRenderPipeline == null)),
                Screenshots = new List<ScreenshotInfo> { info }
            };
        }

        // Writes the image, destroys it and describes the file.
        private static ScreenshotInfo Save(Texture2D image, string cameraName, ScreenshotSchema request)
        {
            GameCaptureMoment moment = EditorApplication.isPlaying ? GameCaptureMoment.Now() : default;
            try
            {
                if (!Mathf.Approximately(request.ResolutionScale, 1f))
                {
                    // ApplyResolutionScaling destroys the original only after it succeeds, so finally destroys exactly one texture.
                    image = EditorWindowCaptureUtility.ApplyResolutionScaling(image, request.ResolutionScale);
                }

                ScreenshotInfo info = ScreenshotImageFile.Save(image, $"Camera_{cameraName}", request);
                info.ImageCoordinateSystem = UnityCliLoopConstants.COORDINATE_SYSTEM_TOP_LEFT_CAMERA_IMAGE;
                info.ScreenshotToInputFormula = UnityCliLoopConstants.SCREENSHOT_CAMERA_TO_INPUT_FORMULA_UNAVAILABLE;
                ScreenshotCaptureResults.ApplyCaptureMoment(info, moment, moment);
                return info;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        /// <summary>
        /// Whether the game keeps the picture of the cameras before and draws a camera with these flags over it.
        /// Why only the Built-in pipeline: the others clear the picture for each camera, or promise nothing about what is
        /// left of it.
        /// </summary>
        internal static bool DrawsOverOthers(CameraClearFlags clearFlags, bool isBuiltInPipeline)
        {
            return isBuiltInPipeline && clearFlags is CameraClearFlags.Depth or CameraClearFlags.Nothing;
        }
    }
}
