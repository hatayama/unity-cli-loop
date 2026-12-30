using System;
using System.Collections.Generic;
using System.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Collects what the next response has to say about saved edits, short enough to be part of
    /// every response.
    /// </summary>
    /// <remarks>
    /// Why the lock: the reloads write on the main thread, while a response is built on whichever
    /// thread the tool ended on, and a hop to the main thread for it would slow every command down.
    /// </remarks>
    internal sealed class HotReloadOnSaveReport
    {
        private const int MaxFilesPerList = 10;
        private const int MaxReasonLength = 300;
        private const string Ellipsis = "...";

        // Why a limit for what is kept at all: a person can play and save for hours without a
        // command that takes the warnings.
        private const int MaxKeptWarnings = 10;

        private readonly object _gate = new object();
        private readonly List<string> _applied = new List<string>();
        private readonly List<string> _warnings = new List<string>();
        // Of every script what the last reload that went through it warned about, and those after it.
        private readonly Dictionary<string, HashSet<string>> _saidByPath =
            new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private IReadOnlyList<SavedEditNotLive> _notLive = Array.Empty<SavedEditNotLive>();
        private string _message = string.Empty;

        /// <summary>Adds what the next response says once.</summary>
        /// <param name="applied">The saved scripts that went live.</param>
        /// <param name="run">The reload, whose warnings are news or not.</param>
        internal void AddReload(IReadOnlyList<string> applied, HotReloadOnSaveRun run)
        {
            lock (_gate)
            {
                AddAsLatest(_applied, applied);
                // Why without those that were said: a file is applied with everything that was ever
                // changed in it, so a warning on an old change comes back with every save.
                IEnumerable<string> said = run.Outcomes.SelectMany(outcome => ListSaid(outcome.Path));
                AddAsLatest(_warnings, run.Warnings.Except(said).ToArray());
                AddAsLatest(_warnings, run.OneTimeWarnings);
                _warnings.RemoveRange(0, Math.Max(0, _warnings.Count - MaxKeptWarnings));
                RememberAsSaid(run);
            }
        }

        /// <summary>
        /// Takes the warnings of a reload as said, because somebody asked for it and its own response has them.
        /// </summary>
        internal void NoteSaidByReload(HotReloadOnSaveRun run)
        {
            lock (_gate)
            {
                RememberAsSaid(run);
            }
        }

        /// <summary>
        /// Makes the next reload say all its warnings, also those that were said. For when a change was
        /// taken back: made again, it is a new one.
        /// </summary>
        internal void ForgetSaidWarnings()
        {
            lock (_gate)
            {
                _saidByPath.Clear();
            }
        }

        /// <summary>Sets what every response says until it changes.</summary>
        internal void SetState(IReadOnlyList<SavedEditNotLive> notLive, string message)
        {
            lock (_gate)
            {
                _notLive = notLive;
                _message = message;
                // Why taken out again: a script whose later save was refused would otherwise be
                // named as live and as not live in the same response.
                _applied.RemoveAll(path => notLive.Any(entry => entry.File == path));
            }
        }

        internal void Clear()
        {
            lock (_gate)
            {
                _applied.Clear();
                _warnings.Clear();
                _saidByPath.Clear();
                _notLive = Array.Empty<SavedEditNotLive>();
                _message = string.Empty;
            }
        }

        /// <summary>
        /// Takes what is said once and copies what is said every time; null when both are empty.
        /// </summary>
        internal SavedEditsReport Take(bool includesState)
        {
            lock (_gate)
            {
                bool hasState = includesState && (_notLive.Count > 0 || _message.Length > 0);
                if (!hasState && _applied.Count == 0 && _warnings.Count == 0)
                {
                    return null;
                }

                SavedEditsReport report = new SavedEditsReport
                {
                    // Why the latest ones: they are what the reader has just saved.
                    Applied = _applied.Skip(_applied.Count - MaxFilesPerList).ToArray(),
                    AppliedTotal = _applied.Count,
                    Warnings = _warnings.ToArray()
                };
                if (hasState)
                {
                    report.NotLive = _notLive.Take(MaxFilesPerList).Select(Shorten).ToArray();
                    report.NotLiveTotal = _notLive.Count;
                    report.Message = _message;
                }

                _applied.Clear();
                _warnings.Clear();
                return report;
            }
        }

        // Why of every script of the reload: nothing tells which one a warning is about, and the next
        // reload can be one of a part of them.
        private void RememberAsSaid(HotReloadOnSaveRun run)
        {
            foreach (HotReloadOnSaveOutcome outcome in run.Outcomes)
            {
                // Why the earlier ones stay for a script the reload did not go through: that one does not
                // show whether a warning it lacks still holds.
                IEnumerable<string> earlier = outcome.WasProcessed ? Array.Empty<string>() : ListSaid(outcome.Path);
                _saidByPath[outcome.Path] = new HashSet<string>(run.Warnings.Concat(earlier), StringComparer.Ordinal);
            }
        }

        private IEnumerable<string> ListSaid(string path)
        {
            return _saidByPath.TryGetValue(path, out HashSet<string> said) ? said : Enumerable.Empty<string>();
        }

        private static void AddAsLatest(List<string> list, IReadOnlyList<string> entries)
        {
            foreach (string entry in entries)
            {
                list.Remove(entry);
                list.Add(entry);
            }
        }

        private static SavedEditNotLive Shorten(SavedEditNotLive entry)
        {
            string reason = entry.Reason.Replace("\r", string.Empty).Replace('\n', ' ');
            return new SavedEditNotLive
            {
                File = entry.File,
                Reason = reason.Length <= MaxReasonLength
                    ? reason
                    : reason.Substring(0, MaxReasonLength) + Ellipsis
            };
        }
    }
}
