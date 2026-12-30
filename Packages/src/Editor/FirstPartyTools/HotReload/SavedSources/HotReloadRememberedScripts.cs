using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The scripts hot reload goes by beside those Unity compiled: the ones it has brought changes of
    /// live, and the ones it only reads again with every reload of their assembly.
    /// </summary>
    internal sealed class HotReloadRememberedScripts
    {
        // The content a script was read with, and null for one of which a change is live. Why in one: every
        // script of the project is asked for in every look, and nearly none is in here.
        private readonly Dictionary<string, string> _readHashByPath =
            new Dictionary<string, string>(HotReloadSourcePathNormalizer.ProjectRelativePathComparer());

        /// <param name="readScripts">The project-relative scripts that are only read, each with the hash of the content they were read with.</param>
        /// <param name="reloadedPaths">The project-relative scripts a reload has brought changes of live, read again or not.</param>
        internal HotReloadRememberedScripts(
            IEnumerable<KeyValuePair<string, string>> readScripts,
            IEnumerable<string> reloadedPaths)
        {
            foreach (KeyValuePair<string, string> script in readScripts)
            {
                _readHashByPath[script.Key] = script.Value;
            }

            foreach (string path in reloadedPaths)
            {
                _readHashByPath[path] = null;
            }
        }

        /// <summary>Copies what the domain remembers now, for use on another thread.</summary>
        internal static HotReloadRememberedScripts Of(HotReloadDomain domain)
        {
            List<KeyValuePair<string, string>> readScripts = new List<KeyValuePair<string, string>>();
            foreach (string path in domain.CompanionSources.ListPaths())
            {
                readScripts.Add(new KeyValuePair<string, string>(path, domain.CompanionSources.TryGetHash(path)));
            }

            // Why the files with active changes too: hot reload keeps no record of a file of which only a
            // new type is live.
            HashSet<string> reloadedPaths = new HotReloadDomainCarriedInLookup(domain).ListActivePaths();
            reloadedPaths.UnionWith(domain.AppliedSources.ListAppliedSourcePaths());
            return new HotReloadRememberedScripts(readScripts, reloadedPaths);
        }

        internal IEnumerable<string> Paths => _readHashByPath.Keys;

        internal bool Contains(string path)
        {
            return _readHashByPath.ContainsKey(path);
        }

        /// <summary>Whether a reload has brought a change of the script live, which is still so.</summary>
        internal bool HasChangeOf(string path)
        {
            return _readHashByPath.TryGetValue(path, out string readHash) && readHash == null;
        }

        /// <summary>
        /// Whether a script that holds what Unity compiled has to be reloaded, given the hash of that.
        /// </summary>
        /// <remarks>
        /// Why also one that is only read: another script can use what it declared, such as a constant, and
        /// nothing but a reload finds out that it is gone. Why not once it was read with this content: that
        /// reload has said so.
        /// </remarks>
        internal bool GoesByOtherContent(string path, string compiledContentHash)
        {
            return _readHashByPath.TryGetValue(path, out string readHash) && readHash != compiledContentHash;
        }
    }
}
