#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using UnityEngine;
using UnityEngine.InputSystem;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Gives a batch Editor the keyboard and mouse a GUI Editor has. Unity's Windows input backend gets both from
    /// the Editor window, and a batch Editor has none, so the Input System never discovers a device there.
    /// </summary>
    internal static class BatchEditorInputDevices
    {
        /// <summary>
        /// Adds the missing devices while the Editor starts, before a game's Awake or Start can cache
        /// Keyboard.current or Mouse.current.
        /// </summary>
        // Why not deferred: the Input System's own static constructor has already restored the devices saved before
        // a domain reload and received the native ones, so there is nothing to wait for, and some Editor sessions
        // never run a delayed call.
        // Why no Play Mode hook: devices survive entering and leaving Play Mode, and a domain reload on entry
        // restores them before the scene's Awake.
        internal static void InitializeForEditorStartup()
        {
            if (!ShouldProvisionAtStartup(UnityEngine.Application.platform, UloopBatchEditor.IsThisProcess()))
            {
                return;
            }

            EnsureKeyboardAndMouse(true);
        }

        /// <summary>
        /// Returns whether an Editor with these properties gets its devices at startup.
        /// </summary>
        // Why only an Editor uloop launched: any other batch Editor is usually a CI test or build run, and it should
        // keep the device list Unity gave it.
        // Why Windows only: macOS and Linux batch Editors have native devices, so they are not touched at all.
        internal static bool ShouldProvisionAtStartup(RuntimePlatform platform, bool isUloopBatchEditor)
        {
            return isUloopBatchEditor && platform == RuntimePlatform.WindowsEditor;
        }

        /// <summary>
        /// Adds a keyboard and a mouse if the batch Editor lacks them, on any platform and however it was launched.
        /// Does nothing in a GUI Editor. Input tools call this before they read the current devices.
        /// </summary>
        internal static void EnsureKeyboardAndMouse(bool isBatchMode)
        {
            if (!isBatchMode)
            {
                return;
            }

            EnsureDevice<Keyboard>();
            EnsureDevice<Mouse>();
        }

        private static void EnsureDevice<TDevice>() where TDevice : InputDevice
        {
            if (InputSystem.GetDevice<TDevice>() != null)
            {
                return;
            }

            InputSystem.AddDevice<TDevice>();
        }
    }
}
#endif
