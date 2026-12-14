#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using RuntimeMouseButton = io.github.hatayama.UnityCliLoop.Runtime.MouseButton;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Releases made from an Editor tick that runs right after an Editor input update, which is where pause
    /// interruptions and timed-out commands release what they held.
    /// </summary>
    // Why this moment matters: after an Editor input update the Input System stays in its Editor state until the
    // next player loop starts, so a write made then is compared against the Editor's copy of the device instead of
    // the copy gameplay reads.
    public class InputReleaseAfterEditorInputUpdateTests : InputTestFixture
    {
        private static readonly Vector2 InjectedPosition = new Vector2(123f, 77f);
        private GameObject? _observerObject;
        private InputAction? _action;
        private int _performedCount;
        private int _canceledCount;

        public override void TearDown()
        {
            if (_observerObject != null)
            {
                UnityEngine.Object.Destroy(_observerObject);
            }

            _action?.Dispose();

            MouseInputState.ReleaseAllButtons();
            KeyboardKeyState.ReleaseAllKeys();
            // Why before base.TearDown: a failed test can leave releases queued for this test's Input System, and the
            // queue must stop listening to it before it is replaced.
            InputSystemUpdateHelper.DropQueuedPlayerUpdateWritesForTests();
            base.TearDown();
        }

        /// <summary>
        /// Verifies that gameplay sees a button released after a pause interruption exactly once as a release edge,
        /// sees no new press edge, reads it as released afterwards, and keeps the injected pointer position.
        /// </summary>
        [UnityTest]
        public IEnumerator MouseRelease_RightAfterEditorInputUpdate_ReachesGameplayAsOneReleaseEdge()
        {
            yield return null;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            ButtonEdgeObserver observer = CreateObserver(mouse.leftButton);
            EnableActionCounter("<Mouse>/leftButton");
            MouseInputState.SetButtonDown(RuntimeMouseButton.Left);
            yield return ApplyOnNextConfiguredUpdate(() =>
            {
                MouseInputState.SetPositionState(mouse, InjectedPosition);
                MouseInputState.SetButtonState(mouse, RuntimeMouseButton.Left, true);
            });
            yield return null;
            Assert.IsTrue(observer.LastSeenPressed, "The press must reach gameplay before it is released.");
            ReleaseWindowStart before = CaptureReleaseWindowStart(observer);

            yield return RunRightAfterEditorInputUpdate(() =>
            {
                MouseInputMainThreadCleanup.ReleaseButtonOnNextPlayerUpdate(mouse, RuntimeMouseButton.Left);
                MouseInputState.SetButtonUp(RuntimeMouseButton.Left);
            });
            yield return null;
            yield return null;

            AssertSingleReleaseEdge(observer, before);
            Assert.AreEqual(InjectedPosition, mouse.position.ReadValue(), "The release must not move the pointer.");
        }

        /// <summary>
        /// Verifies that gameplay sees a key released after a pause interruption exactly once as a release edge,
        /// sees no new press edge, reads it as released afterwards, and still reads another held key as pressed.
        /// </summary>
        [UnityTest]
        public IEnumerator KeyRelease_RightAfterEditorInputUpdate_ReachesGameplayAsOneReleaseEdge()
        {
            yield return null;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            ButtonEdgeObserver observer = CreateObserver(keyboard.spaceKey);
            EnableActionCounter("<Keyboard>/space");
            KeyboardKeyState.SetKeyDown(Key.W);
            KeyboardKeyState.SetKeyDown(Key.Space);
            yield return ApplyOnNextConfiguredUpdate(() =>
            {
                KeyboardKeyState.SetKeyState(keyboard, Key.W, true);
                KeyboardKeyState.SetKeyState(keyboard, Key.Space, true);
            });
            // Why poll W too: once gameplay reads wasPressedThisFrame, isPressed answers from a cached state.
            _ = keyboard.wKey.wasPressedThisFrame;
            yield return null;
            Assert.IsTrue(observer.LastSeenPressed, "The press must reach gameplay before it is released.");
            ReleaseWindowStart before = CaptureReleaseWindowStart(observer);

            yield return RunRightAfterEditorInputUpdate(() =>
            {
                KeyboardKeyState.SetKeyUp(Key.Space);
                KeyboardInputMainThreadCleanup.ReleaseKeyStateOnNextPlayerUpdate(keyboard, Key.Space);
            });
            yield return null;
            yield return null;

            AssertSingleReleaseEdge(observer, before);
            Assert.IsTrue(keyboard.wKey.isPressed, "Releasing one key must not release another held key.");
        }

        // Why one assert with every count in its message: which counts moved is what tells a release that never
        // reached gameplay apart from a release that arrived together with a fake press.
        private void AssertSingleReleaseEdge(ButtonEdgeObserver observer, ReleaseWindowStart before)
        {
            int pressEdges = observer.PressEdgeCount - before.PressEdges;
            int releaseEdges = observer.ReleaseEdgeCount - before.ReleaseEdges;
            int performed = _performedCount - before.Performed;
            int canceled = _canceledCount - before.Canceled;
            string observed =
                $"across the release: press edges {pressEdges}, release edges {releaseEdges}, " +
                $"action performed {performed}, action canceled {canceled}; last seen pressed {observer.LastSeenPressed}";
            bool releasedOnce = pressEdges == 0 && releaseEdges == 1 && performed == 0 && canceled == 1
                && !observer.LastSeenPressed;
            Assert.IsTrue(releasedOnce, $"Gameplay and input actions must see exactly one release and no new press: {observed}");
        }

        private ReleaseWindowStart CaptureReleaseWindowStart(ButtonEdgeObserver observer)
        {
            Assert.AreEqual(1, observer.PressEdgeCount, "Gameplay must see the press edge once before the release.");
            return new ReleaseWindowStart(observer.PressEdgeCount, observer.ReleaseEdgeCount, _performedCount, _canceledCount);
        }

        private static IEnumerator ApplyOnNextConfiguredUpdate(Action apply)
        {
            Task<InputSimulationWaitOutcome> applying =
                InputSystemUpdateHelper.ApplyOnNextConfiguredUpdate(apply, CancellationToken.None);
            yield return new WaitUntil(() => applying.IsCompleted);
            Assert.AreEqual(InputSimulationWaitOutcome.Completed, applying.Result, "The press must be applied in a player update.");
        }

        private void EnableActionCounter(string bindingPath)
        {
            _action = new InputAction("ReleaseProbe", InputActionType.Button, bindingPath);
            _action.performed += _ => _performedCount++;
            _action.canceled += _ => _canceledCount++;
            _action.Enable();
        }

        private ButtonEdgeObserver CreateObserver(ButtonControl button)
        {
            _observerObject = new GameObject("ButtonEdgeObserver");
            ButtonEdgeObserver observer = _observerObject.AddComponent<ButtonEdgeObserver>();
            observer.Button = button;
            return observer;
        }

        private static IEnumerator RunRightAfterEditorInputUpdate(Action action)
        {
            bool ran = false;
            EditorApplication.CallbackFunction? tick = null;
            tick = () =>
            {
                if ((InputState.currentUpdateType & InputUpdateType.Editor) == 0)
                {
                    return;
                }

                EditorApplication.update -= tick;
                action();
                ran = true;
            };
            EditorApplication.update += tick;
            float deadline = Time.realtimeSinceStartup + 10f;
            yield return new WaitUntil(() => ran || Time.realtimeSinceStartup > deadline);
            EditorApplication.update -= tick;
            Assert.IsTrue(ran, "No Editor tick ran while the Input System was in its Editor update state.");
        }
    }

    /// <summary>
    /// Counts observed right before a release, so a test can check only what the release itself changed.
    /// </summary>
    internal readonly struct ReleaseWindowStart
    {
        public ReleaseWindowStart(int pressEdges, int releaseEdges, int performed, int canceled)
        {
            PressEdges = pressEdges;
            ReleaseEdges = releaseEdges;
            Performed = performed;
            Canceled = canceled;
        }

        public int PressEdges { get; }
        public int ReleaseEdges { get; }
        public int Performed { get; }
        public int Canceled { get; }
    }

    /// <summary>
    /// Test support type that records, from gameplay Update, the press and release edges of one button.
    /// </summary>
    public class ButtonEdgeObserver : MonoBehaviour
    {
        public ButtonControl? Button { get; set; }
        public int PressEdgeCount { get; private set; }
        public int ReleaseEdgeCount { get; private set; }
        public bool LastSeenPressed { get; private set; }

        private void Update()
        {
            if (Button == null)
            {
                return;
            }

            if (Button.wasPressedThisFrame)
            {
                PressEdgeCount++;
            }

            if (Button.wasReleasedThisFrame)
            {
                ReleaseEdgeCount++;
            }

            LastSeenPressed = Button.isPressed;
        }
    }
}
#endif
