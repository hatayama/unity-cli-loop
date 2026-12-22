#nullable enable
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    // Shared UI raycast logic used by SimulateMouseUiTool and InputReplayer.
    /// <summary>
    /// Provides helper operations for UI Raycast behavior.
    /// </summary>
    internal static class UiRaycastHelper
    {
        // Results from uGUI's bridge to UI Toolkit panels are recognised by type name because the type is
        // compiled only when the UI Toolkit package is present. They are skipped where a caller resolves UI
        // Toolkit itself: the bridge flips Y with Screen.height, which outside the player loop is the size of
        // the last Editor view drawn, so its hits land at the wrong place on the panel.
        internal const string PanelRaycasterTypeFullName = "UnityEngine.UIElements.PanelRaycaster";

        public static RaycastResult? RaycastUI(Vector2 screenPosition, EventSystem eventSystem)
        {
            RaycastContext context = new(eventSystem);
            return context.Raycast(screenPosition);
        }

        internal static RaycastResult? RaycastUISkippingUIToolkitPanels(Vector2 screenPosition, EventSystem eventSystem)
        {
            RaycastContext context = new(eventSystem);
            return context.RaycastSkippingUIToolkitPanels(screenPosition);
        }

        // Every hit at the point, front to back. The first is the hit RaycastUISkippingUIToolkitPanels returns; the
        // rest say what lies behind it.
        internal static List<RaycastResult> RaycastUIStackSkippingUIToolkitPanels(Vector2 screenPosition, EventSystem eventSystem)
        {
            RaycastContext context = new(eventSystem);
            return context.RaycastStackSkippingUIToolkitPanels(screenPosition);
        }

        // Picks the EventSystem's first hit, unless the Canvas-space hit should win over it; with no
        // EventSystem hit, the Canvas-space hit.
        internal static RaycastResult? ChooseHit(List<RaycastResult> eventSystemResults, RaycastResult? canvasSpaceHit)
        {
            if (eventSystemResults.Count > 0)
            {
                RaycastResult firstHit = eventSystemResults[0];

                if (canvasSpaceHit != null && ShouldPreferCanvasSpaceHit(canvasSpaceHit.Value, firstHit))
                {
                    return canvasSpaceHit;
                }

                return firstHit;
            }

            // EventSystem clips at Screen.width/height, which can be smaller than the
            // Canvas layout space (Game view target resolution). Fall back to manual hit testing.
            return canvasSpaceHit;
        }

        internal static RaycastResult? ChooseHitSkippingUIToolkitPanels(
            List<RaycastResult> eventSystemResults,
            RaycastResult? canvasSpaceHit)
        {
            return ChooseHit(WithoutUIToolkitPanels(eventSystemResults), canvasSpaceHit);
        }

        // Expects the Canvas-space hits front to back. Puts them first under the same condition as ChooseHit, so
        // that both agree on the front hit.
        internal static List<RaycastResult> StackHitsSkippingUIToolkitPanels(
            List<RaycastResult> eventSystemResults,
            List<RaycastResult> canvasSpaceHits)
        {
            List<RaycastResult> withoutPanels = WithoutUIToolkitPanels(eventSystemResults);
            if (canvasSpaceHits.Count == 0)
            {
                return withoutPanels;
            }

            bool canvasSpaceFirst = withoutPanels.Count == 0 || ShouldPreferCanvasSpaceHit(canvasSpaceHits[0], withoutPanels[0]);
            return canvasSpaceFirst ? canvasSpaceHits.Concat(withoutPanels).ToList() : withoutPanels;
        }

        private static List<RaycastResult> WithoutUIToolkitPanels(List<RaycastResult> eventSystemResults)
        {
            return eventSystemResults.FindAll(result => !IsPanelRaycasterHit(result));
        }

        private static bool IsPanelRaycasterHit(RaycastResult result)
        {
            return result.module != null && result.module.GetType().FullName == PanelRaycasterTypeFullName;
        }

        private static List<CanvasRaycastSource> CollectCanvasRaycastSources()
        {
#if UNITY_6000_4_OR_NEWER
            Canvas[] canvases = Object.FindObjectsByType<Canvas>();
#else
            Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
#endif
            List<CanvasRaycastSource> canvasRaycastSources = new List<CanvasRaycastSource>();

            foreach (Canvas canvas in canvases)
            {
                if (!canvas.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                {
                    continue;
                }

                GraphicRaycaster? raycaster = canvas.GetComponent<GraphicRaycaster>();
                if (raycaster == null || !raycaster.enabled)
                {
                    continue;
                }

                Graphic[] graphics = canvas.GetComponentsInChildren<Graphic>();
                canvasRaycastSources.Add(new CanvasRaycastSource(canvas, raycaster, graphics));
            }

            return canvasRaycastSources;
        }

        private static RaycastResult? RaycastCanvasSpaceFromSources(
            Vector2 canvasPosition,
            List<CanvasRaycastSource> canvasRaycastSources)
        {
            RaycastResult? bestHit = null;

            foreach (RaycastResult candidate in EnumerateCanvasSpaceHits(canvasPosition, canvasRaycastSources))
            {
                if (bestHit == null || CompareRaycastPriority(candidate, bestHit.Value) > 0)
                {
                    bestHit = candidate;
                }
            }

            return bestHit;
        }

        // Yields every graphic hit at the point, in no particular order.
        private static IEnumerable<RaycastResult> EnumerateCanvasSpaceHits(
            Vector2 canvasPosition,
            List<CanvasRaycastSource> canvasRaycastSources)
        {
            foreach (CanvasRaycastSource source in canvasRaycastSources)
            {
                foreach (Graphic graphic in source.Graphics)
                {
                    if (!IsRaycastCandidate(graphic, source.Canvas, source.Raycaster, canvasPosition))
                    {
                        continue;
                    }

                    yield return new RaycastResult
                    {
                        gameObject = graphic.gameObject,
                        module = source.Raycaster,
                        screenPosition = canvasPosition,
                        sortingLayer = source.Canvas.sortingLayerID,
                        sortingOrder = source.Canvas.sortingOrder,
                        depth = graphic.depth
                    };
                }
            }
        }

        // Reuses EventSystem and Canvas-space raycast buffers for callers that test
        // many positions in one frame, such as screenshot raycast-grid annotation collection.
        // Keep this scoped to one frame because it snapshots Canvas and Graphic state.
        internal sealed class RaycastContext
        {
            private readonly EventSystem _eventSystem;
            private readonly PointerEventData _pointerData;
            private readonly List<RaycastResult> _eventSystemResults = new();
            private readonly List<CanvasRaycastSource> _canvasRaycastSources;

            internal RaycastContext(EventSystem eventSystem)
            {
                Debug.Assert(eventSystem != null, "EventSystem is required for UI raycasting.");
                _eventSystem = eventSystem!;
                _pointerData = new PointerEventData(eventSystem!);
                _canvasRaycastSources = CollectCanvasRaycastSources();
            }

            public RaycastResult? Raycast(Vector2 screenPosition)
            {
                RaycastResult? canvasSpaceHit = RaycastBothWays(screenPosition);
                return ChooseHit(_eventSystemResults, canvasSpaceHit);
            }

            internal RaycastResult? RaycastSkippingUIToolkitPanels(Vector2 screenPosition)
            {
                RaycastResult? canvasSpaceHit = RaycastBothWays(screenPosition);
                return ChooseHitSkippingUIToolkitPanels(_eventSystemResults, canvasSpaceHit);
            }

            internal List<RaycastResult> RaycastStackSkippingUIToolkitPanels(Vector2 screenPosition)
            {
                RaycastEventSystem(screenPosition);

                // The sort is stable, so of equal hits the first stays in front, as RaycastCanvasSpaceFromSources
                // picks it.
                List<RaycastResult> canvasSpaceHits = EnumerateCanvasSpaceHits(screenPosition, _canvasRaycastSources)
                    .OrderByDescending(hit => hit, Comparer<RaycastResult>.Create(CompareRaycastPriority))
                    .ToList();
                return StackHitsSkippingUIToolkitPanels(_eventSystemResults, canvasSpaceHits);
            }

            // Fills the EventSystem results and returns the Canvas-space hit for the same point.
            private RaycastResult? RaycastBothWays(Vector2 screenPosition)
            {
                RaycastEventSystem(screenPosition);
                return RaycastCanvasSpaceFromSources(screenPosition, _canvasRaycastSources);
            }

            private void RaycastEventSystem(Vector2 screenPosition)
            {
                _eventSystemResults.Clear();
                _pointerData.position = screenPosition;
                _eventSystem.RaycastAll(_pointerData, _eventSystemResults);
            }
        }

        private readonly struct CanvasRaycastSource
        {
            public Canvas Canvas { get; }
            public GraphicRaycaster Raycaster { get; }
            public Graphic[] Graphics { get; }

            public CanvasRaycastSource(Canvas canvas, GraphicRaycaster raycaster, Graphic[] graphics)
            {
                Canvas = canvas;
                Raycaster = raycaster;
                Graphics = graphics;
            }
        }

        // Respects CanvasGroup.blocksRaycasts, Mask, RectMask2D, and custom ICanvasRaycastFilter
        private static bool IsRaycastCandidate(Graphic graphic, Canvas canvas, GraphicRaycaster raycaster, Vector2 canvasPosition)
        {
            if (!graphic.gameObject.activeInHierarchy || !graphic.enabled)
            {
                return false;
            }

            // Why: GraphicRaycaster reads GraphicRegistry per Canvas; child Canvas graphics belong to their own raycaster.
            if (graphic.canvas != canvas)
            {
                return false;
            }

            if (!graphic.raycastTarget || graphic.depth == -1 || graphic.canvasRenderer.cull)
            {
                return false;
            }

            if (!RectTransformUtility.RectangleContainsScreenPoint(
                    graphic.rectTransform, canvasPosition, null, graphic.raycastPadding))
            {
                return false;
            }

            // Why: Canvas-space fallback bypasses GraphicRaycaster.Raycast, so mirror its default reversed-graphic filter.
            if (raycaster.ignoreReversedGraphics && !IsFacingForward(graphic))
            {
                return false;
            }

            return graphic.Raycast(canvasPosition, null);
        }

        private static bool IsFacingForward(Graphic graphic)
        {
            Transform transform = graphic.transform;
            Vector3 direction = transform.rotation * Vector3.forward;
            return Vector3.Dot(Vector3.forward, direction) > 0f;
        }

        private static bool ShouldPreferCanvasSpaceHit(RaycastResult canvasSpaceHit, RaycastResult eventSystemHit)
        {
            if (!IsGraphicRaycast(canvasSpaceHit))
            {
                return false;
            }

            if (!IsGraphicRaycast(eventSystemHit))
            {
                return true;
            }

            // Why: for normal in-screen UI hits, EventSystem ordering is authoritative; fallback is only for Screen-bounds clipping.
            if (IsInsideScreenBounds(canvasSpaceHit.screenPosition))
            {
                return false;
            }

            return CompareRaycastPriority(canvasSpaceHit, eventSystemHit) > 0;
        }

        private static bool IsGraphicRaycast(RaycastResult raycastResult)
        {
            return raycastResult.module is GraphicRaycaster;
        }

        private static bool IsInsideScreenBounds(Vector2 screenPosition)
        {
            return screenPosition.x >= 0f &&
                   screenPosition.x <= Screen.width &&
                   screenPosition.y >= 0f &&
                   screenPosition.y <= Screen.height;
        }

        private static int CompareRaycastPriority(RaycastResult left, RaycastResult right)
        {
            int sortOrderPriority = Compare(GetSortOrderPriority(left), GetSortOrderPriority(right));
            if (sortOrderPriority != 0)
            {
                return sortOrderPriority;
            }

            int renderOrderPriority = Compare(GetRenderOrderPriority(left), GetRenderOrderPriority(right));
            if (renderOrderPriority != 0)
            {
                return renderOrderPriority;
            }

            int sortingLayer = Compare(GetSortingLayerValue(left), GetSortingLayerValue(right));
            if (sortingLayer != 0)
            {
                return sortingLayer;
            }

            int sortingOrder = Compare(left.sortingOrder, right.sortingOrder);
            if (sortingOrder != 0)
            {
                return sortingOrder;
            }

            return Compare(left.depth, right.depth);
        }

        private static int GetSortOrderPriority(RaycastResult result)
        {
            return result.module != null ? result.module.sortOrderPriority : 0;
        }

        private static int GetRenderOrderPriority(RaycastResult result)
        {
            return result.module != null ? result.module.renderOrderPriority : 0;
        }

        private static int GetSortingLayerValue(RaycastResult result)
        {
            return SortingLayer.GetLayerValueFromID(result.sortingLayer);
        }

        private static int Compare(int left, int right)
        {
            if (left > right)
            {
                return 1;
            }

            if (left < right)
            {
                return -1;
            }

            return 0;
        }
    }
}
