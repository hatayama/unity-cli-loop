#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Explains why a uGUI control ignores presses that reach it.
    /// </summary>
    internal static class UguiInteractability
    {
        /// <summary>
        /// Names the control on a GameObject and every cause that keeps it from reacting, as a sentence without a
        /// full stop. Null when the control is interactable or the GameObject has none.
        /// </summary>
        internal static string? DescribeNotInteractable(GameObject target)
        {
            Debug.Assert(target != null, "target must not be null");
            Selectable control = target!.GetComponent<Selectable>();
            if (control == null || (control.enabled && control.IsInteractable()))
            {
                return null;
            }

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
            if (causes.Count == 0)
            {
                // IsInteractable is virtual, so a subclass can refuse for reasons of its own.
                causes.Add($"{typeName}.IsInteractable() returns false");
            }

            return $"'{GameObjectPathUtility.GetFullPath(target)}' is not interactable: {string.Join(" and ", causes)}";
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
