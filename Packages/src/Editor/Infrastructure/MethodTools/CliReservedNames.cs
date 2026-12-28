using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// The names that the CLI or its connection to the Editor answers itself. A tool or an option with such a name could
    /// never be reached.
    /// </summary>
    internal static class CliReservedNames
    {
        // A Go test keeps this list equal to NativeCommands in cli/common/clicore/command_registry.go.
        private static readonly HashSet<string> Commands = new(StringComparer.Ordinal)
        {
            "launch",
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
            return Commands.Contains(name) || UnityCliLoopExecutionRouter.AnswersWithoutATool(name);
        }

        /// <param name="option">The option as it is typed, with its dashes.</param>
        internal static bool IsOption(string option)
        {
            return option is "--project-path" or "--help";
        }
    }
}
