using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies rendering code runs inside the paint of a view that nobody sees, and leaves nothing behind.
    /// </summary>
    public sealed class OffscreenViewPaintTests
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

            RunInNewPaint(ViewSize, () =>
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

            RunInNewPaint(ViewSize, () => screenSize = new Vector2Int(Screen.width, Screen.height));

            Assert.That(screenSize, Is.EqualTo(ViewSize));
        }

        /// <summary>
        /// Verifies an exception from the rendering code reaches the caller, and the same paint still renders afterwards,
        /// so one failed frame does not end a recording.
        /// </summary>
        [Test]
        public void RunPassesOnAnExceptionAndStillRendersAfterwards()
        {
            InvalidOperationException failure = new InvalidOperationException("render failed");
            InvalidOperationException thrown;
            bool renderedAfterFailure = false;

            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                thrown = Assert.Throws<InvalidOperationException>(() => paint.Run(ViewSize, () => throw failure));
                paint.Run(ViewSize, () => renderedAfterFailure = true);
            }

            Assert.That(thrown, Is.SameAs(failure));
            Assert.That(renderedAfterFailure, Is.True);
        }

        /// <summary>
        /// Verifies renders through one paint share one window, which is what makes a recording as cheap per frame as
        /// before: a new window for every frame cost about ten times the render itself.
        /// </summary>
        [Test]
        public void RunTwiceUsesOneWindow()
        {
            UnityEngine.Object[] windowsBefore = FindContainerWindows();
            UnityEngine.Object[] windowsDuringFirst = null;
            UnityEngine.Object[] windowsDuringSecond = null;

            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                paint.Run(ViewSize, () => windowsDuringFirst = FindContainerWindows().Except(windowsBefore).ToArray());
                paint.Run(ViewSize, () => windowsDuringSecond = FindContainerWindows().Except(windowsBefore).ToArray());
            }

            Assert.That(windowsDuringFirst, Has.Length.EqualTo(1));
            Assert.That(windowsDuringSecond, Is.EqualTo(windowsDuringFirst));
        }

        /// <summary>
        /// Verifies each render through one paint gets the size it asked for, because the Game view size can change
        /// during a recording.
        /// </summary>
        [Test]
        public void RunGivesEachRenderItsOwnSize()
        {
            Vector2Int otherSize = new Vector2Int(400, 300);
            Vector2Int firstScreenSize = Vector2Int.zero;
            Vector2Int secondScreenSize = Vector2Int.zero;

            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                paint.Run(ViewSize, () => firstScreenSize = new Vector2Int(Screen.width, Screen.height));
                paint.Run(otherSize, () => secondScreenSize = new Vector2Int(Screen.width, Screen.height));
            }

            Assert.That(firstScreenSize, Is.EqualTo(ViewSize));
            Assert.That(secondScreenSize, Is.EqualTo(otherSize));
        }

        /// <summary>
        /// Verifies a paint that never renders creates no window, so holding one costs nothing until the first render.
        /// </summary>
        [Test]
        public void ConstructorCreatesNoWindow()
        {
            int windowsBefore = FindContainerWindows().Length;
            int windowsAfterConstruction;

            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                windowsAfterConstruction = FindContainerWindows().Length;
            }

            Assert.That(windowsAfterConstruction, Is.EqualTo(windowsBefore));
        }

        /// <summary>
        /// Verifies a paint refuses to render once it is disposed, instead of opening a window nobody would close.
        /// </summary>
        [Test]
        public void RunAfterDisposeThrows()
        {
            OffscreenViewPaint paint = new OffscreenViewPaint();
            paint.Run(ViewSize, () => { });
            paint.Dispose();
            int windowsAfterDispose = FindContainerWindows().Length;
            bool rendered = false;

            Assert.Throws<ObjectDisposedException>(() => paint.Run(ViewSize, () => rendered = true));

            Assert.That(rendered, Is.False);
            Assert.That(FindContainerWindows().Length, Is.EqualTo(windowsAfterDispose));
        }

        /// <summary>
        /// Verifies a disposed paint leaves no window and that rendering does not change which Editor window has the
        /// focus.
        /// </summary>
        [Test]
        public void DisposeLeavesNoWindowAndKeepsTheFocusedWindow()
        {
            int windowsBefore = FindContainerWindows().Length;
            EditorWindow focusedBefore = EditorWindow.focusedWindow;

            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                paint.Run(ViewSize, () => { });
                paint.Run(ViewSize, () => { });
            }

            Assert.That(FindContainerWindows().Length, Is.EqualTo(windowsBefore));
            Assert.That(EditorWindow.focusedWindow, Is.SameAs(focusedBefore));
        }

        /// <summary>
        /// Verifies disposing a paint leaves the caller's active render texture in place. Closing the window changed it
        /// on Linux Unity 2022.3 while a Game view was open, so this fails there without the restore.
        /// </summary>
        [Test]
        public void DisposeKeepsTheActiveRenderTexture()
        {
            RenderTexture callerTarget = RenderTexture.GetTemporary(8, 8, 0);
            RenderTexture previousActive = RenderTexture.active;
            OffscreenViewPaint paint = new OffscreenViewPaint();
            try
            {
                paint.Run(ViewSize, () => { });
                RenderTexture.active = callerTarget;

                paint.Dispose();

                Assert.That(RenderTexture.active, Is.SameAs(callerTarget));
            }
            finally
            {
                paint.Dispose();
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(callerTarget);
            }
        }

        /// <summary>
        /// Verifies the window stays tiny while the view paints in the requested size, because Linux shows the window.
        /// </summary>
        [Test]
        public void RunKeepsTheWindowTiny()
        {
            UnityEngine.Object[] windowsBefore = FindContainerWindows();
            Rect position = Rect.zero;

            RunInNewPaint(ViewSize, () =>
            {
                UnityEngine.Object window = FindContainerWindows().Except(windowsBefore).Single();
                position = (Rect)window.GetType().GetProperty("position").GetValue(window);
            });

            // Why not exactly one: Unity on Linux reports 10x10 for the window that X11 shows at 1x1.
            // Why 32: Linux showed the window at 32x32 when its view was attached too late.
            Assert.That(position.width, Is.LessThan(32f));
            Assert.That(position.height, Is.LessThan(32f));
        }

        /// <summary>
        /// Verifies a paint writes nothing to the EditorPrefs. Unity saves the position of a window there under the type
        /// name of its root view, and every project on the machine shares those preferences.
        /// </summary>
        [TestCase("x")]
        [TestCase("w")]
        [TestCase("z")]
        public void RunSavesNoWindowPosition(string positionKeySuffix)
        {
            string viewTypeName = null;

            RunInNewPaint(ViewSize, () => viewTypeName = FindViewTypeName());

            Assert.That(viewTypeName, Is.Not.Null);
            Assert.That(EditorPrefs.HasKey(viewTypeName + positionKeySuffix), Is.False);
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
                () => RunInNewPaint(new Vector2Int(width, height), () => rendered = true));

            Assert.That(rendered, Is.False);
        }

        private static void RunInNewPaint(Vector2Int pixelSize, Action render)
        {
            using (OffscreenViewPaint paint = new OffscreenViewPaint())
            {
                paint.Run(pixelSize, render);
            }
        }

        private static string FindViewTypeName()
        {
            Type viewType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GUIView");
            UnityEngine.Object view = Resources.FindObjectsOfTypeAll(viewType)
                .Single(candidate => candidate.GetType().Assembly == typeof(OffscreenViewPaint).Assembly);
            return view.GetType().ToString();
        }

        private static UnityEngine.Object[] FindContainerWindows()
        {
            return Resources.FindObjectsOfTypeAll(typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.ContainerWindow"));
        }
    }
}
