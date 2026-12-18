#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that the reason a uGUI control is not interactable matches what uGUI itself decides.
    /// </summary>
    [TestFixture]
    public sealed class UguiInteractabilityTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject createdObject in _createdObjects)
            {
                Object.DestroyImmediate(createdObject);
            }

            _createdObjects.Clear();
        }

        /// <summary>
        /// Verifies an interactable control has no reason.
        /// </summary>
        [Test]
        public void DescribeNotInteractable_WhenInteractable_ReturnsNull()
        {
            Button button = CreateButton(CreateRoot());

            Assert.That(button.IsInteractable(), Is.True);
            Assert.That(UguiInteractability.DescribeNotInteractable(button.gameObject), Is.Null);
        }

        /// <summary>
        /// Verifies an object with no control has no reason, because only a control can be non-interactable.
        /// </summary>
        [Test]
        public void DescribeNotInteractable_WithoutControl_ReturnsNull()
        {
            GameObject root = CreateRoot();
            root.AddComponent<CanvasGroup>().interactable = false;

            Assert.That(UguiInteractability.DescribeNotInteractable(root), Is.Null);
        }

        /// <summary>
        /// Verifies that every cause is listed when the control and two groups above it are all off, so one fix
        /// does not reveal the next cause.
        /// </summary>
        [Test]
        public void DescribeNotInteractable_WithSeveralCauses_ListsAll()
        {
            GameObject root = CreateRoot();
            root.AddComponent<CanvasGroup>().interactable = false;
            GameObject panel = CreateChild("Panel", root);
            panel.AddComponent<CanvasGroup>().interactable = false;
            Button button = CreateButton(panel);
            button.interactable = false;

            Assert.That(
                UguiInteractability.DescribeNotInteractable(button.gameObject),
                Is.EqualTo(
                    "Button on 'Root/Panel/Buy' is not interactable: Button.interactable is false and "
                    + "CanvasGroup.interactable is false on 'Root/Panel' and "
                    + "CanvasGroup.interactable is false on 'Root'"));
        }

        /// <summary>
        /// Verifies that a group that ignores its parents hides a non-interactable group above it, as in uGUI.
        /// </summary>
        [Test]
        public void DescribeNotInteractable_WhenGroupIgnoresParents_ReturnsNull()
        {
            GameObject root = CreateRoot();
            root.AddComponent<CanvasGroup>().interactable = false;
            GameObject panel = CreateChild("Panel", root);
            panel.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            Button button = CreateButton(panel);

            Assert.That(button.IsInteractable(), Is.True);
            Assert.That(UguiInteractability.DescribeNotInteractable(button.gameObject), Is.Null);
        }

        /// <summary>
        /// Verifies that a disabled CanvasGroup component is not given as a cause, as in uGUI.
        /// </summary>
        [Test]
        public void DescribeNotInteractable_WhenGroupComponentIsDisabled_ReturnsNull()
        {
            GameObject root = CreateRoot();
            CanvasGroup group = root.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.enabled = false;
            Button button = CreateButton(root);

            Assert.That(button.IsInteractable(), Is.True);
            Assert.That(UguiInteractability.DescribeNotInteractable(button.gameObject), Is.Null);
        }

        /// <summary>
        /// Verifies that a disabled control component is given as the cause.
        /// </summary>
        [Test]
        public void DescribeNotInteractable_WhenComponentIsDisabled_SaysSo()
        {
            Button button = CreateButton(CreateRoot());
            button.enabled = false;

            Assert.That(
                UguiInteractability.DescribeNotInteractable(button.gameObject),
                Is.EqualTo("Button on 'Root/Buy' is not interactable: Button.enabled is false"));
        }

        /// <summary>
        /// Verifies that the control's own IsInteractable override is not called, because the game's code must run
        /// only where uGUI runs it and an exception there would keep the click from being sent.
        /// </summary>
        [Test]
        public void DescribeNotInteractable_WhenOverrideThrows_DoesNotCallIt()
        {
            GameObject control = CreateChild("Buy", CreateRoot());
            ThrowingButton button = control.AddComponent<ThrowingButton>();
            button.Throws = true;

            Assert.That(UguiInteractability.DescribeNotInteractable(control), Is.Null);
        }

        /// <summary>
        /// Verifies that when only the control that takes the pointer-down is off, the reason also says where the
        /// click goes, because the object there can still react.
        /// </summary>
        [Test]
        public void DescribePress_WhenOnlyDownTargetIsOff_AlsoNamesTheClickTarget()
        {
            GameObject root = CreateRoot();
            Button clickTarget = CreateButton(root);
            Slider downTarget = CreateChild("Volume", clickTarget.gameObject).AddComponent<Slider>();
            downTarget.interactable = false;

            Assert.That(
                UguiInteractability.DescribePress(new UguiPressHandlers(downTarget.gameObject, clickTarget.gameObject)),
                Is.EqualTo(
                    "Slider on 'Root/Buy/Volume' is not interactable: Slider.interactable is false; "
                    + "the click goes to 'Root/Buy'"));
        }

        private GameObject CreateRoot()
        {
            GameObject root = new GameObject("Root", typeof(RectTransform));
            _createdObjects.Add(root);
            return root;
        }

        private static GameObject CreateChild(string name, GameObject parent)
        {
            GameObject child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent.transform, false);
            return child;
        }

        private static Button CreateButton(GameObject parent)
        {
            return CreateChild("Buy", parent).AddComponent<Button>();
        }

        /// <summary>
        /// A control whose own interactable check fails, as one that reads a released model does.
        /// </summary>
        private sealed class ThrowingButton : Button
        {
            public bool Throws { get; set; }

            public override bool IsInteractable()
            {
                return Throws ? throw new System.InvalidOperationException() : base.IsInteractable();
            }
        }
    }
}
