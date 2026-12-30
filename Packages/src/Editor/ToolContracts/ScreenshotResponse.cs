#nullable enable

using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Describes Screenshot information collected by the owning workflow.
    /// </summary>
    public class ScreenshotInfo
    {
        public string ImagePath { get; set; } = "";
        public long FileSizeBytes { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string ImageCoordinateSystem { get; set; } = UnityCliLoopConstants.COORDINATE_SYSTEM_TOP_LEFT_WINDOW;
        public float ResolutionScale { get; set; } = 1.0f;

        // Y offset to add to image pixel Y to get simulate-mouse Y coordinate.
        // Only meaningful when ImageCoordinateSystem is the Game View system.
        public int ImageToInputOffsetY { get; set; }

        public float GameViewWidth { get; set; }
        public float GameViewHeight { get; set; }
        public string ScreenshotToInputFormula { get; set; } = UnityCliLoopConstants.SCREENSHOT_WINDOW_TO_INPUT_FORMULA_UNAVAILABLE;
        public string UnityInputFormula { get; set; } = "";
        public List<UIElementInfo> AnnotatedElements { get; set; } = new List<UIElementInfo>();
        public List<RaycastLayerSummaryInfo> RaycastLayerSummaries { get; set; } = new List<RaycastLayerSummaryInfo>();
        public List<string> RaycastLayerNamesChecked { get; set; } = new List<string>();

        // Time.time and Time.frameCount when a rendering or camera capture in Play Mode read its image; null for other
        // captures.
        public float? CapturedAtGameTime { get; set; }
        public int? CapturedAtFrame { get; set; }
        // Time.time when the Editor started that capture, so CapturedAtGameTime minus this is the time the capture itself
        // took; null for other captures.
        public float? RequestedAtGameTime { get; set; }

        // Why omit the rendering formula: it is a constant the skill documents, so repeating it in
        // every rendering response only costs tokens. Window, camera and prefab captures carry a warning
        // that their pixels cannot be used as input, which is specific to them and stays.
        public bool ShouldSerializeScreenshotToInputFormula()
        {
            return !string.IsNullOrEmpty(ScreenshotToInputFormula)
                && ScreenshotToInputFormula != UnityCliLoopConstants.SCREENSHOT_RENDERING_TO_INPUT_FORMULA;
        }

        // Why omit the Game View formula: it is the same constant for every rendering capture and
        // the skill documents it; window captures leave it empty.
        public bool ShouldSerializeUnityInputFormula()
        {
            return !string.IsNullOrEmpty(UnityInputFormula)
                && UnityInputFormula != UnityCliLoopConstants.COORDINATE_CONVERSION_FORMULA_GAME_VIEW_INPUT_TO_UNITY;
        }

        // Why omit when empty: elements exist only when an annotation option found something.
        public bool ShouldSerializeAnnotatedElements()
        {
            return AnnotatedElements != null && AnnotatedElements.Count > 0;
        }

        // Why omit when unknown: only a rendering or camera capture in Play Mode reads a game frame.
        public bool ShouldSerializeCapturedAtGameTime()
        {
            return CapturedAtGameTime.HasValue;
        }

        // Why omit when unknown: only a rendering or camera capture in Play Mode reads a game frame.
        public bool ShouldSerializeRequestedAtGameTime()
        {
            return RequestedAtGameTime.HasValue;
        }

        // Why omit when unknown: only a rendering or camera capture in Play Mode reads a game frame.
        public bool ShouldSerializeCapturedAtFrame()
        {
            return CapturedAtFrame.HasValue;
        }

        // Why omit when empty: summaries exist only for --annotate-raycast-grid captures.
        public bool ShouldSerializeRaycastLayerSummaries()
        {
            return RaycastLayerSummaries != null && RaycastLayerSummaries.Count > 0;
        }

        // Why omit when empty: checked layer names exist only for --annotate-raycast-grid captures.
        public bool ShouldSerializeRaycastLayerNamesChecked()
        {
            return RaycastLayerNamesChecked != null && RaycastLayerNamesChecked.Count > 0;
        }
    }

    /// <summary>
    /// Carries the response data returned by the Screenshot tool.
    /// </summary>
    public class ScreenshotResponse : UnityCliLoopToolResponse
    {
        public List<ScreenshotInfo> Screenshots { get; set; } = new List<ScreenshotInfo>();
        public bool TimedOut { get; set; }
        public string Message { get; set; } = "";
        public string Warning { get; set; } = "";
        public string ResolvedCaptureMode { get; set; } = "";
        public string[] NextActions { get; set; } = new string[0];

        public int ScreenshotCount => Screenshots.Count;

        // Why omit empty: Edit Mode and rendering captures must not grow a Warning field.
        public bool ShouldSerializeWarning()
        {
            return !string.IsNullOrEmpty(Warning);
        }

        // Why omit false: only a capture that timed out needs to say so.
        public bool ShouldSerializeTimedOut()
        {
            return TimedOut;
        }

        // Why omit empty: a successful capture has nothing to add beyond its fields.
        public bool ShouldSerializeMessage()
        {
            return !string.IsNullOrEmpty(Message);
        }

        // Why omit empty: an empty list tells the agent nothing.
        public bool ShouldSerializeNextActions()
        {
            return NextActions != null && NextActions.Length > 0;
        }
    }
}
