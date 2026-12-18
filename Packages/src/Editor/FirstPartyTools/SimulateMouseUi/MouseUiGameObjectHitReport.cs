#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds the hit report for a GameObject target reached through the EventSystem.
    /// </summary>
    internal static class MouseUiGameObjectHitReport
    {
        // Decided by whether the handler sits under a Canvas rather than by raycaster type, because a bypass
        // press has no raycaster and both paths must report alike.
        internal static MouseUiHitReport Create(GameObject? target)
        {
            if (target == null)
            {
                return MouseUiHitReport.None;
            }

            string uiSystem = target.GetComponentInParent<Canvas>() != null
                ? MouseUiHitSystem.UGUI
                : MouseUiHitSystem.NonUi;
            return new MouseUiHitReport(target.name, GameObjectPathUtility.GetFullPath(target), uiSystem);
        }

        // Names the element that takes the drag or drop when one in the hierarchy does, because that is where a
        // drag from this point goes; otherwise the element under the pointer itself. Drags are found by
        // IDragHandler alone, as --action Drag and the EventSystem find them, so the advice always works.
        internal static MouseUiHitReport CreateForUnpressedTarget(GameObject rawTarget)
        {
            Debug.Assert(rawTarget != null, "rawTarget must not be null");
            GameObject? dragTarget = ExecuteEvents.GetEventHandler<IDragHandler>(rawTarget);
            if (dragTarget != null)
            {
                return MouseUiHitReport.ForUnpressedTarget(dragTarget.name, MouseUiUnpressedTargetInput.Drag);
            }

            GameObject? dropTarget = ExecuteEvents.GetEventHandler<IDropHandler>(rawTarget);
            if (dropTarget != null)
            {
                return MouseUiHitReport.ForUnpressedTarget(dropTarget.name, MouseUiUnpressedTargetInput.Drop);
            }

            return MouseUiHitReport.ForUnpressedTarget(rawTarget!.name, MouseUiUnpressedTargetInput.Nothing);
        }
    }
}
