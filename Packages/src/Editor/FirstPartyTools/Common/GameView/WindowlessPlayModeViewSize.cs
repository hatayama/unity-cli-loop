using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps an Editor whose Play Mode has no Play Mode view at the windowless size, so that Screen, camera pixel
    /// sizes, captures, and input coordinates all agree on it: macOS and Linux Editors, and Windows batch Editors.
    /// </summary>
    // Why it exists: a Play Mode view writes the size Screen reports and display 1's render size, and nothing resets
    // either when the last view closes. An Editor whose Game view closed kept that view's size, so UI was laid out
    // for a screen that no capture or input used.
    internal static class WindowlessPlayModeViewSize
    {
        /// <summary>
        /// How an Editor that keeps the windowless size sets it.
        /// </summary>
        internal enum ResetPath
        {
            /// <summary>Through a view without a window, in macOS and Linux Editors.</summary>
            WithoutWindow,

            /// <summary>Through the hidden host window a Windows batch Editor already uses for captures.</summary>
            ThroughHostWindow,
        }

        // Why remember the view: a Windows batch Editor resets when its last Play Mode view closes, and only the view
        // seen at the previous tick tells that a view was there.
        private static PlayModeViewKind s_ViewAtPreviousTick = PlayModeViewKind.None;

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
        /// True for the Editors that keep the windowless size themselves: macOS and Linux Editors, GUI or batch, and
        /// Windows batch Editors, each with a graphics device and no Play Mode view.
        /// Why not a Windows GUI Editor: it has no hidden host window to set the size through, and a view without a
        /// window crashed a later render on Windows.
        /// Why not without a graphics device: no camera renders there, and neither path has ever run there.
        /// Why not with a Play Mode view: that view writes both sizes itself, and its size is the one the user chose.
        /// </summary>
        internal static bool IsKeptHere(
            bool isBatchMode,
            RuntimePlatform platform,
            PlayModeViewKind currentView,
            GraphicsDeviceType graphicsDevice)
        {
            if (platform == RuntimePlatform.WindowsEditor && !isBatchMode)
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
        /// Chooses how the given Editor sets the windowless size: through the hidden host window where captures
        /// already need one, through a view without a window elsewhere.
        /// </summary>
        internal static ResetPath ChooseResetPath(bool isBatchMode, RuntimePlatform platform)
        {
            if (OffscreenRenderHostWindow.IsRequired(isBatchMode, platform))
            {
                return ResetPath.ThroughHostWindow;
            }

            return ResetPath.WithoutWindow;
        }

        /// <summary>
        /// True when a Play Mode view of any kind was there at the previous tick and none is there now.
        /// </summary>
        internal static bool HasPlayModeViewClosed(PlayModeViewKind previousView, PlayModeViewKind currentView)
        {
            return previousView != PlayModeViewKind.None && currentView == PlayModeViewKind.None;
        }

        /// <summary>
        /// True for the Editors where resetting the Game view size closes the Game view that set-game-view-size
        /// opened, so the windowless size takes over: batch Editors that keep that size.
        /// Why not GUI: there the Game tab belongs to the person, and a reset never closes it.
        /// </summary>
        internal static bool ClosesOpenedWindowOnReset(
            bool isBatchMode,
            RuntimePlatform platform,
            GraphicsDeviceType graphicsDevice)
        {
            // Why ask with no view: that is the state closing the window leaves behind.
            return isBatchMode && IsKeptHere(isBatchMode, platform, PlayModeViewKind.None, graphicsDevice);
        }

        /// <summary>
        /// Sets Screen's main size and display 1's render size to size in the current Editor, the way it keeps them.
        /// Must run on the editor main thread, in an Editor where <see cref="IsKeptHere"/> holds for no view.
        /// </summary>
        internal static void ApplyForCurrentEditor(Vector2Int size)
        {
            if (ChooseResetPath(Application.isBatchMode, Application.platform) == ResetPath.ThroughHostWindow)
            {
                OffscreenRenderHostWindow.ApplyPlayModeViewSize(size);
                return;
            }

            PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(size);
            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(OffscreenGameRender.RenderedDisplayIndex, size);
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

            ApplyForCurrentEditor(OffscreenGameRender.GetRenderSize());
        }

        // Why every tick in Play Mode: a Game window can close at any point of a Play session, and Screen takes a new
        // size only on a later frame, so waiting for the next capture or input would leave that one misframed.
        private static void OnUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                return;
            }

            if (ChooseResetPath(Application.isBatchMode, Application.platform) == ResetPath.ThroughHostWindow)
            {
                ResetAfterViewCloses();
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

            ApplyForCurrentEditor(windowlessSize);
        }

        // Why not compare Screen here as macOS and Linux do: on Windows, Screen read outside the player loop already
        // reports the windowless size while the frames still lay out UI for the closed view's size, so the comparison
        // never sees the stale size.
        // Why only on the tick the view closes: the host window is hidden and painted for every reset, which is too
        // much for every tick, and once set the sizes stay until a Play Mode view writes them again.
        private static void ResetAfterViewCloses()
        {
            PlayModeViewKind currentView = PlayModeViewSwitchBridge.GetMainViewKind();
            bool hasViewClosed = HasPlayModeViewClosed(s_ViewAtPreviousTick, currentView);
            s_ViewAtPreviousTick = currentView;
            if (!hasViewClosed || !IsKeptHere(Application.isBatchMode, Application.platform, currentView, SystemInfo.graphicsDeviceType))
            {
                return;
            }

            ApplyForCurrentEditor(OffscreenGameRender.GetRenderSize());
        }

        private static bool IsKeptForCurrentEditor()
        {
            return IsKeptHere(
                Application.isBatchMode,
                Application.platform,
                PlayModeViewSwitchBridge.GetMainViewKind(),
                SystemInfo.graphicsDeviceType);
        }
    }
}
