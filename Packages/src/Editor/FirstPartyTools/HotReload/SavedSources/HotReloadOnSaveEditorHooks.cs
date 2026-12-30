using System;

using UnityEditor;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Takes reload on save one step further on every turn of the Editor.
    /// </summary>
    internal static class HotReloadOnSaveEditorHooks
    {
        /// <summary>
        /// Reads what is installed when a hook fires, as a test can have replaced it since.
        /// </summary>
        internal static Func<HotReloadOnSave> GetOnSave { get; set; }

        internal static void Initialize()
        {
            // Why unsubscribe first: Initialize runs once per domain, but a repeated registration
            // during tests must not stack handlers.
            EditorApplication.update -= TickOnUpdate;
            EditorApplication.update += TickOnUpdate;
            // Why the tick as well: work that ends while the Editor is in the background wakes it with
            // a tick, and its next update can be a tenth of a second away.
            EditorApplicationTickBridge.AddTickHandler(TickOnUpdate);
        }

        private static void TickOnUpdate()
        {
            GetOnSave().Tick();
        }
    }
}
