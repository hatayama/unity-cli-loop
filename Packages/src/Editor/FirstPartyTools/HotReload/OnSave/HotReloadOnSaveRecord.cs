using System;
using System.Collections.Generic;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Remembers the content each script was tried with last and whether it went live, which decides
    /// what a look finds is new and what is only still there.
    /// </summary>
    internal sealed class HotReloadOnSaveRecord
    {
        private readonly Dictionary<string, Attempt> _attemptByPath =
            new Dictionary<string, Attempt>(StringComparer.Ordinal);
        private readonly Dictionary<string, HotReloadSavedSource> _sourceAtLastLook =
            new Dictionary<string, HotReloadSavedSource>(StringComparer.Ordinal);
        private readonly HashSet<string> _pathsWithChangeToTakeOff = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Forgets the scripts a look does not name any more: they hold their compiled content, so
        /// nothing that was tried with them matters. When an edit that was refused is taken back that way,
        /// the other refused ones count as not tried yet, as it can have been what was wrong with them.
        /// Returns whether an edit was taken back without a reload that took it off.
        /// </summary>
        internal bool KeepOnly(IReadOnlyList<HotReloadSavedSource> sources)
        {
            HashSet<string> named = new HashSet<string>(StringComparer.Ordinal);
            foreach (HotReloadSavedSource source in sources)
            {
                named.Add(source.Path);
            }

            List<string> gone = new List<string>();
            foreach (string path in _attemptByPath.Keys)
            {
                if (!named.Contains(path))
                {
                    gone.Add(path);
                }
            }

            bool isAnyTakenBack = false;
            bool isRefusedOneTakenBack = false;
            foreach (string path in gone)
            {
                // Why not every one that is gone: a reload has read a script that was back at its compiled
                // content already, and one the looks never named, such as a script a requested reload took
                // along unchanged, was not saved at all. Taken for an edit that was taken back, such a
                // script would start the same reload again and again for as long as it is refused.
                bool isTakenBack = _sourceAtLastLook.TryGetValue(path, out HotReloadSavedSource source)
                    && !source.IsBackAtCompiled;
                isAnyTakenBack |= isTakenBack;
                isRefusedOneTakenBack |= isTakenBack && _attemptByPath[path].IsRefused;
                _attemptByPath.Remove(path);
            }

            if (isRefusedOneTakenBack)
            {
                MakeRefusedDue();
            }

            _sourceAtLastLook.Clear();
            foreach (HotReloadSavedSource source in sources)
            {
                _sourceAtLastLook[source.Path] = source;
            }

            return isAnyTakenBack;
        }

        /// <summary>Whether the script was tried, whatever came of it.</summary>
        internal bool Knows(string path)
        {
            return _attemptByPath.ContainsKey(path);
        }

        /// <summary>The scripts whose content was not tried yet.</summary>
        internal IReadOnlyList<HotReloadSavedSource> SelectUntried(IReadOnlyList<HotReloadSavedSource> sources)
        {
            List<HotReloadSavedSource> untried = new List<HotReloadSavedSource>();
            foreach (HotReloadSavedSource source in sources)
            {
                if (!WasTried(source))
                {
                    untried.Add(source);
                }
            }

            return untried;
        }

        /// <summary>
        /// The scripts that are not live: those not tried yet and those that were refused.
        /// </summary>
        internal IReadOnlyList<HotReloadSavedSource> SelectNotLive(IReadOnlyList<HotReloadSavedSource> sources)
        {
            List<HotReloadSavedSource> notLive = new List<HotReloadSavedSource>();
            foreach (HotReloadSavedSource source in sources)
            {
                if (!WasTried(source) || _attemptByPath[source.Path].IsRefused)
                {
                    notLive.Add(source);
                }
            }

            return notLive;
        }

        /// <summary>Whether the last try of the script was refused for this very reason.</summary>
        internal bool IsRefusedFor(string path, string reason)
        {
            return _attemptByPath.TryGetValue(path, out Attempt last) && last.IsRefused && last.Reason == reason;
        }

        /// <summary>
        /// Remembers that a reload was to take a live change of the script off, until the script is live. Why
        /// for so long: a reload can take the change off and be refused all the same, and the next one then
        /// finds nothing to do in the script.
        /// </summary>
        internal void NoteChangeToTakeOff(string path)
        {
            _pathsWithChangeToTakeOff.Add(path);
        }

        /// <summary>
        /// Remembers that the script is live, and returns whether a change of it was to be taken off for that.
        /// </summary>
        internal bool TakeAsLive(string path, string contentId)
        {
            _attemptByPath[path] = new Attempt(contentId, string.Empty);
            return _pathsWithChangeToTakeOff.Remove(path);
        }

        /// <summary>Makes the next look take the script as not tried yet, whatever it holds.</summary>
        internal void Forget(string path)
        {
            _attemptByPath.Remove(path);
        }

        /// <summary>
        /// Remembers a refusal, and returns whether it says anything new: false when the last try of
        /// the script had the same content and the same reason.
        /// </summary>
        internal bool TakeAsRefused(string path, string contentId, string reason)
        {
            bool isKnown = _attemptByPath.TryGetValue(path, out Attempt last)
                && last.ContentId == contentId
                && last.Reason == reason;
            _attemptByPath[path] = new Attempt(contentId, reason);
            return !isKnown;
        }

        /// <summary>
        /// Takes everything that was tried as refused for <paramref name="reason"/>, with the content
        /// it was tried with, so that only content saved later is new. A script that holds what Unity
        /// compiled is live instead, since that is what runs once every change is taken off.
        /// </summary>
        internal void TakeAllOff(string reason)
        {
            foreach (string path in new List<string>(_attemptByPath.Keys))
            {
                string contentId = _attemptByPath[path].ContentId;
                bool isCompiledContent = _sourceAtLastLook.TryGetValue(path, out HotReloadSavedSource source)
                    && source.IsBackAtCompiled
                    && source.ContentId == contentId;
                _attemptByPath[path] = new Attempt(contentId, isCompiledContent ? string.Empty : reason);
            }

            _pathsWithChangeToTakeOff.Clear();
        }

        // Why they are marked and not forgotten: until they are tried they are still not live, and the
        // same refusal once more is nothing new.
        private void MakeRefusedDue()
        {
            foreach (string path in new List<string>(_attemptByPath.Keys))
            {
                if (_attemptByPath[path].IsRefused)
                {
                    _attemptByPath[path] = _attemptByPath[path].AsDue();
                }
            }
        }

        /// <summary>The refused scripts with the full reason of each, in the order of their paths.</summary>
        internal IReadOnlyList<SavedEditNotLive> DescribeRefused()
        {
            List<SavedEditNotLive> refused = new List<SavedEditNotLive>();
            foreach (KeyValuePair<string, Attempt> pair in _attemptByPath)
            {
                if (pair.Value.IsRefused)
                {
                    refused.Add(new SavedEditNotLive { File = pair.Key, Reason = pair.Value.Reason });
                }
            }

            refused.Sort((left, right) => string.CompareOrdinal(left.File, right.File));
            return refused;
        }

        internal void Clear()
        {
            _attemptByPath.Clear();
            _sourceAtLastLook.Clear();
            _pathsWithChangeToTakeOff.Clear();
        }

        private bool WasTried(HotReloadSavedSource source)
        {
            return _attemptByPath.TryGetValue(source.Path, out Attempt last)
                && last.ContentId == source.ContentId
                && !last.IsDue;
        }

        private readonly struct Attempt
        {
            internal Attempt(string contentId, string reason, bool isDue = false)
            {
                ContentId = contentId;
                Reason = reason;
                IsDue = isDue;
            }

            internal string ContentId { get; }

            // Empty when the content went live.
            internal string Reason { get; }

            internal bool IsRefused => Reason.Length > 0;

            // Whether it has to be tried again although nobody has saved the script since.
            internal bool IsDue { get; }

            internal Attempt AsDue()
            {
                return new Attempt(ContentId, Reason, isDue: true);
            }
        }
    }
}
