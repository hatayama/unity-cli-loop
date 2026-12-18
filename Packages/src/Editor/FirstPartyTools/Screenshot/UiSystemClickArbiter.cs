#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tells whether a click at a point goes to uGUI or to a UI Toolkit panel, decided the way simulate-mouse-ui
    /// decides it, so that the click point an annotation lists for an element of one UI system is not taken by the
    /// other.
    /// </summary>
    internal sealed class UiSystemClickArbiter
    {
        private readonly UiRaycastHelper.RaycastContext? _raycastContext;
        private readonly float _gameViewHeight;

        // raycastContext is null when the scene has no EventSystem, where uGUI takes no clicks. The height of
        // gameViewSize converts between the bottom-left screen pixels uGUI raycasts take and the top-left Game View
        // pixels panels take, with the same height simulate-mouse-ui converts its input with.
        internal UiSystemClickArbiter(UiRaycastHelper.RaycastContext? raycastContext, Vector2 gameViewSize)
        {
            Debug.Assert(gameViewSize.x > 0f && gameViewSize.y > 0f, "gameViewSize must be positive");
            _raycastContext = raycastContext;
            _gameViewHeight = gameViewSize.y;
            GameViewSize = gameViewSize;
        }

        /// <summary>
        /// The Game View size the click points are decided for, in input pixels.
        /// </summary>
        internal Vector2 GameViewSize { get; }

        /// <summary>
        /// True when a click at a bottom-left screen point reaches the uGUI element or one of its children, and no
        /// UI Toolkit panel takes it first. Without an EventSystem no raycast runs, so the element counts as reached
        /// wherever no panel takes the click, as it was listed before panels were checked.
        /// </summary>
        internal bool UguiReaches(GameObject element, Vector2 screenPoint)
        {
            RaycastResult? hit = null;
            if (_raycastContext != null)
            {
                hit = _raycastContext.RaycastSkippingUIToolkitPanels(screenPoint);
                if (hit == null || !IsOnElement(element, hit.Value))
                {
                    return false;
                }
            }

            UIToolkitPointerTarget? toolkit = UIToolkitScreenElements.FindPointerTarget(
                new Vector2(screenPoint.x, _gameViewHeight - screenPoint.y));
            if (toolkit == null)
            {
                return true;
            }

            // Without an EventSystem simulate-mouse-ui sends every click a panel picks to UI Toolkit.
            return hit != null && MouseUiHitPriority.IsUguiInFront(hit.Value.module.sortOrderPriority, toolkit.SortingOrder);
        }

        /// <summary>
        /// True when uGUI takes a click at a top-left Game View point before a panel with the given sorting order.
        /// Any uGUI raycast hit counts, with or without a handler, because real input stops at it.
        /// </summary>
        internal bool UguiTakesBeforePanel(Vector2 topLeftPoint, float panelSortingOrder)
        {
            if (_raycastContext == null)
            {
                return false;
            }

            RaycastResult? hit = _raycastContext.RaycastSkippingUIToolkitPanels(
                new Vector2(topLeftPoint.x, _gameViewHeight - topLeftPoint.y));
            return hit != null && MouseUiHitPriority.IsUguiInFront(hit.Value.module.sortOrderPriority, panelSortingOrder);
        }

        private static bool IsOnElement(GameObject element, RaycastResult hit)
        {
            Transform hitTransform = hit.gameObject.transform;
            return hitTransform == element.transform || hitTransform.IsChildOf(element.transform);
        }
    }
}
