#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Entry point for the UI Toolkit controls shown over the Game View on screen-space panels. Every point and
    /// rectangle is in Game View pixels with the origin at the top left, the space screenshot annotations and
    /// simulated pointer input use.
    /// </summary>
    public static class UIToolkitScreenElements
    {
        /// <summary>
        /// Returns the enabled, visible controls that pointer input can reach, each with a point where it does.
        /// Controls inside another control (the buttons of a scrollbar, for example) are not listed separately.
        /// </summary>
        /// <param name="probePointsForTopLeftBounds">
        /// Gives the candidate points to try for a control's bounds, in the order to try them. The first point
        /// that is not covered by a panel in front, by another element, or by other UI in front becomes the
        /// reachable point.
        /// </param>
        /// <param name="isTakenInFrontOfPanel">
        /// Tells whether UI outside UI Toolkit, such as uGUI, takes a click at a point before a panel with the given
        /// sorting order.
        /// </param>
        public static IReadOnlyList<UIToolkitScreenControl> CollectControls(
            Func<Rect, IReadOnlyList<Vector2>> probePointsForTopLeftBounds,
            Func<Vector2, float, bool> isTakenInFrontOfPanel)
        {
            if (probePointsForTopLeftBounds == null)
            {
                throw new ArgumentNullException(nameof(probePointsForTopLeftBounds));
            }

            if (isTakenInFrontOfPanel == null)
            {
                throw new ArgumentNullException(nameof(isTakenInFrontOfPanel));
            }

            List<UIToolkitScreenPanels.PanelEntry> panels = UIToolkitScreenPanels.Gather();
            UIToolkitScreenPanels.SettleLayouts(panels);
            return UIToolkitControlCollector.Collect(panels, probePointsForTopLeftBounds, isTakenInFrontOfPanel);
        }

        /// <summary>
        /// Returns the control that pointer input at a Game View point reaches, or null when no panel takes
        /// input there. Panels are tried front to back, as Unity routes input. The control reported is the
        /// outermost control around the element under the point, the one screenshot annotations list.
        /// </summary>
        public static UIToolkitPointerTarget? FindPointerTarget(Vector2 gameViewTopLeft)
        {
            List<UIToolkitScreenPanels.PanelEntry> panels = UIToolkitScreenPanels.Gather();
            UIToolkitScreenPanels.SettleLayouts(panels);
            return UIToolkitPointerTargetFinder.Find(panels, gameViewTopLeft);
        }
    }
}
