using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// A project whose package files and loaded packages are plain values, for tests of edited packages.
    /// </summary>
    internal sealed class FakePackageManager : IPackageManagerPort
    {
        /// <summary>
        /// Stands for the content of the package files.
        /// </summary>
        internal string Files { get; set; } = "";

        internal Dictionary<string, LoadedPackage> Loaded { get; set; } = new();

        /// <summary>
        /// What one load does: it may change Files and Loaded, and returns Unity's errors.
        /// </summary>
        internal Func<string[]> OnLoad { get; set; } = () => Array.Empty<string>();

        internal int LoadCount { get; private set; }

        public string ReadPackageFilesFingerprint()
        {
            return Files;
        }

        public Dictionary<string, LoadedPackage> ReadLoadedPackages()
        {
            return new Dictionary<string, LoadedPackage>(Loaded);
        }

        public Task<string[]> LoadPackagesAsync(CancellationToken ct)
        {
            LoadCount++;
            return Task.FromResult(OnLoad());
        }

        internal static LoadedPackage Package(string version)
        {
            return new LoadedPackage { Version = version, Source = "registry" };
        }
    }

    /// <summary>
    /// Keeps the remembered state in memory, so a test does not touch the state of the running Editor.
    /// </summary>
    internal sealed class InMemoryEditedPackagesStateStore : IEditedPackagesStateStore
    {
        public string LoadedFingerprint { get; set; }
        public Dictionary<string, LoadedPackage> PackagesBeforeLoad { get; set; }
        public string UnreportedWarning { get; set; }
    }
}
