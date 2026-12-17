using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

using GraphicRaycaster = UnityEngine.UI.GraphicRaycaster;
using ToolkitButton = UnityEngine.UIElements.Button;
using UguiButton = UnityEngine.UI.Button;
using UguiImage = UnityEngine.UI.Image;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Verifies that where uGUI and UI Toolkit overlap, the click point an annotation lists for an element is one
    /// where a click reaches that element, decided the way simulate-mouse-ui decides it: a panel takes the click
    /// unless the Canvas sorts strictly in front of it. Elements are placed in top-left Game View pixels; results
    /// are in bottom-left screen pixels. Every object is destroyed in TearDown.
    /// </summary>
    public sealed class UIElementAnnotatorAcrossUiSystemsTests
    {
        private const string Prefix = "AcrossUiSystems_";
        private const float Tolerance = 1f;
        private const float Left = 100f;
        private const float Top = 50f;
        private const float Width = 200f;
        private const float Height = 40f;
        private const float PartialCoverWidth = Width * 0.6f;

        private readonly List<Object> _createdObjects = new List<Object>();
        private ExistingEventSystemDisableScope _eventSystemDisableScope = null!;
        private EventSystem _eventSystem = null!;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _eventSystemDisableScope = new ExistingEventSystemDisableScope();
            GameObject eventSystemObject = new GameObject(Prefix + "EventSystem");
            _createdObjects.Add(eventSystemObject);
            _eventSystem = eventSystemObject.AddComponent<EventSystem>();
            eventSystemObject.AddComponent<StandaloneInputModule>();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (Object createdObject in _createdObjects)
            {
                if (createdObject != null)
                {
                    Object.Destroy(createdObject);
                }
            }

            _createdObjects.Clear();
            yield return null;
            _eventSystemDisableScope.Restore();
        }

        /// <summary>
        /// Verifies a uGUI button whose center a panel of the same sorting order covers is listed at a point the
        /// panel leaves free, the three-quarter point on the lower quarter line, instead of at its center.
        /// </summary>
        [UnityTest]
        public IEnumerator UguiButtonWithCenterUnderPanel_IsListedAtAnUncoveredPoint()
        {
            Transform canvas = CreateCanvas(0);
            AddUguiButton(canvas, "target");
            VisualElement panelRoot = CreatePanel(0f);
            AddPlaced(panelRoot, new VisualElement { name = "cover" }, PartialCoverWidth);
            yield return WaitForLayout();

            UIElementInfo target = FindSingle("UGUI", Prefix + "target");

            Assert.That(target.SimX, Is.EqualTo(Left + Width * 0.75f).Within(Tolerance));
            Assert.That(target.SimY, Is.EqualTo(BottomOfPlacedElement() + Height * 0.25f).Within(Tolerance));
        }

        /// <summary>
        /// Verifies a uGUI button whose center and quarter points a panel covers, leaving only a strip at its left
        /// edge free, is listed at a point in that strip, as at Game View sizes where a list hides most of a button.
        /// </summary>
        [UnityTest]
        public IEnumerator UguiButtonWithOnlyANarrowStripFree_IsListedInTheStrip()
        {
            Transform canvas = CreateCanvas(0);
            AddUguiButton(canvas, "target");
            VisualElement panelRoot = CreatePanel(0f);
            VisualElement cover = new VisualElement { name = "cover" };
            AddPlaced(panelRoot, cover, Width * 0.8f);
            cover.style.left = Left + Width * 0.2f;
            yield return WaitForLayout();

            UIElementInfo target = FindSingle("UGUI", Prefix + "target");

            Assert.That(target.SimX, Is.EqualTo(Left + Width * 0.125f).Within(Tolerance));
            Assert.That(target.SimY, Is.EqualTo(BottomOfPlacedElement() + Height * 0.5f).Within(Tolerance));
        }

        /// <summary>
        /// Verifies a uGUI button that a panel of the same sorting order covers completely is left out, because a
        /// click anywhere on it reaches the panel.
        /// </summary>
        [UnityTest]
        public IEnumerator UguiButtonUnderPanelEverywhere_IsLeftOut()
        {
            Transform canvas = CreateCanvas(0);
            AddUguiButton(canvas, "target");
            VisualElement panelRoot = CreatePanel(0f);
            AddPlaced(panelRoot, new VisualElement { name = "cover" }, Width);
            yield return WaitForLayout();

            Assert.That(FindAll("UGUI", Prefix + "target"), Is.Empty);
        }

        /// <summary>
        /// Verifies a uGUI button whose center a panel covers is listed at a point the panel leaves free even without
        /// an EventSystem, where simulate-mouse-ui sends every click a panel picks to UI Toolkit, even though the
        /// Canvas sorts in front of the panel.
        /// </summary>
        [UnityTest]
        public IEnumerator UguiButtonWithCenterUnderPanelWithoutEventSystem_IsListedAtAnUncoveredPoint()
        {
            _eventSystem.enabled = false;
            Transform canvas = CreateCanvas(10);
            AddUguiButton(canvas, "target");
            VisualElement panelRoot = CreatePanel(0f);
            AddPlaced(panelRoot, new VisualElement { name = "cover" }, PartialCoverWidth);
            yield return WaitForLayout();
            Assert.That(EventSystem.current, Is.Null, "the scene must have no active EventSystem");

            UIElementInfo target = FindSingle("UGUI", Prefix + "target");

            Assert.That(target.SimX, Is.EqualTo(Left + Width * 0.75f).Within(Tolerance));
            Assert.That(target.SimY, Is.EqualTo(BottomOfPlacedElement() + Height * 0.25f).Within(Tolerance));
        }

        /// <summary>
        /// Verifies a uGUI button keeps its center when its Canvas sorts in front of the panel that covers it.
        /// </summary>
        [UnityTest]
        public IEnumerator UguiButtonOnCanvasInFrontOfPanel_KeepsItsCenter()
        {
            Transform canvas = CreateCanvas(10);
            AddUguiButton(canvas, "target");
            VisualElement panelRoot = CreatePanel(0f);
            AddPlaced(panelRoot, new VisualElement { name = "cover" }, Width);
            yield return WaitForLayout();

            UIElementInfo target = FindSingle("UGUI", Prefix + "target");

            Assert.That(target.SimX, Is.EqualTo(Left + Width * 0.5f).Within(Tolerance));
            Assert.That(target.SimY, Is.EqualTo(BottomOfPlacedElement() + Height * 0.5f).Within(Tolerance));
        }

        /// <summary>
        /// Verifies a UI Toolkit button whose center a Canvas sorted in front covers is listed at a point the
        /// Canvas leaves free, instead of at its center.
        /// </summary>
        [UnityTest]
        public IEnumerator ToolkitButtonWithCenterUnderCanvasInFront_IsListedAtAnUncoveredPoint()
        {
            VisualElement panelRoot = CreatePanel(0f);
            AddPlaced(panelRoot, new ToolkitButton { name = "target" }, Width);
            Transform canvas = CreateCanvas(10);
            AddUguiImage(canvas, "cover", PartialCoverWidth);
            yield return WaitForLayout();

            UIElementInfo target = FindSingle("UIToolkit", Prefix + "Panel");

            Assert.That(target.SimX, Is.EqualTo(Left + Width * 0.75f).Within(Tolerance));
            Assert.That(target.SimY, Is.EqualTo(BottomOfPlacedElement() + Height * 0.25f).Within(Tolerance));
        }

        /// <summary>
        /// Verifies a UI Toolkit button keeps its center when the Canvas over it does not sort in front of its
        /// panel, because the panel takes the click at the same sorting order.
        /// </summary>
        [UnityTest]
        public IEnumerator ToolkitButtonUnderCanvasOfSameSortingOrder_KeepsItsCenter()
        {
            VisualElement panelRoot = CreatePanel(0f);
            AddPlaced(panelRoot, new ToolkitButton { name = "target" }, Width);
            Transform canvas = CreateCanvas(0);
            AddUguiImage(canvas, "cover", Width);
            yield return WaitForLayout();

            UIElementInfo target = FindSingle("UIToolkit", Prefix + "Panel");

            Assert.That(target.SimX, Is.EqualTo(Left + Width * 0.5f).Within(Tolerance));
            Assert.That(target.SimY, Is.EqualTo(BottomOfPlacedElement() + Height * 0.5f).Within(Tolerance));
        }

        private Transform CreateCanvas(int sortingOrder)
        {
            GameObject canvasObject = new GameObject(Prefix + "Canvas");
            _createdObjects.Add(canvasObject);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            canvasObject.AddComponent<GraphicRaycaster>();
            return canvasObject.transform;
        }

        private static void AddUguiButton(Transform canvas, string name)
        {
            GameObject buttonObject = CreateCanvasElement(canvas, name, Width);
            buttonObject.AddComponent<UguiImage>();
            buttonObject.AddComponent<UguiButton>();
        }

        private static void AddUguiImage(Transform canvas, string name, float width)
        {
            GameObject imageObject = CreateCanvasElement(canvas, name, width);
            imageObject.AddComponent<UguiImage>();
        }

        // Anchored at the bottom left, so the top-left placement shared with the panels converts with the Game View
        // height.
        private static GameObject CreateCanvasElement(Transform canvas, string name, float width)
        {
            GameObject element = new GameObject(Prefix + name);
            element.transform.SetParent(canvas, false);
            RectTransform rect = element.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(Left, BottomOfPlacedElement());
            rect.sizeDelta = new Vector2(width, Height);
            return element;
        }

        // The object starts inactive so the document sees its panel settings when it first enables.
        private VisualElement CreatePanel(float sortingOrder)
        {
            PanelSettings settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = 1f;
            settings.sortingOrder = sortingOrder;
            _createdObjects.Add(settings);

            GameObject documentObject = new GameObject(Prefix + "Panel");
            documentObject.SetActive(false);
            _createdObjects.Add(documentObject);
            UIDocument document = documentObject.AddComponent<UIDocument>();
            document.panelSettings = settings;
            documentObject.SetActive(true);
            return document.rootVisualElement;
        }

        private static void AddPlaced(VisualElement parent, VisualElement element, float width)
        {
            element.style.position = Position.Absolute;
            element.style.left = Left;
            element.style.top = Top;
            element.style.width = width;
            element.style.height = Height;
            parent.Add(element);
        }

        private static float BottomOfPlacedElement()
        {
            return GameViewCoordinateUtility.GetMainGameViewSize().y - Top - Height;
        }

        // The panel root's size is set by the runtime panel update in the player loop, so frames must pass.
        private static IEnumerator WaitForLayout()
        {
            yield return null;
            yield return null;
        }

        private static UIElementInfo FindSingle(string uiSystem, string pathOrNameStart)
        {
            List<UIElementInfo> matches = FindAll(uiSystem, pathOrNameStart);
            Assert.That(matches.Count, Is.EqualTo(1), "elements listed for " + pathOrNameStart);
            return matches[0];
        }

        private static List<UIElementInfo> FindAll(string uiSystem, string pathOrNameStart)
        {
            return UIElementAnnotator.CollectInteractiveElements().FindAll(element =>
                element.UiSystem == uiSystem
                && (element.Name.StartsWith(pathOrNameStart) || (element.Path ?? "").StartsWith(pathOrNameStart)));
        }
    }
}
