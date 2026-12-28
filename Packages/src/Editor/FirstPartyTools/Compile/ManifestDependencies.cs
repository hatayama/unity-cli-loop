using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Compares the packages a manifest names with the packages Unity has loaded.
    /// </summary>
    internal static class ManifestDependencies
    {
        /// <summary>
        /// Whether every package the manifest names is among the loaded ones. False for a manifest that is not
        /// valid JSON, because Unity cannot have loaded that one.
        /// </summary>
        internal static bool AreAllLoaded(string manifestJson, ICollection<string> loadedPackageNames)
        {
            Debug.Assert(manifestJson != null, "manifestJson must not be null");
            Debug.Assert(loadedPackageNames != null, "loadedPackageNames must not be null");

            JObject manifest;
            try
            {
                manifest = JObject.Parse(manifestJson);
            }
            catch (JsonReaderException)
            {
                // The file belongs to the user, who may be in the middle of editing it.
                return false;
            }

            return manifest["dependencies"] is not JObject dependencies ||
                dependencies.Properties().All(dependency => loadedPackageNames.Contains(dependency.Name));
        }
    }
}
