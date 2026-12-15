using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps a batch Editor without a Play Mode view that way when Play Mode resumes from a pause.
    /// </summary>
    // Why it exists: in a batch Editor Unity skips its window layout when Play Mode starts, but not when it resumes.
    // With the default preference that layout opens a Game view, so every pause left a window behind, and captures,
    // Screen, and input coordinates took that window's size instead of the windowless one.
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
