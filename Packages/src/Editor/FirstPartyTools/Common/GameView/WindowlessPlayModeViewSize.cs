using System;

using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps an Editor whose Play Mode has no Play Mode view at the windowless size, so that Screen, camera pixel
    /// sizes, captures, and input coordinates all agree on it: every Editor, GUI or batch, with or without a graphics
    /// device.
    /// </summary>
    // Why it exists: a Play Mode view writes the size Screen reports and display 1's render size, and nothing resets
    // either when the last view closes. An Editor whose Game view closed kept that view's size, so UI was laid out
    // for a screen that no capture or input used.
    internal static class WindowlessPlayModeViewSize
    {
        // Why one instance: the size is reset when the last Play Mode view closes, and only the view seen before tells
        // that a view was there.
        private static readonly ViewCloseTracker ViewCloses = new ViewCloseTracker();

        // Why by version: in a batch Editor without a graphics device, Unity 6000.3 and later give Play Mode the sizes
        // written without a window, while 2022.3 through 6000.2 keep it at 640x480 and ignore them.
#if UNITY_6000_3_OR_NEWER
        private const bool UnityTakesSizeWithoutGraphicsDevice = true;
#else
        private const bool UnityTakesSizeWithoutGraphicsDevice = false;
#endif

        /// <summary>
        /// Starts keeping the size. Called once per domain load, at Editor startup.
        /// </summary>
        internal static void InitializeForEditorStartup()
        {
            EditorApplication.update -= OnUpdate;
            EditorApplication.update += OnUpdate;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            // Why start tracking views at every domain load: a domain reload, such as one on entering Play Mode,
            // replaces the tracker, and a Game view still open must count when it closes before the first Play Mode
            // tick. Play Mode views are registered again by the time this runs.
            ViewCloses.StartFrom(PlayModeViewSwitchBridge.GetMainViewKind());
        }

        /// <summary>
        /// True for the Editors that keep the windowless size themselves: every Editor, GUI or batch, with no Play Mode
        /// view. A batch Editor without a graphics device is one of them: no camera renders there, but Screen, camera
        /// pixel rects, UI layout, and input coordinates still need a size, and Unity 6000.3 leaves them 0 pixels wide.
        /// Unity versions that keep such an Editor at their own size ignore the size written there, which costs nothing.
        /// Why not with a Play Mode view: that view writes both sizes itself, and its size is the one the user chose.
        /// </summary>
        internal static bool IsKeptHere(PlayModeViewKind currentView)
        {
            return currentView == PlayModeViewKind.None;
        }

        /// <summary>
        /// Chooses when the given Editor resets the size on entering Play Mode: on leaving Edit Mode in a batch
        /// Editor, so scripts that read Screen in Awake or Start already see the windowless size; once Play Mode has
        /// started in a GUI Editor.
        /// Why later in a GUI Editor: Unity may open a Game view while entering Play Mode (its default preference),
        /// and a reset before that would hand Awake and Start a size that this view replaces a frame later.
        /// </summary>
        internal static PlayModeStateChange ChoosePlayModeEntryReset(bool isBatchMode)
        {
            if (isBatchMode)
            {
                return PlayModeStateChange.ExitingEditMode;
            }

            return PlayModeStateChange.EnteredPlayMode;
        }

        /// <summary>
        /// True when a Play Mode view of any kind was there at the previous tick and none is there now.
        /// </summary>
        internal static bool HasPlayModeViewClosed(PlayModeViewKind previousView, PlayModeViewKind currentView)
        {
            return previousView != PlayModeViewKind.None && currentView == PlayModeViewKind.None;
        }

        /// <summary>
        /// True for the Editors that take another windowless size than Unity's own: batch Editors with a graphics
        /// device, and those without one where Unity gives Play Mode the size written there.
        /// Why not GUI: there a size change opens the Game view the person works with, so no size applies without one.
        /// Why not without a device where Unity keeps its own size: the size would be reported but never reach Play
        /// Mode, and the other way to a size, opening a Game view, fails with Unity errors there.
        /// </summary>
        /// <param name="takesSizeWithoutGraphicsDevice">Whether this Unity version gives Play Mode the size written
        /// without a window when there is no graphics device</param>
        internal static bool IsSettable(bool isBatchMode, GraphicsDeviceType graphicsDevice, bool takesSizeWithoutGraphicsDevice)
        {
            if (!isBatchMode)
            {
                return false;
            }

            return graphicsDevice != GraphicsDeviceType.Null || takesSizeWithoutGraphicsDevice;
        }

        /// <summary>
        /// <see cref="IsSettable"/> for the current Editor.
        /// </summary>
        internal static bool IsSettableInCurrentEditor()
        {
            return IsSettable(Application.isBatchMode, SystemInfo.graphicsDeviceType, UnityTakesSizeWithoutGraphicsDevice);
        }

        /// <summary>
        /// Makes size the windowless size of the current Editor until <see cref="ResetForCurrentEditor"/> or until the
        /// Editor quits. Must run on the editor main thread, in an Editor that <see cref="IsSettableInCurrentEditor"/>,
        /// with no Play Mode view open; throws otherwise. Screen takes the size on the next frame, so while Play Mode is paused it
        /// keeps the old one until a step or a resume.
        /// </summary>
        internal static void SetForCurrentEditor(Vector2Int size)
        {
            if (!IsSettableInCurrentEditor())
            {
                throw new InvalidOperationException(
                    "Only a batch Editor takes another windowless size, and without a graphics device only on Unity 6000.3 and later.");
            }

            if (PlayModeViewSwitchBridge.GetMainViewKind() != PlayModeViewKind.None)
            {
                throw new InvalidOperationException("An open Play Mode view decides the size, so the windowless size must not be set.");
            }

            // Why apply first: a size that could not be applied must not come back on the next Play Mode entry.
            ApplyForCurrentEditor(size);
            WindowlessSizeSetting.Save(size);
        }

        /// <summary>
        /// Puts the windowless size of the current Editor back at Unity's own. With a Play Mode view open it only
        /// forgets the size that was set; that view keeps deciding the size until it closes.
        /// </summary>
        internal static void ResetForCurrentEditor()
        {
            if (IsKeptInCurrentEditor(PlayModeViewSwitchBridge.GetMainViewKind()))
            {
                // Why ask Unity itself here: every other reader still answers the size that is being reset.
                // Why apply before forgetting it: if applying fails, the tools must keep using the size that Screen
                // and the cameras still have.
                Vector2 unitySize = Handles.GetMainGameViewSize();
                ApplyForCurrentEditor(new Vector2Int(Mathf.RoundToInt(unitySize.x), Mathf.RoundToInt(unitySize.y)));
            }

            WindowlessSizeSetting.Clear();
        }

        /// <summary>
        /// The size set by <see cref="SetForCurrentEditor"/>, or null when none is set or it is not in effect because
        /// a Play Mode view decides the size.
        /// </summary>
        internal static Vector2Int? FindSetSizeInEffect()
        {
            Vector2Int? size = WindowlessSizeSetting.Read();
            if (!size.HasValue || !IsKeptInCurrentEditor(PlayModeViewSwitchBridge.GetMainViewKind()))
            {
                return null;
            }

            return size;
        }

        private static bool IsKeptInCurrentEditor(PlayModeViewKind currentView)
        {
            return IsKeptHere(currentView);
        }

        /// <summary>
        /// Sets Screen's main size and display 1's render size to size in the current Editor, the way it keeps them, and
        /// makes Unity forget a closed view, whose size UI Toolkit panels would keep otherwise.
        /// Must run on the editor main thread.
        /// </summary>
        internal static void ApplyForCurrentEditor(Vector2Int size)
        {
            PlayModeDisplaySizeBridge.SetMainPlayModeViewSizeWithoutWindow(size);
            MakeFirstCamera();
            PlayModeDisplaySizeBridge.SetDisplaySizeWithoutWindow(OffscreenGameRender.RenderedDisplayIndex, size);

            PlayModeViewSwitchBridge.ForgetClosedMainView();
        }

        // Makes sure this Editor has made its first camera, at which Unity 2022.3 puts display 1's render size back to its
        // own. Unity 6000.0 and later keep the size that was written.
        // Why: a batch Editor makes no camera itself, so in a game that starts from a scene without one, the first
        // camera threw away the size written before it: cameras and UI stayed at 640x480 while Screen and captures
        // had the size that was set.
        // Why on every call: nothing tells whether the Editor has made one, and another one changes nothing.
        // Why not hidden from the Hierarchy: Unity does not take such a camera for the first one.
        private static void MakeFirstCamera()
        {
            GameObject cameraObject = EditorUtility.CreateGameObjectWithHideFlags(
                "UnityCliLoopFirstCamera",
                HideFlags.DontSave,
                typeof(Camera));
            UnityEngine.Object.DestroyImmediate(cameraObject);
        }

        // Why on entering Play Mode: a view closed in Edit Mode left its size behind, and no Play Mode tick sees that
        // close. Why every time and not only after a window closed: Edit Mode Screen is not a reliable reading of the
        // main size, and one reset per Play Mode entry costs next to nothing.
        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != ChoosePlayModeEntryReset(Application.isBatchMode))
            {
                return;
            }

            PlayModeViewKind currentView = PlayModeViewSwitchBridge.GetMainViewKind();
            // Why start tracking views here: without a domain reload on entering Play Mode the tracker still holds the
            // view of the last Play Mode session, and a view closed in Edit Mode since then would count as closing in
            // this one. Why from the view there now: one that closes before the next tick still counts.
            ViewCloses.StartFrom(currentView);
            if (!IsKeptInCurrentEditor(currentView))
            {
                return;
            }

            ApplyForCurrentEditor(OffscreenGameRender.GetRenderSize());
        }

        // Why every tick in Play Mode: a Game window can close at any point of a Play session, and Screen takes a new
        // size only on a later frame, so waiting for the next capture or input would leave that one misframed.
        // Why reset only on the tick the last view closes: every reset builds two
        // throwaway views, which is too much for every tick, and once set the sizes stay until a Play Mode view writes
        // them again.
        // Why not compare Screen with the windowless size instead: Screen read in an Editor tick reports the Editor
        // view that painted last, so with any other Editor window open, in a GUI or a batch Editor, the comparison
        // reset the size on many ticks. On Windows it even reports the windowless size while frames still use the
        // closed view's size.
        private static void OnUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                return;
            }

            PlayModeViewKind currentView = PlayModeViewSwitchBridge.GetMainViewKind();
            bool hasViewClosed = ViewCloses.ObserveClosed(currentView);
            if (!hasViewClosed || !IsKeptInCurrentEditor(currentView))
            {
                return;
            }

            ApplyForCurrentEditor(OffscreenGameRender.GetRenderSize());
        }

        /// <summary>
        /// Remembers the Play Mode view it was last shown, so that each call can tell whether that view has closed.
        /// </summary>
        internal sealed class ViewCloseTracker
        {
            private PlayModeViewKind _lastSeenView = PlayModeViewKind.None;

            /// <summary>
            /// Forgets the views shown before and starts from the given one.
            /// </summary>
            internal void StartFrom(PlayModeViewKind currentView)
            {
                _lastSeenView = currentView;
            }

            /// <summary>
            /// True when a view was there at the previous call, or at <see cref="StartFrom"/>, and none is there now.
            /// Remembers the given view for the next call.
            /// </summary>
            internal bool ObserveClosed(PlayModeViewKind currentView)
            {
                bool hasClosed = HasPlayModeViewClosed(_lastSeenView, currentView);
                _lastSeenView = currentView;
                return hasClosed;
            }
        }
    }
}
