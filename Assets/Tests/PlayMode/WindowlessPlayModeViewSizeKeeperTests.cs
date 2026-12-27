using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Verifies an Editor without a Play Mode view puts Screen and the cameras back at the windowless size when a
    /// Game view that closes during Play Mode leaves its own size behind, and that a windowless size set there is used
    /// until it is reset: every Editor with a graphics device, GUI or batch.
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

        // Why this size: its width is above and its height below the default, so a reader that mixes the two sizes
        // cannot pass.
        private static readonly Vector2Int SetSize = new Vector2Int(1000, 400);

        private GameObject _cameraObject;
        private GameObject _panelObject;
        private PanelSettings _panelSettings;
        private EditorWindow _openedGameView;
        private bool _leftStaleSize;
        private WindowlessSizeScope _sizeScope;

        [SetUp]
        public void SetUp()
        {
            if (!WindowlessPlayModeViewSize.IsKeptHere(PlayModeViewSwitchBridge.GetMainViewKind()))
            {
                Assert.Ignore("Only an Editor with no Play Mode view keeps the windowless size.");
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

            if (_panelObject != null)
            {
                UnityEngine.Object.Destroy(_panelObject);
                UnityEngine.Object.Destroy(_panelSettings);
                _panelObject = null;
                _panelSettings = null;
            }

            if (_openedGameView != null)
            {
                _openedGameView.Close();
                _openedGameView = null;
            }

            if (_sizeScope != null)
            {
                _sizeScope.Restore();
                _sizeScope = null;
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
        /// size within a few frames, in Screen, in a camera's pixel size, and in a UI Toolkit panel.
        /// </summary>
        [UnityTest]
        public IEnumerator StaleSizeDuringPlayMode_IsReplacedByWindowlessSize()
        {
            Vector2Int windowlessSize = OffscreenGameRender.GetRenderSize();
            CreateReaders();

            _leftStaleSize = true;
            StaleSizeProbe probe = new StaleSizeProbe(windowlessSize);
            yield return OpenAndCloseGameView(probe, () => { });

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
            yield return WaitForSize(windowlessSize);
            AssertEveryReaderSees(windowlessSize);
            // Why check this too: only newer Unity versions lay panels out for the closed view, so on the others the
            // panel size alone would not show that the view is still remembered.
            Assert.That(PlayModeViewSwitchBridge.ForgetClosedMainView(), Is.False, "the keeper must have forgotten the closed view");
        }

        /// <summary>
        /// Verifies a set windowless size reaches Screen, the cameras, captures, and input coordinates together, and
        /// that all of them return to Unity's own size after a reset.
        /// </summary>
        [UnityTest]
        public IEnumerator SetSize_IsUsedEverywhereUntilReset()
        {
            StartFromDefaultSize();
            Vector2Int defaultSize = OffscreenGameRender.GetRenderSize();
            Assert.That(defaultSize, Is.Not.EqualTo(SetSize), "the size under test must differ from the default");
            CreateReaders();
            int cameraCount = Camera.allCamerasCount;

            WindowlessPlayModeViewSize.SetForCurrentEditor(SetSize);
            Assert.That(Camera.allCamerasCount, Is.EqualTo(cameraCount), "a camera left behind would draw over the game");
            yield return WaitForSize(SetSize);
            AssertEveryReaderSees(SetSize);

            WindowlessPlayModeViewSize.ResetForCurrentEditor();
            yield return WaitForSize(defaultSize);
            AssertEveryReaderSees(defaultSize);
        }

        /// <summary>
        /// Verifies an open Game view decides the size and refuses another windowless one, and that the size set
        /// before it opened is back once it closes.
        /// </summary>
        [UnityTest]
        public IEnumerator SetSize_ReturnsAfterGameViewCloses()
        {
            StartFromDefaultSize();
            CreateReaders();
            WindowlessPlayModeViewSize.SetForCurrentEditor(SetSize);
            yield return WaitForSize(SetSize);

            StaleSizeProbe probe = new StaleSizeProbe(SetSize);
            yield return OpenAndCloseGameView(
                probe,
                () =>
                {
                    Assert.That(WindowlessPlayModeViewSize.FindSetSizeInEffect(), Is.Null);
                    Assert.Throws<System.InvalidOperationException>(
                        () => WindowlessPlayModeViewSize.SetForCurrentEditor(new Vector2Int(800, 600)));
                });
            Assert.That(probe.SawStaleScreen, Is.True, "the Game view's own size must reach Screen, or this test proves nothing");

            yield return WaitForSize(SetSize);
            AssertEveryReaderSees(SetSize);
        }

        private void StartFromDefaultSize()
        {
            if (!WindowlessSizeScope.IsAvailable())
            {
                Assert.Ignore("Only a batch Editor that takes another windowless size can run this test.");
            }

            _sizeScope = new WindowlessSizeScope();
        }

        private void CreateReaders()
        {
            _cameraObject = new GameObject("WindowlessSizeProbe", typeof(Camera));
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panelSettings.scale = 1f;
            _panelObject = new GameObject("WindowlessPanelProbe");
            // Why inactive at first: a document without panel settings logs a warning when it is enabled.
            _panelObject.SetActive(false);
            _panelObject.AddComponent<UIDocument>().panelSettings = _panelSettings;
            _panelObject.SetActive(true);
        }

        private IEnumerator WaitForSize(Vector2Int size)
        {
            for (int frame = 0; frame < MaxFramesToWait; frame++)
            {
                yield return null;
                if (new Vector2Int(Screen.width, Screen.height) == size && GetPanelSize() == size)
                {
                    yield break;
                }
            }
        }

        private Vector2 GetPanelSize()
        {
            return _panelObject.GetComponent<UIDocument>().rootVisualElement.panel.visualTree.layout.size;
        }

        private void AssertEveryReaderSees(Vector2Int size)
        {
            Camera camera = _cameraObject.GetComponent<Camera>();
            Assert.That(new Vector2Int(Screen.width, Screen.height), Is.EqualTo(size));
            Assert.That(new Vector2Int(camera.pixelWidth, camera.pixelHeight), Is.EqualTo(size));
            Assert.That(GetPanelSize(), Is.EqualTo((Vector2)size), "UI Toolkit panel");
            Assert.That(OffscreenGameRender.GetRenderSize(), Is.EqualTo(size));
            Assert.That(GameViewCoordinateUtility.GetMainGameViewSize(), Is.EqualTo((Vector2)size));
        }

        // Why a real Game view: the size is reset when the last Play Mode view closes, so only a view that opens and
        // closes leaves the stale size the way users meet it.
        // Why observe while it is open: the reset runs on the first Editor tick after the close, which can come before
        // the next frame, so the stale size may never be seen after the close.
        private IEnumerator OpenAndCloseGameView(StaleSizeProbe probe, System.Action checkWhileOpen)
        {
            // Why ignore and not open: without a graphics device Unity logs an error for every window it tries to
            // create, which fails the test, and game-view-mode refuses to open one there.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("A batch Editor without a graphics device cannot open a Game view.");
            }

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
            checkWhileOpen();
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
