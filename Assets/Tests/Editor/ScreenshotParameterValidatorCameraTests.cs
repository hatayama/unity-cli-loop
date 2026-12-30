using System;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which options a request for the picture of one camera refuses before anything is drawn.
    /// </summary>
    public sealed class ScreenshotParameterValidatorCameraTests
    {
        /// <summary>
        /// Verifies an option that asks for another picture is refused by the name the caller typed, instead of being ignored.
        /// </summary>
        [TestCase("AnnotateElements", "--annotate-elements")]
        [TestCase("AnnotateRaycastGrid", "--annotate-raycast-grid")]
        [TestCase("ElementsOnly", "--elements-only")]
        [TestCase("RaycastLayerMask", "--raycast-layer-mask")]
        [TestCase("PrefabPath", "--prefab-path")]
        [TestCase("PrefabBackgroundColor", "--prefab-background-color")]
        [TestCase("CaptureMode", "--capture-mode window")]
        [TestCase("WindowName", "--window-name")]
        public void ValidateCamera_WithAnOptionForAnotherPicture_RefusesItByName(string option, string spelled)
        {
            ScreenshotSchema request = CreateRequest();
            switch (option)
            {
                case "AnnotateElements": request.AnnotateElements = true; break;
                case "AnnotateRaycastGrid": request.AnnotateRaycastGrid = true; break;
                case "ElementsOnly": request.ElementsOnly = true; break;
                case "RaycastLayerMask": request.RaycastLayerMask = "Default"; break;
                case "PrefabPath": request.PrefabPath = "Assets/Any.prefab"; break;
                case "PrefabBackgroundColor": request.PrefabBackgroundColor = "#336699"; break;
                case "CaptureMode": request.CaptureMode = CaptureMode.window; break;
                case "WindowName": request.WindowName = "Scene"; break;
                default: throw new ArgumentOutOfRangeException(nameof(option), option, "No such option");
            }

            AssertRefused(request, $"{spelled} cannot be combined with --camera");
        }

        /// <summary>
        /// Verifies the values that mean the game's picture are accepted, because a camera draws a part of that picture.
        /// </summary>
        [TestCase(CaptureMode.auto, "Game")]
        [TestCase(CaptureMode.rendering, "Game")]
        [TestCase(CaptureMode.GameView, "Simulator")]
        [TestCase(CaptureMode.auto, "")]
        public void ValidateCamera_WithTheGameAsTarget_Accepts(CaptureMode captureMode, string windowName)
        {
            ScreenshotSchema request = CreateRequest();
            request.CaptureMode = captureMode;
            request.WindowName = windowName;

            Assert.DoesNotThrow(() => ScreenshotParameterValidator.ValidateCamera(request));
        }

        /// <summary>
        /// Verifies the scale and the file name are checked as for every other capture.
        /// </summary>
        [TestCase(0.05f, "", "ResolutionScale must be between 0.1 and 1.0")]
        [TestCase(1f, "folder/name.png", "OutputFileName")]
        public void ValidateCamera_WithAValueThatNoCaptureTakes_Refuses(float scale, string fileName, string expected)
        {
            ScreenshotSchema request = CreateRequest();
            request.ResolutionScale = scale;
            request.OutputFileName = fileName;

            AssertRefused(request, expected);
        }

        private static ScreenshotSchema CreateRequest()
        {
            return new ScreenshotSchema { Camera = "Main Camera" };
        }

        private static void AssertRefused(ScreenshotSchema request, string expected)
        {
            UnityCliLoopToolParameterValidationException refusal = Assert.Throws<UnityCliLoopToolParameterValidationException>(
                () => ScreenshotParameterValidator.ValidateCamera(request));
            Assert.That(refusal.Message, Does.Contain(expected));
        }
    }
}
