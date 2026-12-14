using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps a macOS or Linux Editor whose Play Mode has no Play Mode view at the windowless size, so that Screen,
    /// camera pixel sizes, captures, and input coordinates all agree on it.
    /// </summary>
    // Why it exists: a Play Mode view writes the size Screen reports and display 1's render size, and nothing resets
    // either when the last view closes. An Editor whose Game view closed kept that view's size, so UI was laid out
    // for a screen that no capture or input used.
    internal static class WindowlessPlayModeViewSize
    {
        /// <summary>
        /// Starts keeping the size. Called once per domain load, at Editor startup.
        /// </summary>
        internal static void InitializeForEditorStartup()
        {
            EditorApplication.update -= OnUpdate;
            EditorApplication.update += OnUpdate;
            // Why the reset on entering Play Mode is batch only: a GUI Editor may open a Game view as Play Mode starts
            // (Unity's default preference), and a reset before Play would hand Awake and Start a size that this view
            // replaces a frame later.
            if (!Application.isBatchMode)
            {
                return;
            }

            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        /// <summary>
        /// True for the Editors that keep the windowless size themselves: macOS and Linux Editors, GUI or batch, with
        /// a graphics device and no Play Mode view.
        /// Why not Windows: the size is set through a view without a window, and on Windows such a view crashed a
        /// later render.
        /// Why not without a graphics device: no camera renders there, and the view without a window has never run there.
        /// Why not with a Play Mode view: that view writes both sizes itself, and its size is the one the user chose.
        /// </summary>
        internal static bool IsKeptHere(
            RuntimePlatform platform,
            PlayModeViewKind currentView,
            GraphicsDeviceType graphicsDevice)
        {
            if (platform == RuntimePlatform.WindowsEditor)
            {
                return false;
            }

            if (currentView != PlayModeViewKind.None)
            {
                return false;
            }

            return graphicsDevice != GraphicsDeviceType.Null;
        }

        /// <summary>
        /// True for the Editors where resetting the Game view size closes the Game view that set-game-view-size
        /// opened, so the windowless size takes over: macOS and Linux batch Editors that keep that size.
        /// Why not GUI: there the Game tab belongs to the person, and a reset never closes it.
        /// </summary>
        internal static bool ClosesOpenedWindowOnReset(
            bool isBatchMode,
            RuntimePlatform platform,
            GraphicsDeviceType graphicsDevice)
        {
            // Why ask with no view: that is the state closing the window leaves behind.
            return isBatchMode && IsKeptHere(platform, PlayModeViewKind.None, graphicsDevice);
        }

        // Why before Play Mode starts: a size set in Edit Mode is what Screen reports from the first Play Mode frame,
        // so scripts that read Screen in Awake or Start see the windowless size too.
        // Why every time and not only after a window closed: Edit Mode Screen is not a reliable reading of the main
        // size, and one reset per Play Mode entry costs next to nothing.
        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode || !IsKeptForCurrentEditor())
            {
                return;
            }

            Reset(OffscreenGameRender.GetRenderSize());
        }

        // Why every tick in Play Mode: a Game window can close at any point of a Play session, and Screen takes a new
        // size only on a later frame, so waiting for the next capture or input would leave that one misframed.
        private static void OnUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                return;
            }

            Vector2Int windowlessSize = OffscreenGameRender.GetRenderSize();
            Vector2Int screenSize = new Vector2Int(Screen.width, Screen.height);
            // Why compare first: this runs on every Editor tick in Play Mode, and it is the cheapest check. With no Play
            // Mode view the sizes match on almost every tick once they are kept. With a Game view open they can
            // differ, and the view lookup below then runs each tick, at the cost of one read of the main view.
            if (screenSize == windowlessSize || !IsKeptForCurrentEditor())
            {
                return;
            }

            Reset(windowlessSize);
        }

        private static bool IsKeptForCurrentEditor()
        {
            return IsKeptHere(
                Application.platform,
                PlayModeViewSwitchBridge.GetMainViewKind(),
                SystemInfo.graphicsDeviceType);
        }

        private static void Reset(Vector2Int windowlessSize)
        {
            PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(windowlessSize);
            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(OffscreenGameRender.RenderedDisplayIndex, windowlessSize);
        }
    }
}
