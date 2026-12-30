using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The scripts hot reload goes by beside those Unity compiled: the ones of which it has brought changes
    /// live, and the ones it only read, such as one it refused or one that got a constant.
    /// </summary>
    internal sealed class HotReloadRememberedScripts
    {
        // Why in one: every script of the project is asked for in every look, and nearly none is in here.
        private readonly Dictionary<string, Remembered> _rememberedByPath =
            new Dictionary<string, Remembered>(HotReloadSourcePathNormalizer.ProjectRelativePathComparer());

        /// <param name="readScripts">The project-relative scripts hot reload has read, each with the hash of the content it goes by, or null when it is not known to go by all of it. Of two entries for a script the later one counts.</param>
        /// <param name="livePaths">The project-relative scripts of which a change is live, whether they are among the others or not.</param>
        internal HotReloadRememberedScripts(
            IEnumerable<KeyValuePair<string, string>> readScripts,
            IEnumerable<string> livePaths)
        {
            foreach (KeyValuePair<string, string> script in readScripts)
            {
                _rememberedByPath[script.Key] = new Remembered(script.Value, hasLiveChange: false);
            }

            foreach (string path in livePaths)
            {
                _rememberedByPath[path] = new Remembered(readHash: null, hasLiveChange: true);
            }
        }

        /// <summary>Copies what the domain remembers now, for use on another thread.</summary>
        internal static HotReloadRememberedScripts Of(HotReloadDomain domain)
        {
            HotReloadDomainCarriedInLookup changes = new HotReloadDomainCarriedInLookup(domain);
            List<KeyValuePair<string, string>> readScripts = new List<KeyValuePair<string, string>>();
            // Why these do not count as live: a new type stays in the running code when its script is taken
            // back. Why first: once the script is read again, that is what hot reload goes by.
            foreach (string path in changes.ListPathsOfIntroducedTypes())
            {
                readScripts.Add(new KeyValuePair<string, string>(path, null));
            }

            foreach (string path in domain.CompanionSources.ListPaths())
            {
                readScripts.Add(new KeyValuePair<string, string>(path, domain.CompanionSources.TryGetHash(path)));
            }

            // Why these do not count as live either: hot reload has a record of a script it refused as well.
            // Why not by the content of such a one: the script would never be reloaded with it.
            foreach (string path in domain.AppliedSources.ListAppliedSourcePaths())
            {
                (string hash, bool isFullyApplied) = domain.AppliedSources.TryGetAppliedSource(path).Value;
                readScripts.Add(new KeyValuePair<string, string>(path, isFullyApplied ? hash : null));
            }

            return new HotReloadRememberedScripts(readScripts, changes.ListPathsWithChangedMembers());
        }

        internal IEnumerable<string> Paths => _rememberedByPath.Keys;

        internal bool Contains(string path)
        {
            return _rememberedByPath.ContainsKey(path);
        }

        /// <summary>
        /// Whether a reload has brought a change of the script live that is still so and that another reload
        /// can take off.
        /// </summary>
        internal bool HasLiveChangeOf(string path)
        {
            return _rememberedByPath.TryGetValue(path, out Remembered script) && script.HasLiveChange;
        }

        /// <summary>
        /// Whether a script that holds what Unity compiled has to be reloaded, given the hash of that.
        /// </summary>
        /// <remarks>
        /// Why also one that is only read: another script can use what it declared, such as a constant, and
        /// nothing but a reload finds out that it is gone. Why not once a reload went through it with this
        /// content: that reload has said so.
        /// </remarks>
        internal bool GoesByOtherContent(string path, string compiledContentHash)
        {
            return _rememberedByPath.TryGetValue(path, out Remembered script) && script.ReadHash != compiledContentHash;
        }

        private readonly struct Remembered
        {
            internal Remembered(string readHash, bool hasLiveChange)
            {
                ReadHash = readHash;
                HasLiveChange = hasLiveChange;
            }

            // The content hot reload goes by, or null when it goes by none as a whole.
            internal string ReadHash { get; }

            internal bool HasLiveChange { get; }
        }
    }
}
