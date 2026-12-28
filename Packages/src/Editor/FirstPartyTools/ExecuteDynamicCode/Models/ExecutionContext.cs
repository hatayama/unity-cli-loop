using System.Collections.Generic;
using System.Reflection;
using System.Threading;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Execution Context
    ///
    /// Related Class: CommandRunner
    /// </summary>
    public class ExecutionContext
    {
        /// <summary>Compiled Assembly</summary>
        public Assembly CompiledAssembly { get; set; }

        /// <summary>Parameters</summary>
        public Dictionary<string, object> Parameters { get; set; } = new();

        /// <summary>
        /// Take back the changes in the open scenes when the command fails, and make them one Undo step when it succeeds.
        /// </summary>
        public bool Undoable { get; set; }

        /// <summary>Cancellation Token</summary>
        public CancellationToken CancellationToken { get; set; }
    }
}