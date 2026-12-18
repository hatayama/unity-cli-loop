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
            GameObject? blockedTarget,
            SimulateMouseUiResponse? failureResponse)
        {
            RawTarget = rawTarget;
            PressTarget = pressTarget;
            ClickTarget = clickTarget;
            Target = target;
            BlockedTarget = blockedTarget;
            FailureResponse = failureResponse;
        }

        public static ResolvedPointerTargets Empty { get; } =
            new(null, null, null, null, null, null);

        public GameObject? RawTarget { get; }
        public GameObject? PressTarget { get; }
        public GameObject? ClickTarget { get; }
        public GameObject? Target { get; }

        // The nearest target behind RawTarget. Only looked for when RawTarget leads to no target of its own.
        public GameObject? BlockedTarget { get; }
        public SimulateMouseUiResponse? FailureResponse { get; }

        public static ResolvedPointerTargets Success(
            GameObject rawTarget,
            GameObject? pressTarget,
            GameObject? clickTarget,
            GameObject? target)
        {
            return new ResolvedPointerTargets(rawTarget, pressTarget, clickTarget, target, null, null);
        }

        public ResolvedPointerTargets WithBlockedTarget(GameObject? blockedTarget)
        {
            Debug.Assert(Target == null, "A press that has a target is not blocked.");
            return new ResolvedPointerTargets(RawTarget, PressTarget, ClickTarget, Target, blockedTarget, FailureResponse);
        }

        public static ResolvedPointerTargets Failure(
            SimulateMouseUiResponse? failureResponse)
        {
            Debug.Assert(failureResponse != null, "Failure response must exist when target resolution fails.");
            return new ResolvedPointerTargets(null, null, null, null, null, failureResponse);
        }
    }
}
