#nullable enable
using System.Collections;
using System.Threading.Tasks;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.ToolContracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Verifies that a click or long press that reaches no working uGUI control says why. Every test also checks
    /// whether the control really reacted, so an explanation cannot pass while the control worked.
    /// </summary>
    public class SimulateMouseUiMissedClickTests
    {
        private static readonly Vector2 ButtonSize = new Vector2(200f, 100f);

        private GameObject canvasGo = null!;
        private GameObject eventSystemGo = null!;
        private ExistingEventSystemDisableScope eventSystemDisableScope = null!;
        private SimulateMouseUiTool tool = null!;
        private SimulateMouseUiResponse lastResponse = null!;
        private int clickCount;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            eventSystemDisableScope = new ExistingEventSystemDisableScope();
            clickCount = 0;

            canvasGo = new GameObject("TestCanvas");
            canvasGo.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<GraphicRaycaster>();

            eventSystemGo = new GameObject("TestEventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            eventSystemGo.AddComponent<StandaloneInputModule>();

            tool = new SimulateMouseUiTool();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(canvasGo);
            Object.Destroy(eventSystemGo);
            yield return null;

            eventSystemDisableScope.Restore();
        }

        /// <summary>
        /// Verifies that a click on the label of a working Button fires it and adds no explanation, so the label
        /// that only forwards the click is not blamed.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnWorkingButtonLabel_Should_FireAndExplainNothing()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            GameObject label = CreateImage("Label", button.transform, ButtonSize);
            yield return null;

            yield return Click(label);

            Assert.AreEqual(1, clickCount);
            Assert.AreEqual("TestCanvas/BuyButton", lastResponse.HitPath);
            StringAssert.EndsWith(")", lastResponse.Message);
            Assert.IsNull(lastResponse.NotInteractableReason);
            Assert.IsNull(lastResponse.BlockedTargetPath);
        }

        /// <summary>
        /// Verifies that a click on a Button with interactable off says so.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnNonInteractableButton_Should_ExplainIt()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.interactable = false;
            yield return null;

            yield return Click(button.gameObject);

            Assert.AreEqual(0, clickCount);
            Assert.IsTrue(lastResponse.Success);
            Assert.AreEqual("BuyButton", lastResponse.HitGameObjectName);
            Assert.AreEqual(
                "'TestCanvas/BuyButton' is not interactable: Button.interactable is false",
                lastResponse.NotInteractableReason);
            StringAssert.EndsWith(" - " + lastResponse.NotInteractableReason, lastResponse.Message);
        }

        /// <summary>
        /// Verifies that a click on a Button switched off by a parent CanvasGroup names the group.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnButtonUnderNonInteractableGroup_Should_NameTheGroup()
        {
            GameObject panel = CreateElement("Panel", canvasGo.transform, ButtonSize);
            panel.AddComponent<CanvasGroup>().interactable = false;
            Button button = CreateButton("BuyButton", panel.transform);
            yield return null;

            yield return Click(button.gameObject);

            Assert.AreEqual(0, clickCount);
            Assert.AreEqual(
                "'TestCanvas/Panel/BuyButton' is not interactable: CanvasGroup.interactable is false on 'TestCanvas/Panel'",
                lastResponse.NotInteractableReason);
        }

        /// <summary>
        /// Verifies that a click on a Button whose component is disabled reports no hit and says the component is
        /// off.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnDisabledButtonComponent_Should_ExplainIt()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.enabled = false;
            yield return null;

            yield return Click(button.gameObject);

            Assert.AreEqual(0, clickCount);
            Assert.IsNull(lastResponse.HitGameObjectName);
            Assert.AreEqual(
                "'TestCanvas/BuyButton' is not interactable: Button.enabled is false",
                lastResponse.NotInteractableReason);
            StringAssert.EndsWith(" " + lastResponse.NotInteractableReason + ".", lastResponse.Message);
        }

        /// <summary>
        /// Verifies that a bypass click on a Button with interactable off says so, because naming the target by
        /// path does not make it react.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_WithBypassRaycastOnNonInteractableButton_Should_ExplainIt()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.interactable = false;
            yield return null;

            yield return Run(button.gameObject, MouseAction.Click, "TestCanvas/BuyButton");

            Assert.AreEqual(0, clickCount);
            Assert.AreEqual(
                "'TestCanvas/BuyButton' is not interactable: Button.interactable is false",
                lastResponse.NotInteractableReason);
        }

        /// <summary>
        /// Verifies that when a child takes the pointer-down and its parent Button the click, the explanation is
        /// about the Button, where the click went.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_WithSeparateDownHandler_Should_ExplainTheClickTarget()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.interactable = false;
            GameObject ripple = CreateImage("Ripple", button.transform, ButtonSize);
            PointerDownCounter downCounter = ripple.AddComponent<PointerDownCounter>();
            yield return null;

            yield return Click(ripple);

            Assert.AreEqual(0, clickCount);
            Assert.AreEqual(1, downCounter.Count);
            Assert.AreEqual("TestCanvas/BuyButton/Ripple", lastResponse.HitPath);
            Assert.AreEqual(
                "'TestCanvas/BuyButton' is not interactable: Button.interactable is false",
                lastResponse.NotInteractableReason);
        }

        /// <summary>
        /// Verifies that a non-interactable Slider inside a clickable panel is explained, although the click event
        /// itself goes to the panel.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnNonInteractableSliderInClickablePanel_Should_ExplainTheSlider()
        {
            Button panel = CreateButton("Panel", canvasGo.transform);
            Slider slider = CreateImage("Volume", panel.transform, ButtonSize).AddComponent<Slider>();
            slider.interactable = false;
            yield return null;

            yield return Click(slider.gameObject);

            Assert.AreEqual(1, clickCount);
            Assert.AreEqual("TestCanvas/Panel/Volume", lastResponse.HitPath);
            Assert.AreEqual(
                "'TestCanvas/Panel/Volume' is not interactable: Slider.interactable is false",
                lastResponse.NotInteractableReason);
        }

        /// <summary>
        /// Verifies that a Button that becomes interactable between the hit test and the press, as one does while
        /// a modal fades in, is not explained away.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnButtonEnabledBeforeThePress_Should_ExplainNothing()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.interactable = false;
            yield return null;

            Task<UnityCliLoopToolResponse> task = Start(button.gameObject, MouseAction.Click, "");
            Assert.AreEqual(0, clickCount, "The press must come after the hit test for this test to mean anything.");
            button.interactable = true;
            yield return Await(task);

            Assert.AreEqual(1, clickCount);
            Assert.IsNull(lastResponse.NotInteractableReason);
        }

        /// <summary>
        /// Verifies that a Button its own pointer-down switches off is reported, because the click after it does
        /// nothing.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnButtonDisabledByItsPointerDown_Should_ExplainIt()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.gameObject.AddComponent<PointerDownDisabler>();
            yield return null;

            yield return Click(button.gameObject);

            Assert.AreEqual(0, clickCount);
            Assert.AreEqual(
                "'TestCanvas/BuyButton' is not interactable: Button.interactable is false",
                lastResponse.NotInteractableReason);
        }

        /// <summary>
        /// Verifies that a click stopped by a transparent Image names the Button it covers.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnTransparentBlocker_Should_NameTheCoveredButton()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            CreateImage("Label", button.transform, ButtonSize);
            GameObject blocker = CreateImage("FadedModal", canvasGo.transform, new Vector2(400f, 400f));
            blocker.GetComponent<Image>().color = Color.clear;
            yield return null;

            yield return Click(blocker);

            Assert.AreEqual(0, clickCount);
            Assert.IsNull(lastResponse.HitGameObjectName);
            Assert.AreEqual("TestCanvas/BuyButton", lastResponse.BlockedTargetPath);
            Assert.IsNull(lastResponse.NotInteractableReason);
            StringAssert.EndsWith(
                "'FadedModal' under the pointer takes no clicks. It covers 'TestCanvas/BuyButton', which takes clicks.",
                lastResponse.Message);
        }

        /// <summary>
        /// Verifies that a covered Button that would not react either is reported with its own reason, so fixing
        /// the blocker does not lead to a second surprise.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnBlockerOverNonInteractableButton_Should_ExplainBoth()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.interactable = false;
            GameObject blocker = CreateImage("FadedModal", canvasGo.transform, new Vector2(400f, 400f));
            yield return null;

            yield return Click(blocker);

            Assert.AreEqual(0, clickCount);
            Assert.AreEqual("TestCanvas/BuyButton", lastResponse.BlockedTargetPath);
            Assert.AreEqual(
                "'TestCanvas/BuyButton' is not interactable: Button.interactable is false",
                lastResponse.NotInteractableReason);
        }

        /// <summary>
        /// Verifies that the covered Button is also named where only the Canvas-space hit test reaches, outside
        /// the bounds the EventSystem clips at.
        /// </summary>
        [UnityTest]
        public IEnumerator Click_OnBlockerOutsideScreenBounds_Should_NameTheCoveredButton()
        {
            Vector2 offset = new Vector2(Screen.width, 0f);
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.GetComponent<RectTransform>().anchoredPosition = offset;
            GameObject blocker = CreateImage("FadedModal", canvasGo.transform, new Vector2(400f, 400f));
            blocker.GetComponent<RectTransform>().anchoredPosition = offset;
            yield return null;

            Assert.Greater(ScreenPosition(blocker).x, Screen.width);
            yield return Click(blocker);

            Assert.AreEqual(0, clickCount);
            Assert.AreEqual("TestCanvas/BuyButton", lastResponse.BlockedTargetPath);
        }

        /// <summary>
        /// Verifies that a long press on a Button with interactable off says so.
        /// </summary>
        [UnityTest]
        public IEnumerator LongPress_OnNonInteractableButton_Should_ExplainIt()
        {
            Button button = CreateButton("BuyButton", canvasGo.transform);
            button.interactable = false;
            yield return null;

            yield return Run(button.gameObject, MouseAction.LongPress, "");

            Assert.AreEqual(
                "'TestCanvas/BuyButton' is not interactable: Button.interactable is false",
                lastResponse.NotInteractableReason);
            StringAssert.EndsWith(" - " + lastResponse.NotInteractableReason, lastResponse.Message);
        }

        private IEnumerator Click(GameObject target)
        {
            return Run(target, MouseAction.Click, "");
        }

        private IEnumerator Run(GameObject target, MouseAction action, string bypassTargetPath)
        {
            return Await(Start(target, action, bypassTargetPath));
        }

        private Task<UnityCliLoopToolResponse> Start(GameObject target, MouseAction action, string bypassTargetPath)
        {
            Vector2 position = ScreenPosition(target);
            JObject parameters = new JObject
            {
                ["action"] = action.ToString(),
                ["x"] = position.x,
                ["y"] = position.y,
                ["duration"] = 0.05f
            };
            if (bypassTargetPath.Length > 0)
            {
                parameters["bypassRaycast"] = true;
                parameters["targetPath"] = bypassTargetPath;
            }

            return tool.ExecuteAsync(parameters, System.Threading.CancellationToken.None);
        }

        private IEnumerator Await(Task<UnityCliLoopToolResponse> task)
        {
            float timeoutAt = Time.realtimeSinceStartup + 5f;
            yield return new WaitUntil(() => task.IsCompleted || Time.realtimeSinceStartup >= timeoutAt);
            Assert.IsTrue(task.IsCompleted, "Tool execution timed out.");
            Assert.IsFalse(task.IsFaulted, $"Tool execution should not fault: {task.Exception}");
            lastResponse = (SimulateMouseUiResponse)task.Result;
        }

        private Button CreateButton(string name, Transform parent)
        {
            Button button = CreateImage(name, parent, ButtonSize).AddComponent<Button>();
            button.onClick.AddListener(() => clickCount++);
            return button;
        }

        private static GameObject CreateImage(string name, Transform parent, Vector2 size)
        {
            GameObject go = CreateElement(name, parent, size);
            go.AddComponent<Image>();
            return go;
        }

        // Centred on its parent, so the top-left and bottom-left Y of every element here are the same.
        private static GameObject CreateElement(string name, Transform parent, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = size;
            return go;
        }

        private static Vector2 ScreenPosition(GameObject go)
        {
            return go.GetComponent<RectTransform>().position;
        }

        /// <summary>
        /// Takes the pointer-down and leaves the click to a parent, like a ripple effect on a Button.
        /// </summary>
        private sealed class PointerDownCounter : MonoBehaviour, IPointerDownHandler
        {
            public int Count { get; private set; }

            public void OnPointerDown(PointerEventData eventData) { Count++; }
        }

        /// <summary>
        /// Switches its Button off on pointer-down.
        /// </summary>
        private sealed class PointerDownDisabler : MonoBehaviour, IPointerDownHandler
        {
            public void OnPointerDown(PointerEventData eventData) { GetComponent<Button>().interactable = false; }
        }
    }
}
