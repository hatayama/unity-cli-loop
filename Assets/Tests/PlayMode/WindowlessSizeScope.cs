using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Lets a test change the windowless size of a batch Editor. Starts the test at Unity's own size, and Restore puts
    /// back the size that was set before it.
    /// </summary>
    // Why put it back: a set size lasts for the Editor session, so every later test would run at this test's size, and
    // the size someone set before running the tests would be lost.
    internal sealed class WindowlessSizeScope
    {
        private readonly Vector2Int? _sizeSetBefore;

        /// <summary>
        /// Precondition: <see cref="IsAvailable"/>.
        /// </summary>
        internal WindowlessSizeScope()
        {
            _sizeSetBefore = WindowlessPlayModeViewSize.FindSetSizeInEffect();
            WindowlessPlayModeViewSize.ResetForCurrentEditor();
        }

        /// <summary>
        /// True in a batch Editor with a graphics device while no Play Mode view is open.
        /// </summary>
        internal static bool IsAvailable()
        {
            return PlayModeViewSwitchBridge.GetMainViewKind() == PlayModeViewKind.None
                && WindowlessPlayModeViewSize.IsSettable(
                    UnityEngine.Application.isBatchMode,
                    UnityEngine.Application.platform,
                    SystemInfo.graphicsDeviceType);
        }

        /// <summary>
        /// Precondition: no Play Mode view is open.
        /// </summary>
        internal void Restore()
        {
            WindowlessPlayModeViewSize.ResetForCurrentEditor();
            if (_sizeSetBefore.HasValue)
            {
                WindowlessPlayModeViewSize.SetForCurrentEditor(_sizeSetBefore.Value);
            }
        }
    }
}
