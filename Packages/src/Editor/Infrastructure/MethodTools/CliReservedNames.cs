using System;
using System.Collections.Generic;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// The names that uloop itself uses. A tool or an option with such a name could not be reached, or would be mixed up
    /// with a tool of the package.
    /// </summary>
    internal static class CliReservedNames
    {
        // A Go test keeps this list equal to NativeCommands in cli/common/clicore/command_registry.go.
        private static readonly HashSet<string> Commands = new(StringComparer.Ordinal)
        {
            "launch",
            "create-project",
            "compile-check",
            "verify-project",
            "list",
            "sync",
            "focus-window",
            "await-pause-point",
            "pause-point-status",
            "set-code-optimization",
            "status",
            "cancel",
            "get-dialogs",
            "press-dialog-button",
            "skills",
            "package",
            "install",
            "update",
            "uninstall",
            "version"
        };

        internal static bool IsCommand(string name)
        {
            // The tool settings know all pause point tools by one name. A tool of that name would be switched off and on
            // together with them.
            return Commands.Contains(name)
                || name == UnityCliLoopConstants.SETTINGS_TOOL_NAME_PAUSE_POINT
                || UnityCliLoopExecutionRouter.AnswersWithoutATool(name);
        }

        /// <param name="option">The option as it is typed, with its dashes.</param>
        internal static bool IsOption(string option)
        {
            return option is "--project-path" or "--help";
        }
    }
}
