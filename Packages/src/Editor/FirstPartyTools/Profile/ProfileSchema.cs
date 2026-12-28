using System.ComponentModel;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Describes the parameters accepted by the profile tool. Everything but the action belongs to the start: a
    /// measurement that ends by itself is evaluated before anybody asks for it.
    /// </summary>
    public sealed class ProfileSchema : UnityCliLoopToolSchema
    {
        public ProfileAction Action { get; set; } = ProfileAction.start;

        /// <summary>Null for the default, so that it can be refused where it has no meaning.</summary>
        public float? SlowFrameMs { get; set; }

        public bool Compare { get; set; }

        public bool Allocations { get; set; }

        /// <summary>The method whose lines are measured, as Type.Method. Empty measures the frames.</summary>
        public string Lines { get; set; } = "";

        /// <summary>
        /// Sent with a stop by the one-shot of the CLI when it was cancelled or its trigger failed. The measurement then does
        /// not show what was asked for, so a later --compare must not read it.
        /// </summary>
        [Browsable(false)]
        public bool Interrupted { get; set; }
    }
}
