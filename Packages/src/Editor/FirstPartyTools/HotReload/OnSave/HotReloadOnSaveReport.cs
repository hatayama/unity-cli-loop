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
        private readonly List<SaidWarning> _said = new List<SaidWarning>();
        private IReadOnlyList<SavedEditNotLive> _notLive = Array.Empty<SavedEditNotLive>();
        private string _message = string.Empty;

        /// <summary>Adds what the next response says once.</summary>
        /// <param name="applied">The saved scripts that went live.</param>
        /// <param name="warnings">What the reload warned about, whether it is news or not.</param>
        /// <param name="livePaths">Every script the reload has found live or made so, saved or not.</param>
        internal void AddReload(
            IReadOnlyList<string> applied,
            IReadOnlyList<string> warnings,
            IReadOnlyList<string> livePaths)
        {
            lock (_gate)
            {
                AddAsLatest(_applied, applied);
                // Why without those that were said: a file is applied with everything that was ever
                // changed in it, so a warning on an old change comes back with every save.
                AddAsLatest(_warnings, warnings.Except(_said.Select(said => said.Text)).ToArray());
                // Why only those of the same scripts: a reload of another assembly, or one that was
                // refused, does not show whether a warning it lacks still holds.
                _said.RemoveAll(said => said.LivePaths.Count == 0 || said.LivePaths.Intersect(livePaths).Any());
                _said.AddRange(warnings.Select(warning => new SaidWarning(warning, livePaths)));
                _warnings.RemoveRange(0, Math.Max(0, _warnings.Count - MaxKeptWarnings));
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
                _said.Clear();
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
                _said.Clear();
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

        private readonly struct SaidWarning
        {
            internal SaidWarning(string text, IReadOnlyList<string> livePaths)
            {
                Text = text;
                LivePaths = livePaths;
            }

            internal string Text { get; }

            // The scripts that were live after the reload that gave the warning.
            internal IReadOnlyList<string> LivePaths { get; }
        }
    }
}
