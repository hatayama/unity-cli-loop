#nullable enable

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a simulated press hit, captured as plain strings so responses never read UnityEngine objects or
    /// UI Toolkit elements after an await.
    /// </summary>
    internal sealed class MouseUiHitReport
    {
        internal MouseUiHitReport(string? name, string? path, string? uiSystem)
        {
            Name = name;
            Path = path;
            UiSystem = uiSystem;
        }

        internal static MouseUiHitReport None { get; } = new MouseUiHitReport(null, null, null);

        /// <summary>
        /// Reports no hit for a pointer over an element that takes no click or press, naming that element and what
        /// it takes instead.
        /// </summary>
        internal static MouseUiHitReport ForUnpressedTarget(string name, MouseUiUnpressedTargetInput input)
        {
            MouseUiHitReport report = new MouseUiHitReport(null, null, null);
            report.UnpressedTargetName = name;
            report.UnpressedTargetInput = input;
            return report;
        }

        // Null means nothing was hit; the wire contract of HitGameObjectName depends on that.
        internal string? Name { get; }
        internal string? Path { get; }
        internal string? UiSystem { get; }
        internal bool HasHit => Name != null;

        // Set only on a report with no hit, for the element under the pointer that took no click or press.
        internal string? UnpressedTargetName { get; private set; }
        internal MouseUiUnpressedTargetInput UnpressedTargetInput { get; private set; }
    }
}
