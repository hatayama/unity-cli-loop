using System;
using System.Collections.Generic;
using System.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Words what a capture of one camera answers. Cameras appear with the --camera value that means only them.
    /// </summary>
    internal sealed class SceneCameraAnswers
    {
        private const int MaxListedCameras = 20;
        private const string RetryAction = "Retry with --camera and one of the quoted values in Message.";

        private readonly IReadOnlyList<SceneCameraEntry> _cameras;
        private readonly SceneCameraSelector _selector;
        private readonly bool _hasSeveralScenes;

        internal SceneCameraAnswers(IReadOnlyList<SceneCameraEntry> cameras, SceneCameraSelector selector)
        {
            _cameras = cameras ?? throw new ArgumentNullException(nameof(cameras));
            _selector = selector ?? throw new ArgumentNullException(nameof(selector));
            _hasSeveralScenes = cameras.Select(camera => camera.SceneName).Distinct().Skip(1).Any();
        }

        /// <summary>
        /// Names the camera of a finished capture and what its picture does not show.
        /// </summary>
        /// <param name="drawsOverOthers">Whether the game draws the camera over the picture of other cameras</param>
        internal string DescribeCapture(int camera, bool drawsOverOthers)
        {
            string message = $"Captured camera {Describe(camera)}.";
            if (_cameras[camera].IsOff)
            {
                message += " The game does not show this picture now.";
            }

            if (drawsOverOthers)
            {
                message += " The game draws it over other cameras, which are left out here; black is where it draws nothing.";
            }

            return message;
        }

        /// <summary>
        /// Failure for a value that means no camera or several. It lists the cameras to choose from instead of taking one.
        /// </summary>
        internal ScreenshotResponse CreateNotChosen(string value, IReadOnlyList<int> matches, bool isPlaying)
        {
            if (_cameras.Count == 0)
            {
                return CreateFailure("The loaded scenes have no camera.", AddPlayModeAction(Array.Empty<string>(), isPlaying));
            }

            if (matches.Count > 1)
            {
                return CreateFailure(
                    $"{matches.Count} cameras match '{value}', so none was captured: {List(matches)}.",
                    AddListAction(new[] { RetryAction }, matches));
            }

            // Those that contain the value in other letter case come first, because they are the likely ones.
            int[] likelyFirst = Enumerable.Range(0, _cameras.Count)
                .OrderByDescending(camera => _cameras[camera].Path.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
                .ToArray();
            return CreateFailure(
                $"No loaded camera has the name or path '{value}'. The cameras are {List(likelyFirst)}.",
                AddListAction(AddPlayModeAction(new[] { RetryAction }, isPlaying), likelyFirst));
        }

        /// <summary>
        /// Failure for a camera that URP draws only on top of others.
        /// </summary>
        internal ScreenshotResponse CreateOnlyOnTopOfOthers(int camera, IReadOnlyList<int> baseCameras)
        {
            string reason = $"Camera {Describe(camera)} is a URP Overlay camera: it is drawn only on top of a Base camera and has no picture of its own.";
            return baseCameras.Count == 0
                ? CreateFailure(
                    $"{reason} No Base camera has it in its stack, so the game does not show it either.",
                    new[] { "Add it to the stack of a Base camera, then capture that camera." })
                : CreateFailure(
                    $"{reason} It is part of the picture of {List(baseCameras)}.",
                    new[] { RetryAction });
        }

        /// <summary>
        /// Failure for a camera that no picture came from.
        /// </summary>
        internal ScreenshotResponse CreateNothingDrawn(int camera)
        {
            return CreateFailure(
                $"Nothing was drawn for camera {Describe(camera)}: its Viewport Rect covers no part of the screen, or the render pipeline skips it.",
                new[] { "Check the Viewport Rect of the camera and the settings of the render pipeline." });
        }

        private string List(IReadOnlyList<int> cameras)
        {
            string listed = string.Join(", ", cameras.Take(MaxListedCameras).Select(Describe));
            int left = cameras.Count - MaxListedCameras;
            return left > 0 ? $"{listed}, and {left} more" : listed;
        }

        private string Describe(int camera)
        {
            SceneCameraEntry entry = _cameras[camera];
            List<string> notes = new();
            // The name of the only scene would tell no camera from another.
            if (_hasSeveralScenes)
            {
                notes.Add(string.IsNullOrEmpty(entry.SceneName) ? "unsaved scene" : $"scene {entry.SceneName}");
            }

            if (entry.IsOff)
            {
                notes.Add("off");
            }

            string value = $"\"{_selector.CreateValue(camera)}\"";
            return notes.Count == 0 ? value : $"{value} ({string.Join(", ", notes)})";
        }

        private static string[] AddPlayModeAction(string[] actions, bool isPlaying)
        {
            return isPlaying
                ? actions
                : actions
                    .Append("If a script creates the camera, run `uloop control-play-mode --action Play` first.")
                    .ToArray();
        }

        // Why the number of all cameras instead of the listed ones: the command finds every camera, so a lower limit could
        // leave out some of the listed.
        private string[] AddListAction(string[] actions, IReadOnlyList<int> listed)
        {
            return listed.Count <= MaxListedCameras
                ? actions
                : actions
                    .Append($"To see every camera, run `uloop find-game-objects --required-components Camera --include-inactive --max-count {_cameras.Count}`.")
                    .ToArray();
        }

        private static ScreenshotResponse CreateFailure(string message, string[] nextActions)
        {
            return new ScreenshotResponse
            {
                Success = false,
                Message = message,
                NextActions = nextActions
            };
        }
    }
}
