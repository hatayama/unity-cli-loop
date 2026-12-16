using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the display render size can be set without any Editor window, which the windowless captures of
    /// macOS and Linux batch Editors rely on.
    /// </summary>
    [TestFixture]
    public class PlayModeDisplaySizeBridgeTests
    {
        private const int DisplayIndex = 0;
        private const string GuiViewTypeName = "UnityEditor.GUIView";

        private GameObject _cameraObject;
        private Camera _camera;
        private Vector2Int _originalSize;

        [SetUp]
        public void SetUp()
        {
            // Why not on Windows: the package sets the size without a window only on macOS and Linux, and on Windows
            // a view opened and closed right before a render has crashed the Editor, so the view is never run there.
            if (UnityEngine.Application.platform == RuntimePlatform.WindowsEditor)
            {
                Assert.Ignore("The display size is set without a window on macOS and Linux only.");
            }

            // Why DontSave: the camera only reads the display size, so it must never be written into the open scene.
            // Why not hidden from the Hierarchy: Unity sizes such a camera by the Editor's screen instead of the
            // display's render size, so every assertion would read a value this bridge never sets.
            _cameraObject = EditorUtility.CreateGameObjectWithHideFlags(
                "DisplaySizeProbe",
                HideFlags.DontSave,
                typeof(Camera));
            _camera = _cameraObject.GetComponent<Camera>();
            _originalSize = ReadCameraSize();
        }

        [TearDown]
        public void TearDown()
        {
            // Why stop here: SetUp ignored the test before it created anything.
            if (_cameraObject == null)
            {
                return;
            }

            // Why destroy first: when the restore below throws, the probe camera must not stay behind and render
            // into later tests and the Game view.
            UnityEngine.Object.DestroyImmediate(_cameraObject);
            _cameraObject = null;

            // Why restore: the display size is shared by the whole Editor, so a Game view or a later test would
            // otherwise inherit the size a test set.
            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(DisplayIndex, _originalSize);
        }

        /// <summary>
        /// Verifies a camera without a target texture takes its pixel size from the size set without a window.
        /// </summary>
        [Test]
        public void SetDisplaySizeWithoutWindow_SetsCameraPixelSize()
        {
            Vector2Int requestedSize = PickSizeOtherThan(_originalSize);

            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(DisplayIndex, requestedSize);

            Assert.That(ReadCameraSize(), Is.EqualTo(requestedSize));
        }

        /// <summary>
        /// Verifies a call leaves no view behind, because a recording makes one call per frame.
        /// </summary>
        [Test]
        public void SetDisplaySizeWithoutWindow_LeavesNoViewBehind()
        {
            Type viewType = typeof(EditorWindow).Assembly.GetType(GuiViewTypeName);
            Assert.That(viewType, Is.Not.Null, "Unity's view type must exist for the count to mean anything");
            int viewCountBefore = Resources.FindObjectsOfTypeAll(viewType).Length;

            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(DisplayIndex, PickSizeOtherThan(_originalSize));

            Assert.That(Resources.FindObjectsOfTypeAll(viewType).Length, Is.EqualTo(viewCountBefore));
        }

        /// <summary>
        /// Verifies display indexes below zero and past Unity's last display are both rejected.
        /// </summary>
        [Test]
        public void SetDisplaySizeWithoutWindow_RejectsDisplayIndexOutOfRange()
        {
            Vector2Int requestedSize = PickSizeOtherThan(_originalSize);

            Assert.Throws<ArgumentOutOfRangeException>(
                () => PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(-1, requestedSize));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(8, requestedSize));
        }

        /// <summary>
        /// Verifies a zero width and a zero height are both rejected, and the size stays.
        /// </summary>
        [Test]
        public void SetDisplaySizeWithoutWindow_RejectsSizeThatIsNotPositive()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(DisplayIndex, new Vector2Int(0, 480)));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(DisplayIndex, new Vector2Int(640, 0)));
            Assert.That(ReadCameraSize(), Is.EqualTo(_originalSize));
        }

        private Vector2Int ReadCameraSize()
        {
            return new Vector2Int(_camera.pixelWidth, _camera.pixelHeight);
        }

        // Why two candidates: the request has to differ from the current size, or the test passes without any change.
        private static Vector2Int PickSizeOtherThan(Vector2Int currentSize)
        {
            Vector2Int firstChoice = new Vector2Int(320, 200);
            if (currentSize != firstChoice)
            {
                return firstChoice;
            }

            return new Vector2Int(336, 210);
        }
    }
}
