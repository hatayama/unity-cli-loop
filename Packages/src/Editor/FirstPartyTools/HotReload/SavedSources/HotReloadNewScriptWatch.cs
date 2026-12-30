using System;
using System.Collections.Generic;
using System.IO;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds scripts that Unity has not compiled yet in the folders of the compiled ones, in the
    /// folders above those, and in folders added to them later.
    /// </summary>
    /// <remarks>
    /// Why not every folder of the project: most hold assets and no script, and asking each of them
    /// several times a second would take longer than looking at all scripts. A script added to an
    /// older folder that has no script in it or below it is therefore found only once a reload has
    /// brought it in, and its folder is watched from then on.
    /// </remarks>
    internal sealed class HotReloadNewScriptWatch
    {
        private const string ScriptExtension = ".cs";

        private readonly string _projectRoot;
        private readonly HashSet<string> _knownScripts;
        private readonly DateTime _writtenFromUtc;
        private readonly HashSet<string> _knownFolders;
        private readonly List<WatchedFolder> _folders = new List<WatchedFolder>();

        /// <param name="projectRoot">The absolute root of the project.</param>
        /// <param name="compiledScripts">The project-relative scripts of every compiled assembly, in the comparer of paths of this platform.</param>
        /// <param name="scriptsInWatchedFolders">The scripts whose folders are watched.</param>
        /// <param name="writtenFromUtc">Scripts and folders that are older were there when Unity compiled.</param>
        internal HotReloadNewScriptWatch(
            string projectRoot,
            HashSet<string> compiledScripts,
            IEnumerable<string> scriptsInWatchedFolders,
            DateTime writtenFromUtc)
        {
            _projectRoot = projectRoot;
            _knownScripts = new HashSet<string>(compiledScripts, compiledScripts.Comparer);
            _knownFolders = new HashSet<string>(compiledScripts.Comparer);
            _writtenFromUtc = writtenFromUtc;
            foreach (string script in scriptsInWatchedFolders)
            {
                WatchFoldersAbove(script);
            }
        }

        /// <summary>
        /// Returns the project-relative paths of the scripts that were not there the last time.
        /// </summary>
        /// <param name="reloadedScripts">The scripts whose changes a reload has brought live, compiled or not.</param>
        internal IReadOnlyList<string> FindAdded(IEnumerable<string> reloadedScripts)
        {
            List<string> added = null;
            foreach (string script in reloadedScripts)
            {
                if (_knownScripts.Add(script))
                {
                    added ??= new List<string>();
                    added.Add(script);
                    WatchFoldersAbove(script);
                }
            }

            // Why by index: a folder found on the way is appended and looked at in the same pass.
            for (int index = 0; index < _folders.Count; index++)
            {
                WatchedFolder folder = _folders[index];
                if (folder.WasTouchedSince(_writtenFromUtc)
                    && folder.TryList(out FileInfo[] files, out DirectoryInfo[] subfolders))
                {
                    added ??= new List<string>();
                    CollectAdded(folder.Path, files, added);
                    WatchAdded(folder.Path, subfolders);
                }
            }

            return added ?? (IReadOnlyList<string>)Array.Empty<string>();
        }

        private void WatchFoldersAbove(string script)
        {
            string folder = GetFolder(script);
            // A folder that is known has brought in the ones above it. Why it ends below Packages: a
            // package put in there is unknown to Unity until it resolves its packages.
            while (folder.Length > 0 && folder != "Packages" && _knownFolders.Add(folder))
            {
                _folders.Add(new WatchedFolder(_projectRoot, folder));
                folder = GetFolder(folder);
            }
        }

        private void CollectAdded(string folder, FileInfo[] files, List<string> added)
        {
            foreach (FileInfo file in files)
            {
                string path = folder + "/" + file.Name;
                if (file.Name.EndsWith(ScriptExtension, StringComparison.OrdinalIgnoreCase)
                    && IsImportedByUnity(file.Name)
                    && file.LastWriteTimeUtc >= _writtenFromUtc
                    && _knownScripts.Add(path))
                {
                    added.Add(path);
                }
            }
        }

        private void WatchAdded(string folder, DirectoryInfo[] subfolders)
        {
            foreach (DirectoryInfo subfolder in subfolders)
            {
                string path = folder + "/" + subfolder.Name;
                if (IsImportedByUnity(subfolder.Name)
                    && subfolder.LastWriteTimeUtc >= _writtenFromUtc
                    && _knownFolders.Add(path))
                {
                    _folders.Add(new WatchedFolder(_projectRoot, path));
                }
            }
        }

        // Unity skips names that begin with a dot or end with a tilde, files and folders alike.
        private static bool IsImportedByUnity(string name)
        {
            return !name.StartsWith(".", StringComparison.Ordinal) && !name.EndsWith("~", StringComparison.Ordinal);
        }

        private static string GetFolder(string path)
        {
            int end = path.LastIndexOf('/');
            return end < 0 ? string.Empty : path.Substring(0, end);
        }

        private sealed class WatchedFolder
        {
            private readonly DirectoryInfo _directory;
            private DateTime _listedWriteTimeUtc;

            internal WatchedFolder(string projectRoot, string path)
            {
                Path = path;
                _directory = new DirectoryInfo(
                    System.IO.Path.Combine(projectRoot, path.Replace('/', System.IO.Path.DirectorySeparatorChar)));
            }

            internal string Path { get; }

            // A folder changes its write time when an entry is added, renamed or removed. True once
            // per change, and for changes since the compile only.
            internal bool WasTouchedSince(DateTime utc)
            {
                _directory.Refresh();
                if (!_directory.Exists)
                {
                    return false;
                }

                DateTime writeTimeUtc = _directory.LastWriteTimeUtc;
                if (writeTimeUtc < utc || writeTimeUtc == _listedWriteTimeUtc)
                {
                    return false;
                }

                _listedWriteTimeUtc = writeTimeUtc;
                return true;
            }

            // False for a folder that cannot be read now, such as one that goes away with a switch of
            // the branch. Why no exception: it would end the look, and with it lose the new scripts the
            // look has found in other folders. The next look tries again if the folder is still there.
            internal bool TryList(out FileInfo[] files, out DirectoryInfo[] subfolders)
            {
                try
                {
                    files = _directory.GetFiles();
                    subfolders = _directory.GetDirectories();
                    return true;
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    _listedWriteTimeUtc = default;
                    files = Array.Empty<FileInfo>();
                    subfolders = Array.Empty<DirectoryInfo>();
                    return false;
                }
            }
        }
    }
}
