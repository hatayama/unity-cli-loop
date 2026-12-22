using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps a batch Editor without a Play Mode view that way when Play Mode resumes from a pause, or when a script
    /// releases a pause that is not there.
    /// </summary>
    // Why it exists: in a batch Editor Unity skips its window layout when Play Mode starts, but not when the pause is
    // released. With the default preference that layout opens a Game view, so captures, Screen, and input coordinates
    // took that window's size instead of the windowless one.
    internal static class BatchResumeGameViewGuard
    {
        /// <summary>
        /// Starts guarding. Called once per domain load, at Editor startup.
        /// </summary>
        internal static void InitializeForEditorStartup()
        {
            // Why this event and not the resume commands: scripts, pause points, and a compile resume Play Mode too.
            EditorApplication.pauseStateChanged -= OnPauseStateChanged;
            EditorApplication.pauseStateChanged += OnPauseStateChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        /// <summary>
        /// True when Unity must count its window layout as done from the start of Play Mode: in a batch Editor, where
        /// Unity skipped it.
        /// Why not wait for a pause: setting isPaused to false while nothing is paused runs the layout too, and raises
        /// no event.
        /// Why not in a GUI Editor: there Unity has laid out the windows itself.
        /// </summary>
        internal static bool CountsWindowLayoutAsDone(bool isBatchMode, PlayModeStateChange change)
        {
            return isBatchMode && change == PlayModeStateChange.EnteredPlayMode;
        }

        /// <summary>
        /// True when Unity must skip its window layout for this pause change: Play Mode resumes in a batch Editor that
        /// has no Play Mode view.
        /// Why not in a GUI Editor: there the preference to open a Game view on Play is the person's choice.
        /// Why not in Edit Mode: releasing the pause there lays out no window, so nothing would clear the mark.
        /// Why not with a Play Mode view: Unity opens no second one, and may lay out the one the user opened.
        /// </summary>
        internal static bool SkipsWindowLayout(
            bool isBatchMode,
            bool isPlaying,
            PauseState change,
            PlayModeViewKind currentView)
        {
            return isBatchMode
                && isPlaying
                && change == PauseState.Unpaused
                && currentView == PlayModeViewKind.None;
        }

        // Why whatever view is open: this is the state a GUI Editor is in during Play Mode, and Unity leaves it by itself
        // when Play Mode pauses or stops.
        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (CountsWindowLayoutAsDone(Application.isBatchMode, change))
            {
                PlayModeLayoutBridge.MarkLaidOutForPlayMode();
            }
        }

        // Why not on pausing: Unity clears the mark after it has raised the event for a pause, but reads it after it has
        // raised the event for a resume.
        private static void OnPauseStateChanged(PauseState change)
        {
            if (!SkipsWindowLayout(
                    Application.isBatchMode,
                    EditorApplication.isPlaying,
                    change,
                    PlayModeViewSwitchBridge.GetMainViewKind()))
            {
                return;
            }

            PlayModeLayoutBridge.MarkLaidOutForPlayMode();
        }
    }
}
