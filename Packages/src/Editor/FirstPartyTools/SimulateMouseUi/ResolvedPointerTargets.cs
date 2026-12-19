#nullable enable
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Carries raw and hierarchy-resolved pointer targets or a resolution failure.
    /// </summary>
    internal readonly struct ResolvedPointerTargets
    {
        private ResolvedPointerTargets(
            GameObject? rawTarget,
            GameObject? pressTarget,
            GameObject? clickTarget,
            GameObject? target,
            UguiPressHandlers blockedHandlers,
            SimulateMouseUiResponse? failureResponse)
        {
            RawTarget = rawTarget;
            PressTarget = pressTarget;
            ClickTarget = clickTarget;
            Target = target;
            BlockedHandlers = blockedHandlers;
            FailureResponse = failureResponse;
        }

        public static ResolvedPointerTargets Empty { get; } =
            new(null, null, null, null, default, null);

        public GameObject? RawTarget { get; }
        public GameObject? PressTarget { get; }
        public GameObject? ClickTarget { get; }
        public GameObject? Target { get; }

        // What would take the press if RawTarget were not in front. Only looked for when RawTarget leads to no target
        // of its own.
        public UguiPressHandlers BlockedHandlers { get; }
        public SimulateMouseUiResponse? FailureResponse { get; }

        public static ResolvedPointerTargets Success(
            GameObject rawTarget,
            GameObject? pressTarget,
            GameObject? clickTarget,
            GameObject? target)
        {
            return new ResolvedPointerTargets(rawTarget, pressTarget, clickTarget, target, default, null);
        }

        public ResolvedPointerTargets WithBlockedHandlers(UguiPressHandlers blockedHandlers)
        {
            Debug.Assert(Target == null, "A press that has a target is not blocked.");
            return new ResolvedPointerTargets(RawTarget, PressTarget, ClickTarget, Target, blockedHandlers, FailureResponse);
        }

        public static ResolvedPointerTargets Failure(
            SimulateMouseUiResponse? failureResponse)
        {
            Debug.Assert(failureResponse != null, "Failure response must exist when target resolution fails.");
            return new ResolvedPointerTargets(null, null, null, null, default, failureResponse);
        }
    }
}
