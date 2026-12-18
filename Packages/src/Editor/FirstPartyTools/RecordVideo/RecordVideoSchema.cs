using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Describes the parameters accepted by the record-video tool.
    /// </summary>
    public sealed class RecordVideoSchema : UnityCliLoopToolSchema
    {
        public RecordVideoAction Action { get; set; } = RecordVideoAction.start;

        public int FrameRate { get; set; } = 30;

        public int MaxDurationSeconds { get; set; } = 60;

        public string OutputPath { get; set; } = "";

        public string WindowName { get; set; } = "";

        public WindowMatchMode MatchMode { get; set; } = WindowMatchMode.exact;

        public float ResolutionScale { get; set; } = 1.0f;

        public RecordVideoQuality Quality { get; set; } = RecordVideoQuality.medium;

        public bool Audio { get; set; } = false;
    }
}
