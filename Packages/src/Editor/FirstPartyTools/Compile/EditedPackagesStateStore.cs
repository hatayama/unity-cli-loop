using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What <see cref="EditedPackagesLoader"/> must remember across the domain reload that loading packages causes.
    /// </summary>
    internal interface IEditedPackagesStateStore
    {
        /// <summary>
        /// Fingerprint of the package files Unity has loaded, or null while that is unknown: before the
        /// first read of the session, and from the start of a load until it is known to have succeeded.
        /// </summary>
        string LoadedFingerprint { get; set; }

        /// <summary>
        /// The packages that were loaded before the load in progress started, or null when no load is in progress.
        /// </summary>
        Dictionary<string, LoadedPackage> PackagesBeforeLoad { get; set; }

        /// <summary>
        /// The Warning of a compile whose package load was started but not finished, or null.
        /// </summary>
        string UnreportedWarning { get; set; }
    }

    /// <summary>
    /// Keeps the state in SessionState, which survives a domain reload and ends with the Editor process.
    /// </summary>
    internal sealed class SessionEditedPackagesStateStore : IEditedPackagesStateStore
    {
        private const string KeyPrefix = "io.github.hatayama.UnityCliLoop.EditedPackages.";

        public string LoadedFingerprint
        {
            get => Read(nameof(LoadedFingerprint));
            set => Write(nameof(LoadedFingerprint), value);
        }

        public Dictionary<string, LoadedPackage> PackagesBeforeLoad
        {
            get
            {
                string json = Read(nameof(PackagesBeforeLoad));
                return json == null ? null : JsonConvert.DeserializeObject<Dictionary<string, LoadedPackage>>(json);
            }
            set => Write(nameof(PackagesBeforeLoad), value == null ? null : JsonConvert.SerializeObject(value));
        }

        public string UnreportedWarning
        {
            get => Read(nameof(UnreportedWarning));
            set => Write(nameof(UnreportedWarning), value);
        }

        private static string Read(string name)
        {
            string value = SessionState.GetString(KeyPrefix + name, "");
            return value.Length == 0 ? null : value;
        }

        private static void Write(string name, string value)
        {
            SessionState.SetString(KeyPrefix + name, value ?? "");
        }
    }
}
