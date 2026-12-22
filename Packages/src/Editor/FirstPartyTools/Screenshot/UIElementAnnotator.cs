#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    // Creates a temporary Screen Space Overlay Canvas that draws bounding boxes and labels
    // over interactive UI elements. The overlay is captured by PlayModeView.m_TargetTexture
    // (OnGUI-based overlays are NOT included in the RT).
    /// <summary>
    /// Provides UI Element Annotator behavior for Unity Loop Harness.
    /// </summary>
    public static class UIElementAnnotator
    {
        private const int OVERLAY_SORT_ORDER = 32767;
        private const float PROBE_QUARTER = 0.25f;
        private const float PROBE_THREE_QUARTERS = 0.75f;
        private const float PROBE_HALF = 0.5f;
        private const float PROBE_EIGHTH = 0.125f;
        private const float PROBE_SEVEN_EIGHTHS = 0.875f;

        public static List<UIElementInfo> CollectInteractiveElements()
        {
            List<UIElementInfo> elements = new();
            HashSet<GameObject> processedObjects = new();
            Vector2 gameViewSize = GameViewCoordinateUtility.GetMainGameViewSize();
            UiSystemClickArbiter clickArbiter = CreateClickArbiterForCurrentEventSystem(gameViewSize);

            CollectSelectables(elements, processedObjects, clickArbiter);
            CollectEventHandlers(elements, processedObjects, clickArbiter);
            UIToolkitElementCollector.Collect(elements, gameViewSize, clickArbiter);

            return elements;
        }

        // Sorts by z-order (frontmost = A) so the AI can reason about occlusion from label order alone
        public static void AssignLabels(List<UIElementInfo> elements)
        {
            elements.Sort((a, b) =>
            {
                int sortOrderCompare = b.SortingOrder.CompareTo(a.SortingOrder);
                if (sortOrderCompare != 0) return sortOrderCompare;

                return b.SiblingIndex.CompareTo(a.SiblingIndex);
            });

            for (int i = 0; i < elements.Count; i++)
            {
                elements[i].Label = GenerateLabel(i);
            }
        }

        private static string GenerateLabel(int index)
        {
            string label = "";
            int remaining = index;
            do
            {
                label = (char)('A' + remaining % 26) + label;
                remaining = remaining / 26 - 1;
            } while (remaining >= 0);

            return label;
        }

        public static void ConvertToSimCoordinates(List<UIElementInfo> elements, int screenHeight)
        {
            foreach (UIElementInfo element in elements)
            {
                element.SimY = screenHeight - element.SimY;
                float originalMinY = element.BoundsMinY;
                element.BoundsMinY = screenHeight - element.BoundsMaxY;
                element.BoundsMaxY = screenHeight - originalMinY;
            }
        }

        public static GameObject CreateAnnotationOverlay(List<UIElementInfo> elements, float outputResolutionScale)
        {
            AnnotationBorderMetrics borderMetrics = CalculateAnnotationBorderMetrics(outputResolutionScale);
            GameObject root = new("__UIAnnotation__");
            root.hideFlags = HideFlags.HideAndDontSave;

            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = OVERLAY_SORT_ORDER;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            UIElementAnnotationRenderer.RenderAnnotations(root.transform, elements, font, borderMetrics);

            return root;
        }

        public static void DestroyAnnotationOverlay(GameObject overlay)
        {
            if (overlay != null)
            {
                Object.DestroyImmediate(overlay);
            }
        }

        private static void CollectSelectables(
            List<UIElementInfo> elements,
            HashSet<GameObject> processedObjects,
            UiSystemClickArbiter clickArbiter)
        {
            Selectable[] selectables = Selectable.allSelectablesArray;
            foreach (Selectable selectable in selectables)
            {
                if (!selectable.IsInteractable() || !selectable.isActiveAndEnabled)
                {
                    continue;
                }

                processedObjects.Add(selectable.gameObject);

                string type = ClassifySelectable(selectable);
                AddElementInfo(elements, selectable.gameObject, selectable.name, type, clickArbiter);
            }
        }

        // Collects non-Selectable MonoBehaviours that implement pointer/drag event interfaces.
        // Priority: IDragHandler > IDropHandler > IPointerClickHandler > IPointerDownHandler
        private static void CollectEventHandlers(
            List<UIElementInfo> elements,
            HashSet<GameObject> processedObjects,
            UiSystemClickArbiter clickArbiter)
        {
#if UNITY_6000_4_OR_NEWER
            MonoBehaviour[] allBehaviours = Object.FindObjectsByType<MonoBehaviour>();
#else
            MonoBehaviour[] allBehaviours = Object.FindObjectsOfType<MonoBehaviour>();
#endif
            foreach (MonoBehaviour behaviour in allBehaviours)
            {
                if (!behaviour.isActiveAndEnabled)
                {
                    continue;
                }

                if (processedObjects.Contains(behaviour.gameObject))
                {
                    continue;
                }

                // Every Selectable implements IPointerDownHandler, so one that CollectSelectables left out for not
                // being interactable would otherwise come back here as a clickable element that ignores clicks.
                if (behaviour is Selectable)
                {
                    continue;
                }

                string? type = ClassifyEventHandler(behaviour);
                if (type == null)
                {
                    continue;
                }

                processedObjects.Add(behaviour.gameObject);
                AddElementInfo(elements, behaviour.gameObject, behaviour.name, type, clickArbiter);
            }
        }

        private static string? ClassifyEventHandler(MonoBehaviour behaviour)
        {
            if (behaviour is IDragHandler) return "Draggable";
            if (behaviour is IDropHandler) return "DropTarget";
            if (behaviour is IPointerClickHandler) return "Button";
            if (behaviour is IPointerDownHandler) return "Button";
            return null;
        }

        private static string ClassifySelectable(Selectable selectable)
        {
            if (selectable is Button) return "Button";
            if (selectable is Toggle) return "Toggle";
            if (selectable is Slider) return "Slider";
            if (selectable is Dropdown) return "Dropdown";
            if (selectable is InputField) return "InputField";
            if (selectable is Scrollbar) return "Scrollbar";
            if (selectable is IDragHandler) return "Draggable";
            if (selectable is IDropHandler) return "DropTarget";
            return "Selectable";
        }

        // Reusable buffers to avoid per-element allocations in AddElementInfo → GetScreenCorners
        private static readonly Vector3[] SharedWorldCorners = new Vector3[4];
        private static readonly Vector2[] SharedScreenCorners = new Vector2[4];

        private static void AddElementInfo(
            List<UIElementInfo> elements,
            GameObject go,
            string name,
            string type,
            UiSystemClickArbiter clickArbiter)
        {
            RectTransform rectTransform = go.GetComponent<RectTransform>();
            if (rectTransform == null)
            {
                return;
            }

            Canvas canvas = go.GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                return;
            }

            // EventSystem.RaycastAll only hits elements under a Canvas with an enabled GraphicRaycaster
            if (!HasActiveGraphicRaycaster(canvas))
            {
                return;
            }

            if (!GetScreenCorners(rectTransform, canvas))
            {
                return;
            }

            float minX = Mathf.Min(SharedScreenCorners[0].x, SharedScreenCorners[1].x, SharedScreenCorners[2].x, SharedScreenCorners[3].x);
            float maxX = Mathf.Max(SharedScreenCorners[0].x, SharedScreenCorners[1].x, SharedScreenCorners[2].x, SharedScreenCorners[3].x);
            float minY = Mathf.Min(SharedScreenCorners[0].y, SharedScreenCorners[1].y, SharedScreenCorners[2].y, SharedScreenCorners[3].y);
            float maxY = Mathf.Max(SharedScreenCorners[0].y, SharedScreenCorners[1].y, SharedScreenCorners[2].y, SharedScreenCorners[3].y);

            (bool reachable, Vector2 reachablePoint) = TryFindReachablePoint(go, minX, minY, maxX, maxY, clickArbiter);
            if (!reachable)
            {
                return;
            }

            elements.Add(new UIElementInfo
            {
                Name = name,
                Path = GameObjectPathUtility.GetFullPath(go),
                Type = type,
                Interaction = GetInteractionForType(type),
                UiSystem = AnnotatedUiSystem.UGUI,
                SimX = reachablePoint.x,
                SimY = reachablePoint.y,
                BoundsMinX = minX,
                BoundsMinY = minY,
                BoundsMaxX = maxX,
                BoundsMaxY = maxY,
                SortingOrder = canvas.sortingOrder,
                SiblingIndex = go.transform.GetSiblingIndex()
            });
        }

        private static bool HasActiveGraphicRaycaster(Canvas canvas)
        {
            GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
            return canvas.isActiveAndEnabled && raycaster != null && raycaster.isActiveAndEnabled;
        }

        // Decides with simulate-mouse-ui's own rules, including UI Toolkit panels in front, so a click at the listed
        // point reaches the element.
        // why: a center-only check drops visible clickable elements whose center is covered by another raycast blocker
        private static (bool reachable, Vector2 point) TryFindReachablePoint(
            GameObject go,
            float minX,
            float minY,
            float maxX,
            float maxY,
            UiSystemClickArbiter clickArbiter)
        {
            Vector2 center = new((minX + maxX) / 2f, (minY + maxY) / 2f);
            Vector2[] probePoints = GenerateReachabilityProbePoints(minX, minY, maxX, maxY, clickArbiter.GameViewSize);
            for (int i = 0; i < probePoints.Length; i++)
            {
                Vector2 probePoint = probePoints[i];
                if (clickArbiter.UguiReaches(go, probePoint))
                {
                    return (true, probePoint);
                }
            }

            return (false, center);
        }

        // Reuses one raycast context while collecting annotations because a screenshot can
        // test many UI elements in one frame.
        private static UiSystemClickArbiter CreateClickArbiterForCurrentEventSystem(Vector2 gameViewSize)
        {
            EventSystem eventSystem = EventSystem.current;
            UiRaycastHelper.RaycastContext? raycastContext =
                eventSystem == null ? null : new UiRaycastHelper.RaycastContext(eventSystem);
            return new UiSystemClickArbiter(raycastContext, gameViewSize);
        }

        // Writes 4 corners into SharedScreenCorners in screen pixel coordinates (bottom-left origin).
        // For ScreenSpaceOverlay: world corners == screen pixels.
        // For Camera/WorldSpace: projects through the canvas camera.
        // Returns false when the canvas camera is unavailable for non-overlay canvases.
        private static bool GetScreenCorners(RectTransform rectTransform, Canvas canvas)
        {
            rectTransform.GetWorldCorners(SharedWorldCorners);

            if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                for (int i = 0; i < 4; i++)
                {
                    SharedScreenCorners[i] = new Vector2(SharedWorldCorners[i].x, SharedWorldCorners[i].y);
                }
            }
            else
            {
                // Prefer the rendering canvas's camera; fall back to root canvas, then Camera.main
                Camera cam = canvas.worldCamera;
                if (cam == null)
                {
                    Canvas rootCanvas = canvas.rootCanvas;
                    if (rootCanvas != canvas)
                    {
                        cam = rootCanvas.worldCamera;
                    }
                }

                if (cam == null)
                {
                    cam = Camera.main;
                }

                if (cam == null)
                {
                    return false;
                }

                for (int i = 0; i < 4; i++)
                {
                    SharedScreenCorners[i] = RectTransformUtility.WorldToScreenPoint(cam, SharedWorldCorners[i]);
                }
            }

            return true;
        }

        // The center, the four interior quarter points, then one point an eighth inside each edge, halfway along it.
        // Callers stop at the first point a click reaches, so an element with a free center costs one probe, and a
        // covered one costs all nine. The edge points exist because a cover can leave free a strip narrower than a
        // quarter of the element, as a list over a button does at some Game View sizes; a finer grid would multiply
        // the cost of every covered element for strips rarer still.
        // Only the part of the bounds inside the Game View is probed, and bounds wholly outside it get no point,
        // because a raycast still hits an element off screen, where no real pointer can click it. Bounds that only
        // touch an edge from outside count as outside: clamped, they shrink to that edge, where the raycast still
        // hits.
        internal static Vector2[] GenerateReachabilityProbePoints(
            float boundsMinX,
            float boundsMinY,
            float boundsMaxX,
            float boundsMaxY,
            Vector2 gameViewSize)
        {
            float minX = Mathf.Max(boundsMinX, 0f);
            float minY = Mathf.Max(boundsMinY, 0f);
            float maxX = Mathf.Min(boundsMaxX, gameViewSize.x);
            float maxY = Mathf.Min(boundsMaxY, gameViewSize.y);
            bool shrankToEdgeX = boundsMaxX > boundsMinX && minX >= maxX;
            bool shrankToEdgeY = boundsMaxY > boundsMinY && minY >= maxY;
            if (minX > maxX || minY > maxY || shrankToEdgeX || shrankToEdgeY)
            {
                return System.Array.Empty<Vector2>();
            }

            float width = maxX - minX;
            float height = maxY - minY;
            Vector2 At(float xFraction, float yFraction)
            {
                return new Vector2(minX + width * xFraction, minY + height * yFraction);
            }

            return new Vector2[]
            {
                new((minX + maxX) / 2f, (minY + maxY) / 2f),
                At(PROBE_QUARTER, PROBE_QUARTER),
                At(PROBE_THREE_QUARTERS, PROBE_QUARTER),
                At(PROBE_QUARTER, PROBE_THREE_QUARTERS),
                At(PROBE_THREE_QUARTERS, PROBE_THREE_QUARTERS),
                At(PROBE_EIGHTH, PROBE_HALF),
                At(PROBE_SEVEN_EIGHTHS, PROBE_HALF),
                At(PROBE_HALF, PROBE_EIGHTH),
                At(PROBE_HALF, PROBE_SEVEN_EIGHTHS)
            };
        }

        internal static Color GetAnnotationColorForElement(UIElementInfo element)
        {
            return UIElementAnnotationStyling.GetAnnotationColorForElement(element);
        }

        internal static Color GetContrastingTextColor(Color backgroundColor)
        {
            return UIElementAnnotationStyling.GetContrastingTextColor(backgroundColor);
        }

        internal static Color GetContrastPartnerColor(Color color)
        {
            return UIElementAnnotationStyling.GetContrastPartnerColor(color);
        }

        internal static AnnotationBorderColors GetAnnotationBorderColors(Color annotationColor)
        {
            return UIElementAnnotationStyling.GetAnnotationBorderColors(annotationColor);
        }

        internal static AnnotationBorderMetrics CalculateAnnotationBorderMetrics(float outputResolutionScale)
        {
            return UIElementAnnotationStyling.CalculateAnnotationBorderMetrics(outputResolutionScale);
        }

        internal static string GetInteractionForType(string type)
        {
            return UIElementAnnotationStyling.GetInteractionForType(type);
        }

        internal static string CreateDisplayLabel(UIElementInfo element)
        {
            return UIElementAnnotationStyling.CreateDisplayLabel(element);
        }

        internal static RaycastOutlineSegment ConvertTopLeftOutlineSegmentToScreenSegment(
            RaycastOutlineSegment segment,
            float screenHeight)
        {
            return UIElementAnnotationRenderer.ConvertTopLeftOutlineSegmentToScreenSegment(segment, screenHeight);
        }

        internal static Rect CalculateOutlineSegmentRect(RaycastOutlineSegment segment, float thickness)
        {
            return UIElementAnnotationRenderer.CalculateOutlineSegmentRect(segment, thickness);
        }

        internal static BorderEdgeRects CalculateBorderEdgeRects(
            float minX, float minY, float maxX, float maxY, float thickness)
        {
            return UIElementAnnotationRenderer.CalculateBorderEdgeRects(minX, minY, maxX, maxY, thickness);
        }

        internal readonly struct BorderEdgeRects
        {
            public readonly Rect Top;
            public readonly Rect Bottom;
            public readonly Rect Left;
            public readonly Rect Right;

            public BorderEdgeRects(Rect top, Rect bottom, Rect left, Rect right)
            {
                Top = top;
                Bottom = bottom;
                Left = left;
                Right = right;
            }
        }

        internal readonly struct AnnotationBorderColors
        {
            public readonly Color Inner;
            public readonly Color Middle;
            public readonly Color Outer;

            public AnnotationBorderColors(Color inner, Color middle, Color outer)
            {
                Inner = inner;
                Middle = middle;
                Outer = outer;
            }
        }

        internal readonly struct AnnotationBorderMetrics
        {
            public readonly float NeutralThickness;
            public readonly float ColorThickness;
            public readonly float ColorOffset;
            public readonly float OuterOffset;
            public readonly float LabelOutlineDistance;
            public readonly float LabelToBorderGap;

            public AnnotationBorderMetrics(
                float neutralThickness,
                float colorThickness,
                float colorOffset,
                float outerOffset,
                float labelOutlineDistance,
                float labelToBorderGap)
            {
                NeutralThickness = neutralThickness;
                ColorThickness = colorThickness;
                ColorOffset = colorOffset;
                OuterOffset = outerOffset;
                LabelOutlineDistance = labelOutlineDistance;
                LabelToBorderGap = labelToBorderGap;
            }
        }
    }
}
