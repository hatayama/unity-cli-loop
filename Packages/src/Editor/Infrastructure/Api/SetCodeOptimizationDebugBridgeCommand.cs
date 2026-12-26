using UnityEditor.Compilation;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Reports the Code Optimization value before and after switching to Debug.
    /// </summary>
    public class SetCodeOptimizationDebugResponse : UnityCliLoopToolResponse
    {
        public string Previous { get; set; } = string.Empty;

        public string Current { get; set; } = string.Empty;

        // True when the switch was refused in Play Mode and nothing changed.
        public bool RefusedInPlayMode { get; set; }
    }

    /// <summary>
    /// Switches CompilationPipeline.codeOptimization to Debug without waiting for recompile.
    /// </summary>
    internal static class SetCodeOptimizationDebugBridgeCommand
    {
        public static SetCodeOptimizationDebugResponse Execute()
        {
            CodeOptimization previous = CompilationPipeline.codeOptimization;
            if (PlayModeDebugSwitchGate.RefusesSwitchNow())
            {
                return new SetCodeOptimizationDebugResponse
                {
                    Previous = previous.ToString(),
                    Current = previous.ToString(),
                    RefusedInPlayMode = true
                };
            }

            CompilationPipeline.codeOptimization = CodeOptimization.Debug;
            Debug.Assert(
                CompilationPipeline.codeOptimization == CodeOptimization.Debug,
                "Code Optimization must be Debug after the switch.");
            return new SetCodeOptimizationDebugResponse
            {
                Previous = previous.ToString(),
                Current = CompilationPipeline.codeOptimization.ToString()
            };
        }
    }
}
