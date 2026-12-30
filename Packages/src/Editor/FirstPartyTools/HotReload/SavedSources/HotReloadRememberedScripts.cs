using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The scripts hot reload goes by beside those Unity compiled: the ones of which it has brought changes
    /// live, and the ones it only read, such as one it refused or one that got a constant.
    /// </summary>
    internal sealed class HotReloadRememberedScripts
    {
        // The content a script was read with last, and null for one of which a change is live. Why in one:
        // every script of the project is asked for in every look, and nearly none is in here.
        private readonly Dictionary<string, string> _readHashByPath =
            new Dictionary<string, string>(HotReloadSourcePathNormalizer.ProjectRelativePathComparer());

        /// <param name="readScripts">The project-relative scripts hot reload has read, each with the hash of what it read. Of two entries for a script the later one counts.</param>
        /// <param name="livePaths">The project-relative scripts of which a change is live, whether they are among the others or not.</param>
        internal HotReloadRememberedScripts(
            IEnumerable<KeyValuePair<string, string>> readScripts,
            IEnumerable<string> livePaths)
        {
            foreach (KeyValuePair<string, string> script in readScripts)
            {
                _readHashByPath[script.Key] = script.Value;
            }

            foreach (string path in livePaths)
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

            // Why these do not count as live: hot reload has a record of a script it refused as well.
            foreach (string path in domain.AppliedSources.ListAppliedSourcePaths())
            {
                readScripts.Add(new KeyValuePair<string, string>(path, domain.AppliedSources.TryGetAppliedSource(path).Value.Hash));
            }

            return new HotReloadRememberedScripts(readScripts, new HotReloadDomainCarriedInLookup(domain).ListActivePaths());
        }

        internal IEnumerable<string> Paths => _readHashByPath.Keys;

        internal bool Contains(string path)
        {
            return _readHashByPath.ContainsKey(path);
        }

        /// <summary>Whether a reload has brought a change of the script live, which is still so.</summary>
        internal bool HasLiveChangeOf(string path)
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
