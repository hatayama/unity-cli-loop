
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Describes the parameters accepted by the Simulate Mouse UI tool.
    /// </summary>
    public class SimulateMouseUiSchema : UnityCliLoopToolSchema
    {
        public UnityCliLoopMouseUiAction Action { get; set; } = UnityCliLoopMouseUiAction.Click;

        // Nullable because 0 is a valid position: only null tells a coordinate the caller left out from one
        // the caller set to the top-left corner.
        public float? X { get; set; } = null;
        public float? Y { get; set; } = null;
        public float? FromX { get; set; } = null;
        public float? FromY { get; set; } = null;
        public float DragSpeed { get; set; } = UnityCliLoopInputSimulationDefaults.MouseUiDragSpeed;
        public float Duration { get; set; } = UnityCliLoopInputSimulationDefaults.MouseUiDuration;
        public UnityCliLoopMouseButton Button { get; set; } = UnityCliLoopMouseButton.Left;
        public bool BypassRaycast { get; set; } = false;
        public string TargetPath { get; set; } = "";
        public string DropTargetPath { get; set; } = "";
    }
}
