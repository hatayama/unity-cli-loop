using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Verifies an Editor without a Play Mode view puts Screen and the cameras back at the windowless size when a
    /// Game view that closes during Play Mode leaves its own size behind: macOS and Linux Editors, and Windows batch
    /// Editors.
    /// </summary>
    public class WindowlessPlayModeViewSizeKeeperTests
    {
        // Why wait at all: Screen takes a new size on a later frame, so both the stale size and the reset show up
        // only after a frame each.
        private const int MaxFramesToWait = 10;

        // Why two: the keeper learns that the Game view is open only on an Editor tick, and Editor ticks and frames
        // are not promised to alternate. Once this test's own handler has run on two ticks, the keeper's handler has
        // run on at least one of them while the view was open, whichever handler runs first in a tick.
        private const int EditorTicksToWaitWhileOpen = 2;

        // Why this window size: its render area differs from the windowless 640x480 on any display, so the size the
        // window leaves behind cannot be mistaken for a reset.
        private const float GameViewWidth = 500f;
        private const float GameViewHeight = 420f;

        private GameObject _cameraObject;
        private EditorWindow _openedGameView;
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
                Assert.Ignore("Only macOS and Linux Editors and Windows batch Editors, each with a graphics device and no Play Mode view, keep the windowless size.");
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

            if (_openedGameView != null)
            {
                _openedGameView.Close();
                _openedGameView = null;
            }

            // Why stop here: TearDown also runs after SetUp ignored the test, and there no path to set the size is safe.
            if (!_leftStaleSize)
            {
                return;
            }

            _leftStaleSize = false;
            // Why restore: when the reset under test is broken, the stale size would stay for every later test.
            WindowlessPlayModeViewSize.ApplyForCurrentEditor(OffscreenGameRender.GetRenderSize());
        }

        /// <summary>
        /// Verifies the size a Game view leaves behind when it closes during Play Mode is replaced by the windowless
        /// size within a few frames, both in Screen and in a camera's pixel size.
        /// </summary>
        [UnityTest]
        public IEnumerator StaleSizeDuringPlayMode_IsReplacedByWindowlessSize()
        {
            Vector2Int windowlessSize = OffscreenGameRender.GetRenderSize();
            _cameraObject = new GameObject("WindowlessSizeProbe", typeof(Camera));
            Camera camera = _cameraObject.GetComponent<Camera>();

            _leftStaleSize = true;
            StaleSizeProbe probe = new StaleSizeProbe(windowlessSize);
            yield return OpenAndCloseGameView(probe);

            for (int frame = 0; frame < MaxFramesToWait; frame++)
            {
                yield return null;
                probe.Observe();
                if (probe.SawStaleScreen && probe.LastScreenSize == windowlessSize)
                {
                    break;
                }
            }

            // Why check the stale size arrived: without it the test would pass even when nothing reached Screen.
            Assert.That(probe.SawStaleScreen, Is.True, "a stale size must reach Screen, or this test proves nothing");
            Assert.That(new Vector2Int(Screen.width, Screen.height), Is.EqualTo(windowlessSize));
            Assert.That(new Vector2Int(camera.pixelWidth, camera.pixelHeight), Is.EqualTo(windowlessSize));
        }

        // Why a real Game view: the size is reset when the last Play Mode view closes, so only a view that opens and
        // closes leaves the stale size the way users meet it.
        // Why observe while it is open: the reset runs on the first Editor tick after the close, which can come before
        // the next frame, so the stale size may never be seen after the close.
        private IEnumerator OpenAndCloseGameView(StaleSizeProbe probe)
        {
            int editorTicksWhileOpen = 0;
            EditorApplication.CallbackFunction countEditorTick = () => editorTicksWhileOpen++;
            _openedGameView = PlayModeViewSwitchBridge.OpenView(PlayModeViewKind.GameView);
            _openedGameView.position = new Rect(0f, 0f, GameViewWidth, GameViewHeight);
            EditorApplication.update += countEditorTick;
            try
            {
                for (int frame = 0; frame < MaxFramesToWait; frame++)
                {
                    if (probe.SawStaleScreen && editorTicksWhileOpen >= EditorTicksToWaitWhileOpen)
                    {
                        break;
                    }

                    yield return null;
                    probe.Observe();
                }
            }
            finally
            {
                EditorApplication.update -= countEditorTick;
            }

            // Why check the ticks: a view the keeper never saw open cannot count as closing, so the test would fail
            // for a reason other than the reset.
            Assert.That(
                editorTicksWhileOpen,
                Is.GreaterThanOrEqualTo(EditorTicksToWaitWhileOpen),
                "the keeper must see the Game view open before it closes, or this test proves nothing");
            _openedGameView.Close();
            _openedGameView = null;
        }

        /// <summary>
        /// Remembers whether Screen, read inside the frame loop, ever reported a size other than the windowless one.
        /// </summary>
        private sealed class StaleSizeProbe
        {
            private readonly Vector2Int _windowlessSize;

            internal StaleSizeProbe(Vector2Int windowlessSize)
            {
                _windowlessSize = windowlessSize;
            }

            internal bool SawStaleScreen { get; private set; }

            internal Vector2Int LastScreenSize { get; private set; }

            internal void Observe()
            {
                LastScreenSize = new Vector2Int(Screen.width, Screen.height);
                SawStaleScreen |= LastScreenSize != _windowlessSize;
            }
        }
    }
}
