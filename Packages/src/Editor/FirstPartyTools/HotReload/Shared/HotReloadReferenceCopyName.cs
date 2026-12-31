using System;
using System.IO;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How the file of a rewritten reference copy is named after the assembly image it was made from.
    /// </summary>
    internal static class HotReloadReferenceCopyName
    {
        private const string Separator = "-";

        // Why not the whole Mvid: with a long assembly name the path of a copy gets longer than
        // Windows takes. Why this is enough: it only has to tell the builds of one assembly apart.
        private const int MvidDigitCount = 16;

        internal static string Create(string assemblyName, Guid mvid)
        {
            Debug.Assert(!string.IsNullOrEmpty(assemblyName), "assemblyName must not be null or empty.");

            return assemblyName
                + Separator
                + HotReloadShortGuid.Shorten(mvid, MvidDigitCount)
                + HotReloadConstants.CompiledAssemblyExtension;
        }

        /// <summary>
        /// The pattern that lists the copies of an assembly. It also lists files of assemblies whose
        /// name only starts the same, so ask <see cref="IsCopyOf"/> about every file it gives.
        /// </summary>
        internal static string SearchPattern(string assemblyName)
        {
            return assemblyName + Separator + "*" + HotReloadConstants.CompiledAssemblyExtension;
        }

        /// <summary>
        /// Whether a file that <see cref="SearchPattern"/> listed is a copy of the assembly, one that
        /// an earlier version named with the whole Mvid included.
        /// </summary>
        internal static bool IsCopyOf(string assemblyName, string listedPath)
        {
            // The name starts with the assembly name and the separator, because the pattern does.
            string name = Path.GetFileNameWithoutExtension(listedPath);
            string mvid = name.Substring(Math.Min(name.Length, assemblyName.Length + Separator.Length));
            return HotReloadShortGuid.IsShortened(mvid, MvidDigitCount) || HotReloadShortGuid.IsWhole(mvid);
        }
    }
}
