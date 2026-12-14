using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Verifies a batch Editor without a Play Mode view puts Screen and the cameras back at the windowless size when
    /// another size was left behind during Play Mode, as a Game window that closes does.
    /// </summary>
    public class WindowlessPlayModeViewSizeKeeperTests
    {
        // Why wait at all: Screen takes a new size on a later frame, so both the stale size and the reset show up
        // only after a frame each.
        private const int MaxFramesToWait = 10;

        private GameObject _cameraObject;
        private bool _leftStaleSize;

        [SetUp]
        public void SetUp()
        {
            if (!WindowlessPlayModeViewSize.IsKeptHere(
                    UnityEngine.Application.isBatchMode,
                    UnityEngine.Application.platform,
                    PlayModeViewSwitchBridge.GetMainViewKind(),
                    SystemInfo.graphicsDeviceType))
            {
                Assert.Ignore("Only macOS and Linux batch Editors with a graphics device and no Play Mode view keep the windowless size.");
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (_cameraObject != null)
            {
                UnityEngine.Object.Destroy(_cameraObject);
                _cameraObject = null;
            }

            // Why stop here: TearDown also runs after SetUp ignored the test, and on Windows the restore below would
            // open the windowless view that has crashed the Editor there.
            if (!_leftStaleSize)
            {
                return;
            }

            _leftStaleSize = false;
            // Why restore: when the reset under test is broken, the stale size would stay for every later test.
            Vector2Int windowlessSize = OffscreenGameRender.GetRenderSize();
            PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(windowlessSize);
            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(OffscreenGameRender.RenderedDisplayIndex, windowlessSize);
        }

        /// <summary>
        /// Verifies a stale size left behind during Play Mode is replaced by the windowless size within a few frames,
        /// both in Screen and in a camera's pixel size.
        /// </summary>
        [UnityTest]
        public IEnumerator StaleSizeDuringPlayMode_IsReplacedByWindowlessSize()
        {
            Vector2Int windowlessSize = OffscreenGameRender.GetRenderSize();
            Vector2Int staleSize = PickSizeOtherThan(windowlessSize);
            _cameraObject = new GameObject("WindowlessSizeProbe", typeof(Camera));
            Camera camera = _cameraObject.GetComponent<Camera>();

            _leftStaleSize = true;
            PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(staleSize);
            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(OffscreenGameRender.RenderedDisplayIndex, staleSize);

            bool sawStaleScreen = false;
            for (int frame = 0; frame < MaxFramesToWait; frame++)
            {
                yield return null;
                Vector2Int screenSize = new Vector2Int(Screen.width, Screen.height);
                sawStaleScreen |= screenSize == staleSize;
                if (sawStaleScreen && screenSize == windowlessSize)
                {
                    break;
                }
            }

            // Why check the stale size arrived: without it the test would pass even when nothing reached Screen.
            Assert.That(sawStaleScreen, Is.True, "the stale size must reach Screen, or this test proves nothing");
            Assert.That(new Vector2Int(Screen.width, Screen.height), Is.EqualTo(windowlessSize));
            Assert.That(new Vector2Int(camera.pixelWidth, camera.pixelHeight), Is.EqualTo(windowlessSize));
        }

        // Why two candidates: the stale size has to differ from the windowless size, or nothing is left behind.
        private static Vector2Int PickSizeOtherThan(Vector2Int windowlessSize)
        {
            Vector2Int firstChoice = new Vector2Int(320, 200);
            if (windowlessSize != firstChoice)
            {
                return firstChoice;
            }

            return new Vector2Int(336, 210);
        }
    }
}
