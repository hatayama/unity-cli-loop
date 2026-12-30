using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the scripts whose saved content the running code may not have: those that differ from
    /// what the last compile read, those that are back at it while hot reload goes by another content,
    /// and new ones.
    /// </summary>
    /// <remarks>
    /// Made for being asked several times a second: it keeps what it judged and compares again only
    /// what was written since. It asks Unity nothing and may run on any thread, one call at a time.
    /// </remarks>
    internal sealed class HotReloadSavedSourceFinder
    {
        private readonly string _projectRoot;
        private readonly Func<DateTime> _utcNow;
        private readonly HotReloadSourceContentHasher _hasher = new HotReloadSourceContentHasher();
        private readonly List<HotReloadWatchedScript> _touched = new List<HotReloadWatchedScript>();

        private HotReloadCompiledScripts _compiled;
        private List<WatchedAssembly> _assemblies;
        private HotReloadNewScriptWatch _newScriptWatch;
        private List<HotReloadWatchedScript> _newScripts;

        /// <param name="projectRoot">The absolute root of the project.</param>
        /// <param name="utcNow">The clock the write times of files are compared with.</param>
        internal HotReloadSavedSourceFinder(string projectRoot, Func<DateTime> utcNow)
        {
            _projectRoot = projectRoot ?? throw new ArgumentNullException(nameof(projectRoot));
            _utcNow = utcNow ?? throw new ArgumentNullException(nameof(utcNow));
        }

        /// <summary>
        /// Looks at the scripts and returns the found ones, each path once and always in the same
        /// order.
        /// </summary>
        /// <param name="compiled">The last compile; the same object as long as there was no other one.</param>
        /// <param name="remembered">What hot reload goes by now.</param>
        internal IReadOnlyList<HotReloadSavedSource> Find(
            HotReloadCompiledScripts compiled,
            HotReloadRememberedScripts remembered)
        {
            if (compiled == null)
            {
                throw new ArgumentNullException(nameof(compiled));
            }

            if (!ReferenceEquals(compiled, _compiled))
            {
                StartFrom(compiled);
            }

            DateTime now = _utcNow();
            List<HotReloadSavedSource> found = new List<HotReloadSavedSource>();
            foreach (WatchedAssembly assembly in _assemblies)
            {
                JudgeTouched(assembly);
                foreach (HotReloadWatchedScript script in assembly.Scripts)
                {
                    AddIfNotRunning(script, remembered, now, found);
                }
            }

            foreach (string path in _newScriptWatch.FindAdded(remembered.Paths))
            {
                _newScripts.Add(new HotReloadWatchedScript(_projectRoot, path));
            }

            foreach (HotReloadWatchedScript script in _newScripts)
            {
                JudgeNewIfTouched(script);
                AddIfNotRunning(script, remembered, now, found);
            }

            return found;
        }

        private void StartFrom(HotReloadCompiledScripts compiled)
        {
            IEqualityComparer<string> pathComparer = HotReloadSourcePathNormalizer.ProjectRelativePathComparer();
            HashSet<string> watchedPaths = new HashSet<string>(pathComparer);
            _assemblies = new List<WatchedAssembly>();
            foreach (HotReloadSnapshotAssembly assembly in compiled.EditableAssemblies)
            {
                _assemblies.Add(new WatchedAssembly(
                    assembly.SnapshotDirectoryName,
                    assembly.SourceFiles
                        .Select(HotReloadSourcePathNormalizer.ToForwardSlashes)
                        .Where(watchedPaths.Add)
                        .Select(path => new HotReloadWatchedScript(_projectRoot, path))
                        .ToArray()));
            }

            _newScriptWatch = new HotReloadNewScriptWatch(
                _projectRoot,
                new HashSet<string>(
                    compiled.ScriptsByAssembly.SelectMany(paths => paths).Select(HotReloadSourcePathNormalizer.ToForwardSlashes),
                    pathComparer),
                watchedPaths,
                new DateTime(compiled.NewScriptsWrittenFromUtcTicks, DateTimeKind.Utc));
            _newScripts = new List<HotReloadWatchedScript>();
            // Why last: after an exception above, the next look starts over instead of using half of it.
            _compiled = compiled;
        }

        private void JudgeTouched(WatchedAssembly assembly)
        {
            _touched.Clear();
            foreach (HotReloadWatchedScript script in assembly.Scripts)
            {
                if (script.WasTouched())
                {
                    _touched.Add(script);
                }
            }

            if (TryJudgeTogether(assembly))
            {
                return;
            }

            // Why a second try: a script that is being written at this moment can be locked, which is
            // usual on Windows, and must not hide the others.
            SetUnreadableApart();
            if (!TryJudgeTogether(assembly))
            {
                _touched.ForEach(script => script.JudgeUnreadable());
            }
        }

        // Returns false when one of the scripts cannot be read now, or what it is compared with.
        private bool TryJudgeTogether(WatchedAssembly assembly)
        {
            if (_touched.Count == 0)
            {
                return true;
            }

            try
            {
                HashSet<string> changed = new HashSet<string>(
                    HotReloadChangedSiblingSourceDetector.ListChangedFromSnapshotDirectory(
                        _projectRoot,
                        assembly.SnapshotDirectoryName,
                        _touched.Select(script => script.Path).ToArray()),
                    StringComparer.Ordinal);
                foreach (HotReloadWatchedScript script in _touched)
                {
                    Judge(script, changed.Contains(script.Path));
                }

                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private void SetUnreadableApart()
        {
            for (int index = _touched.Count - 1; index >= 0; index--)
            {
                HotReloadWatchedScript script = _touched[index];
                if (script.WasThere && _hasher.TryComputeContentHashOfFileOrNull(script.AbsolutePath) == null)
                {
                    script.JudgeUnreadable();
                    _touched.RemoveAt(index);
                }
            }
        }

        // A new script has no compiled content it could be compared with.
        private void JudgeNewIfTouched(HotReloadWatchedScript script)
        {
            if (script.WasTouched())
            {
                Judge(script, isChanged: script.WasThere);
            }
        }

        private void Judge(HotReloadWatchedScript script, bool isChanged)
        {
            if (!isChanged)
            {
                script.Judge(changedContentHash: null);
                return;
            }

            string hash = _hasher.TryComputeContentHashOfFileOrNull(script.AbsolutePath);
            if (hash == null)
            {
                script.JudgeUnreadable();
                return;
            }

            script.Judge(hash);
        }

        private void AddIfNotRunning(
            HotReloadWatchedScript script,
            HotReloadRememberedScripts remembered,
            DateTime now,
            List<HotReloadSavedSource> found)
        {
            // Why nothing for a deleted script: there is no content to bring live.
            if (!script.Exists)
            {
                return;
            }

            if (script.ChangedContentHash == null)
            {
                if (!remembered.Contains(script.Path))
                {
                    return;
                }

                ReadCompiledContentHash(script);
            }

            double secondsSinceWritten = (now - script.WriteTimeUtc).TotalSeconds;
            if (script.ChangedContentHash != null)
            {
                found.Add(HotReloadSavedSource.Changed(script.Path, script.ChangedContentHash, secondsSinceWritten));
                return;
            }

            if (remembered.GoesByOtherContent(script.Path, script.CompiledContentHash))
            {
                found.Add(HotReloadSavedSource.BackAtCompiled(
                    script.Path,
                    script.CompiledContentHash,
                    secondsSinceWritten,
                    remembered.HasLiveChangeOf(script.Path)));
            }
        }

        // Why only for the few scripts hot reload remembers: nearly all scripts of a project hold what
        // Unity compiled, and reading all of them would make the first look slow.
        private void ReadCompiledContentHash(HotReloadWatchedScript script)
        {
            if (script.CompiledContentHash != null)
            {
                return;
            }

            string hash = _hasher.TryComputeContentHashOfFileOrNull(script.AbsolutePath);
            if (hash == null)
            {
                script.JudgeUnreadable();
                return;
            }

            script.KeepCompiledContentHash(hash);
        }

        private readonly struct WatchedAssembly
        {
            internal WatchedAssembly(string snapshotDirectoryName, HotReloadWatchedScript[] scripts)
            {
                SnapshotDirectoryName = snapshotDirectoryName;
                Scripts = scripts;
            }

            internal string SnapshotDirectoryName { get; }

            internal HotReloadWatchedScript[] Scripts { get; }
        }
    }
}
