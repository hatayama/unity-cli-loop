using System.Collections.Generic;

using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Makes a tool of every static method in the project that carries the UnityCliLoopTool attribute.
    /// </summary>
    internal static class MethodToolDiscovery
    {
        /// <summary>
        /// Returns the tools of the methods that can work. Any other method is left out with one Console warning that
        /// says what to change.
        /// </summary>
        /// <param name="classTools">The tools found as classes. A method cannot take the name of one.</param>
        internal static IReadOnlyList<IUnityCliLoopTool> DiscoverTools(IReadOnlyList<IUnityCliLoopTool> classTools)
        {
            MethodToolCatalog catalog = MethodToolCatalog.Create(
                TypeCache.GetMethodsWithAttribute<UnityCliLoopToolAttribute>(),
                classTools);
            foreach (string warning in catalog.Warnings)
            {
                Debug.LogWarning(warning);
            }

            return catalog.Tools;
        }
    }
}
