#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Explains why a uGUI control ignores presses that reach it. Every explanation is a sentence without a full
    /// stop, and null when there is nothing to explain.
    /// </summary>
    internal static class UguiInteractability
    {
        /// <summary>
        /// Names the control on a GameObject and every cause that keeps it from reacting. Null when none of the
        /// known causes applies or the GameObject has no control.
        /// </summary>
        internal static string? DescribeNotInteractable(GameObject target)
        {
            Debug.Assert(target != null, "target must not be null");
            Selectable control = target!.GetComponent<Selectable>();
            if (control == null)
            {
                return null;
            }

            // Why not ask control.IsInteractable(): a game can override it, and an exception from there, outside
            // uGUI's own dispatch, would keep the press from being sent at all.
            string typeName = control.GetType().Name;
            List<string> causes = new List<string>();
            if (!control.enabled)
            {
                causes.Add($"{typeName}.enabled is false");
            }

            if (!control.interactable)
            {
                causes.Add($"{typeName}.interactable is false");
            }

            causes.AddRange(DescribeNonInteractableGroups(control.transform));
            return causes.Count == 0
                ? null
                : $"{typeName} on '{GameObjectPathUtility.GetFullPath(target)}' is not interactable: {string.Join(" and ", causes)}";
        }

        /// <summary>
        /// Explains a press that has not been sent.
        /// </summary>
        internal static string? DescribePress(UguiPressHandlers handlers)
        {
            string? downReason = handlers.Down != null && handlers.Down != handlers.Click
                ? DescribeNotInteractable(handlers.Down)
                : null;
            return handlers.Click != null ? DescribeClick(handlers.Click, downReason) : downReason;
        }

        /// <summary>
        /// Explains a click, given what was found about a separate control that took the pointer-down. When only
        /// that control is off, also says where the click goes, because the object there can still react.
        /// </summary>
        internal static string? DescribeClick(GameObject clickTarget, string? separateDownReason)
        {
            string? clickReason = DescribeNotInteractable(clickTarget);
            if (clickReason != null || separateDownReason == null)
            {
                return clickReason;
            }

            return $"{separateDownReason}; the click goes to '{GameObjectPathUtility.GetFullPath(clickTarget)}'";
        }

        // Follows the rule Selectable applies to the groups above it, which uGUI keeps private, but goes on after
        // the first group that is off so that turning one on does not only reveal the next.
        private static List<string> DescribeNonInteractableGroups(Transform control)
        {
            List<string> causes = new List<string>();
            for (Transform? current = control; current != null; current = current.parent)
            {
                CanvasGroup group = current.GetComponent<CanvasGroup>();
                if (group == null)
                {
                    continue;
                }

                if (group.enabled && !group.interactable)
                {
                    causes.Add($"CanvasGroup.interactable is false on '{GameObjectPathUtility.GetFullPath(current.gameObject)}'");
                }

                if (group.ignoreParentGroups)
                {
                    break;
                }
            }

            return causes;
        }
    }
}
