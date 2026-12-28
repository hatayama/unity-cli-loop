#nullable enable
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tells tools that drive the Input System whether Active Input Handling enables it, and what to answer when it does not.
    /// </summary>
    internal static class ActiveInputHandlingRequirement
    {
        // Why the define and not the saved setting: Unity derives the define from Active Input Handling, and the
        // game's own scripts are compiled with it.
#if ENABLE_INPUT_SYSTEM
        internal const bool IsInputSystemEnabled = true;
#else
        internal const bool IsInputSystemEnabled = false;
#endif

        internal static string Format(string toolName)
        {
            Debug.Assert(!string.IsNullOrEmpty(toolName), "toolName must identify the CLI tool.");
            return $"{toolName} sends input through the Input System, but Active Input Handling in Player Settings is 'Input Manager (Old)', and the old Input class never sees that input. "
                + "Set Active Input Handling to 'Input System Package (New)' or 'Both', restart the Editor, and read input through the Input System in the game. "
                + "To click UI without changing the setting, use simulate-mouse-ui.";
        }
    }
}
