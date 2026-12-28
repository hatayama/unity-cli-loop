using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds where the packages Unity has loaded are not the ones the package files ask for.
    /// </summary>
    internal static class PackagesNotLoadedFinder
    {
        /// <summary>
        /// Returns one error for every package that is missing, loaded from another version or source, or still
        /// loaded although nothing asks for it. Empty when both sets are the same.
        /// </summary>
        internal static string[] Find(
            Dictionary<string, LoadedPackage> wanted,
            Dictionary<string, LoadedPackage> loaded)
        {
            Debug.Assert(wanted != null, "wanted must not be null");
            Debug.Assert(loaded != null, "loaded must not be null");

            IEnumerable<string> notLoaded = wanted
                .Where(package => !IsLoaded(package.Key, package.Value, loaded))
                .Select(package => $"{package.Key}: Unity found version {package.Value.Version} but did not load it");
            IEnumerable<string> notUnloaded = loaded
                .Where(package => !wanted.ContainsKey(package.Key))
                .Select(package => $"{package.Key}: no longer needed, but Unity did not unload it");
            return notLoaded.Concat(notUnloaded).OrderBy(error => error, System.StringComparer.Ordinal).ToArray();
        }

        private static bool IsLoaded(string name, LoadedPackage wanted, Dictionary<string, LoadedPackage> loaded)
        {
            return loaded.TryGetValue(name, out LoadedPackage package) &&
                package.Version == wanted.Version &&
                package.Source == wanted.Source;
        }
    }
}
