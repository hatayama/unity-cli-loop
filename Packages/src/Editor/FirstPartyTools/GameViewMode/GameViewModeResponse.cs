using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reports which Play Mode view was showing before and after a game-view-mode request.
    /// </summary>
    public sealed class GameViewModeResponse : UnityCliLoopToolResponse
    {
        /// <summary>
        /// View before the request: "GameView", "Simulator", "None", or "Other".
        /// </summary>
        public string PreviousView { get; set; } = "";

        /// <summary>
        /// View after the request, using the same values as <see cref="PreviousView"/>.
        /// </summary>
        public string View { get; set; } = "";

        /// <summary>
        /// True when the request swapped the tab, opened a view, or changed the shown device.
        /// </summary>
        public bool Changed { get; set; }

        /// <summary>
        /// Orientation the Device Simulator renders after the request. Present only when the
        /// current view is the Simulator and the orientation could be read.
        /// </summary>
        public string SimulatorOrientation { get; set; }

        public bool ShouldSerializeSimulatorOrientation()
        {
            return !string.IsNullOrEmpty(SimulatorOrientation);
        }

        /// <summary>
        /// Name of the device the Simulator shows after the request. Present only when the request
        /// succeeded and the current view is the Simulator.
        /// </summary>
        public string Device { get; set; }

        public bool ShouldSerializeDevice()
        {
            return !string.IsNullOrEmpty(Device);
        }

        /// <summary>
        /// Device names: every device with --list-devices, or the candidates (or every device) when
        /// --device matched several devices or none. Absent otherwise.
        /// </summary>
        public string[] AvailableDevices { get; set; }

        public bool ShouldSerializeAvailableDevices()
        {
            return AvailableDevices != null;
        }

        /// <summary>
        /// Size the Play Mode view renders at after the request, in pixels. Present only when a Game view or
        /// Simulator is open after a successful request that changed nothing; after a change Unity lays out the
        /// new size later, so the next call reports it.
        /// </summary>
        public int? RenderWidth { get; set; }

        public bool ShouldSerializeRenderWidth()
        {
            return RenderWidth.HasValue;
        }

        public int? RenderHeight { get; set; }

        public bool ShouldSerializeRenderHeight()
        {
            return RenderHeight.HasValue;
        }

        /// <summary>
        /// Dots per inch of the simulated screen, which scales UI set to a constant physical size. Present only
        /// when the Simulator is open after a successful request and its device could be read.
        /// </summary>
        public float? SimulatorDpi { get; set; }

        public bool ShouldSerializeSimulatorDpi()
        {
            return SimulatorDpi.HasValue;
        }

        public string Message { get; set; } = "";

        public string Warning { get; set; } = "";

        public bool ShouldSerializeWarning()
        {
            return !string.IsNullOrEmpty(Warning);
        }
    }
}
