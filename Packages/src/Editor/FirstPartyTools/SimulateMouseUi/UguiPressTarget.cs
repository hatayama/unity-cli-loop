#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Delivers a click or long press to uGUI or physics targets through the EventSystem's handlers. With no
    /// resolved target it reports no hit and sends nothing.
    /// </summary>
    internal sealed class UguiPressTarget : IMouseUiPressTarget
    {
        private readonly ResolvedPointerTargets _resolvedTargets;
        private readonly PointerEventData? _pointerData;
        private readonly bool _shouldReleasePointer;

        internal UguiPressTarget(ResolvedPointerTargets resolvedTargets, PointerEventData? pointerData)
        {
            _resolvedTargets = resolvedTargets;
            _pointerData = pointerData;

            // Captured as plain values: Release can run from cleanup after a timeout, where checking the
            // UnityEngine.Object targets for null is not safe.
            bool shouldReleasePointer = resolvedTargets.RawTarget != null && resolvedTargets.Target != null;
            _shouldReleasePointer = shouldReleasePointer;
            Report = resolvedTargets.Target == null && resolvedTargets.RawTarget != null
                ? MouseUiGameObjectHitReport.CreateForUnpressedTarget(resolvedTargets.RawTarget, resolvedTargets.BlockedTarget)
                : MouseUiGameObjectHitReport.Create(resolvedTargets.Target);
        }

        public MouseUiHitReport Report { get; private set; }

        public void Click()
        {
            if (_resolvedTargets.RawTarget == null)
            {
                return;
            }

            // Read right before each event rather than when the target was resolved: frames pass in between, and the
            // pointer-down itself can switch the control off before the click.
            string? notInteractableReason = null;
            if (_resolvedTargets.PressTarget != null)
            {
                if (_resolvedTargets.PressTarget != _resolvedTargets.ClickTarget)
                {
                    notInteractableReason = UguiInteractability.DescribeNotInteractable(_resolvedTargets.PressTarget);
                }

                ExecuteEvents.ExecuteHierarchy(
                    _resolvedTargets.RawTarget,
                    _pointerData,
                    ExecuteEvents.pointerDownHandler);
            }

            if (_resolvedTargets.Target != null)
            {
                ExecuteEvents.Execute(
                    _resolvedTargets.Target,
                    _pointerData,
                    ExecuteEvents.pointerUpHandler);
            }

            if (_resolvedTargets.ClickTarget != null)
            {
                notInteractableReason =
                    UguiInteractability.DescribeNotInteractable(_resolvedTargets.ClickTarget) ?? notInteractableReason;
                ExecuteEvents.Execute(
                    _resolvedTargets.ClickTarget,
                    _pointerData,
                    ExecuteEvents.pointerClickHandler);
            }

            // With no hit, the report already carries the reason found when the target was resolved.
            if (Report.HasHit)
            {
                Report = Report.WithNotInteractableReason(notInteractableReason);
            }
        }

        public void PressDown()
        {
            if (_resolvedTargets.RawTarget == null || _resolvedTargets.Target == null)
            {
                return;
            }

            if (_resolvedTargets.PressTarget != null)
            {
                Report = Report.WithNotInteractableReason(
                    UguiInteractability.DescribeNotInteractable(_resolvedTargets.PressTarget));
            }

            ExecuteEvents.ExecuteHierarchy(
                _resolvedTargets.RawTarget,
                _pointerData,
                ExecuteEvents.pointerDownHandler);
        }

        public void Release()
        {
            if (!_shouldReleasePointer)
            {
                return;
            }

            ExecuteEvents.Execute(_resolvedTargets.Target!, _pointerData, ExecuteEvents.pointerUpHandler);
        }
    }
}
