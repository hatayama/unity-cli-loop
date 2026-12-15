#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Gives a batch Editor the keyboard and mouse a GUI Editor has. Unity's Windows input backend gets both from
    /// the Editor window, and a batch Editor has none, so the Input System never discovers a device there.
    /// </summary>
    internal static class BatchEditorInputDevices
    {
        private const string LaunchedByUloopArgument = "-launchedByUloop";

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
            if (!ShouldProvisionAtStartup(
                    UnityEngine.Application.isBatchMode,
                    UnityEngine.Application.platform,
                    Environment.GetCommandLineArgs(),
                    AssetDatabase.IsAssetImportWorkerProcess()))
            {
                return;
            }

            EnsureKeyboardAndMouse(true);
        }

        /// <summary>
        /// Returns whether an Editor with these properties gets its devices at startup.
        /// </summary>
        internal static bool ShouldProvisionAtStartup(
            bool isBatchMode,
            RuntimePlatform platform,
            string[] commandLineArgs,
            bool isAssetImportWorker)
        {
            // Why Windows only: macOS and Linux batch Editors have native devices, so they are not touched at all.
            if (!isBatchMode || platform != RuntimePlatform.WindowsEditor)
            {
                return false;
            }

            // Why not in an import worker: it inherits the batch and launch arguments of the main Editor, but it
            // never runs games or tools.
            if (isAssetImportWorker)
            {
                return false;
            }

            // Why the launch flag: a batch Editor uloop did not start is usually a CI test or build run, and it
            // should keep the device list Unity gave it.
            return Array.IndexOf(commandLineArgs, LaunchedByUloopArgument) >= 0;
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

            // Why an exception and not only an assert: a tool must not go on and report success with no device.
            if (InputSystem.GetDevice<TDevice>() == null)
            {
                throw new InvalidOperationException(
                    $"The Input System did not keep the {typeof(TDevice).Name} uloop added.");
            }
        }
    }
}
#endif
