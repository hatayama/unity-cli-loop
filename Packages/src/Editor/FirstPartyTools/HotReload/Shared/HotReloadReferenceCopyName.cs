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
        /// Whether a file whose name starts with the assembly's name and the separator, as every file
        /// <see cref="SearchPattern"/> lists does, is a copy of the assembly or the temporary file of
        /// one. A copy an earlier version named with the whole Mvid counts too.
        /// </summary>
        internal static bool IsCopyOf(string assemblyName, string listedPath)
        {
            string name = Path.GetFileName(listedPath);
            string end = name.Substring(Math.Min(name.Length, assemblyName.Length + Separator.Length));
            int extensionIndex = end.IndexOf(HotReloadConstants.CompiledAssemblyExtension, StringComparison.Ordinal);
            if (extensionIndex < 0)
            {
                return false;
            }

            // Why what follows is checked too: the name of another assembly can hold an Mvid and an
            // extension of its own, and its copy ends with neither of the two.
            string suffix = end.Substring(extensionIndex + HotReloadConstants.CompiledAssemblyExtension.Length);
            if (suffix.Length > 0 && !suffix.StartsWith(HotReloadCacheFile.TemporarySuffix, StringComparison.Ordinal))
            {
                return false;
            }

            string mvid = end.Substring(0, extensionIndex);
            return HotReloadShortGuid.IsShortened(mvid, MvidDigitCount) || HotReloadShortGuid.IsWhole(mvid);
        }
    }
}
