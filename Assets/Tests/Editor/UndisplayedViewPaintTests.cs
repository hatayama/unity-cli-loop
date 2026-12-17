using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies rendering code runs inside the paint of a view that is never displayed, and leaves nothing behind.
    /// </summary>
    public sealed class UndisplayedViewPaintTests
    {
        private static readonly Vector2Int ViewSize = new Vector2Int(320, 200);

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("No view paints without a graphics device.");
            }
        }

        /// <summary>
        /// Verifies the rendering code has run exactly once, during a repaint, when Run returns.
        /// </summary>
        [Test]
        public void RunCallsRenderOnceDuringARepaint()
        {
            int calls = 0;
            EventType eventType = EventType.Ignore;

            UndisplayedViewPaint.Run(ViewSize, () =>
            {
                calls++;
                eventType = Event.current.type;
            });

            Assert.That(calls, Is.EqualTo(1));
            Assert.That(eventType, Is.EqualTo(EventType.Repaint));
        }

        /// <summary>
        /// Verifies the view has the requested pixel size, so Screen reports the size of the render and not another one.
        /// </summary>
        [Test]
        public void RunPaintsAViewOfTheRequestedPixelSize()
        {
            Vector2Int screenSize = Vector2Int.zero;

            UndisplayedViewPaint.Run(ViewSize, () => screenSize = new Vector2Int(Screen.width, Screen.height));

            Assert.That(screenSize, Is.EqualTo(ViewSize));
        }

        /// <summary>
        /// Verifies an exception from the rendering code reaches the caller, and the window is gone even then.
        /// </summary>
        [Test]
        public void RunPassesOnAnExceptionAndLeavesNoWindow()
        {
            int windowsBefore = CountContainerWindows();
            InvalidOperationException failure = new InvalidOperationException("render failed");

            InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
                () => UndisplayedViewPaint.Run(ViewSize, () => throw failure));

            Assert.That(thrown, Is.SameAs(failure));
            Assert.That(CountContainerWindows(), Is.EqualTo(windowsBefore));
        }

        /// <summary>
        /// Verifies a finished paint leaves no window and does not change which Editor window has the focus.
        /// </summary>
        [Test]
        public void RunLeavesNoWindowAndKeepsTheFocusedWindow()
        {
            int windowsBefore = CountContainerWindows();
            EditorWindow focusedBefore = EditorWindow.focusedWindow;

            UndisplayedViewPaint.Run(ViewSize, () => { });

            Assert.That(CountContainerWindows(), Is.EqualTo(windowsBefore));
            Assert.That(EditorWindow.focusedWindow, Is.SameAs(focusedBefore));
        }

        /// <summary>
        /// Verifies a size without a positive width and height is rejected before anything renders.
        /// </summary>
        [TestCase(0, 200)]
        [TestCase(320, -1)]
        public void RunRejectsASizeThatIsNotPositive(int width, int height)
        {
            bool rendered = false;

            Assert.Throws<ArgumentOutOfRangeException>(
                () => UndisplayedViewPaint.Run(new Vector2Int(width, height), () => rendered = true));

            Assert.That(rendered, Is.False);
        }

        private static int CountContainerWindows()
        {
            return Resources.FindObjectsOfTypeAll(typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.ContainerWindow")).Length;
        }
    }
}
