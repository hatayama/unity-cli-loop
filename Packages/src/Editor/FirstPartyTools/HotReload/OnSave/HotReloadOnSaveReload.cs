using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Brings one set of saved scripts live, from the first reload to what became of every script.
    /// </summary>
    /// <remarks>
    /// Why it can take more than one reload: hot reload applies the scripts of an assembly together or
    /// not at all, so a script that is broken for a while would keep every other edit of its assembly
    /// out of the game. The scripts that were only held back are therefore reloaded without it.
    /// </remarks>
    internal sealed class HotReloadOnSaveReload
    {
        private readonly IHotReloadOnSaveHost _host;
        private readonly List<string> _leftOut = new List<string>();
        private IReadOnlyList<HotReloadSavedSource> _given;
        private Task<HotReloadOnSaveRun> _running;
        private HotReloadOnSaveRun _finished = new HotReloadOnSaveRun(
            Array.Empty<HotReloadOnSaveOutcome>(),
            Array.Empty<string>(),
            isEditorNotReady: false);

        internal HotReloadOnSaveReload(IHotReloadOnSaveHost host, IReadOnlyList<HotReloadSavedSource> sources)
        {
            _host = host;
            Sources = sources;
            Start(sources);
        }

        /// <summary>The scripts to bring live.</summary>
        internal IReadOnlyList<HotReloadSavedSource> Sources { get; }

        /// <summary>
        /// Takes the work one step further, and returns what became of the scripts once it is done and
        /// null until then. A script Unity was not ready for has no outcome.
        /// </summary>
        /// <param name="mayStartAnother">Whether the held back scripts may still go live. If not, the reload ends with what it has.</param>
        internal HotReloadOnSaveRun Continue(bool mayStartAnother)
        {
            while (_running.IsCompleted)
            {
                HotReloadOnSaveRun run = ReadRun(_running);
                _finished = JoinWithFinished(run);
                HotReloadSavedSource[] heldBack = SelectHeldBack(run);
                string[] refused = SelectRefused(run);
                // Why not when nothing more can be left out: the next reload would be this one again.
                if (!mayStartAnother || run.IsEditorNotReady || heldBack.Length == 0 || refused.Length == 0)
                {
                    return _finished;
                }

                _leftOut.AddRange(refused);
                Start(heldBack);
            }

            return null;
        }

        private void Start(IReadOnlyList<HotReloadSavedSource> sources)
        {
            _given = sources;
            _running = _host.ReloadAsync(sources, _leftOut.ToArray());
        }

        private HotReloadSavedSource[] SelectHeldBack(HotReloadOnSaveRun run)
        {
            HashSet<string> heldBack = new HashSet<string>(
                run.Outcomes
                    .Where(outcome => outcome.Kind == HotReloadOnSaveOutcomeKind.HeldBack)
                    .Select(outcome => outcome.Path),
                StringComparer.Ordinal);
            return _given.Where(source => heldBack.Contains(source.Path)).ToArray();
        }

        // Why also a script the reload took along by itself: it would come along with the next one too
        // and hold the same scripts back again.
        private string[] SelectRefused(HotReloadOnSaveRun run)
        {
            return run.Outcomes
                .Where(outcome => outcome.Kind == HotReloadOnSaveOutcomeKind.NotLive)
                .Select(outcome => outcome.Path)
                .Except(_leftOut, StringComparer.Ordinal)
                .ToArray();
        }

        private HotReloadOnSaveRun JoinWithFinished(HotReloadOnSaveRun run)
        {
            HotReloadOnSaveOutcome[] decided = run.Outcomes.Where(outcome => IsDecision(outcome, run)).ToArray();
            HashSet<string> replacedPaths = new HashSet<string>(
                _given.Select(source => source.Path).Concat(decided.Select(outcome => outcome.Path)),
                StringComparer.Ordinal);
            // Why without the warnings of a reload that decided nothing: it is made up for as a whole
            // and says them then. Why not so what has happened: no later reload says that.
            IReadOnlyList<string> warnings = decided.Length > 0 ? run.Warnings : Array.Empty<string>();
            return new HotReloadOnSaveRun(
                _finished.Outcomes.Where(outcome => !replacedPaths.Contains(outcome.Path)).Concat(decided).ToArray(),
                _finished.Warnings.Union(warnings, StringComparer.Ordinal).ToArray(),
                run.IsEditorNotReady,
                _finished.OneTimeWarnings.Concat(run.OneTimeWarnings).ToArray());
        }

        // Whether the outcome is the last word on the script so far.
        private bool IsDecision(HotReloadOnSaveOutcome outcome, HotReloadOnSaveRun run)
        {
            switch (outcome.Kind)
            {
                case HotReloadOnSaveOutcomeKind.Applied:
                    return true;
                case HotReloadOnSaveOutcomeKind.NothingToApply:
                    // Why not after it was applied: the later reload took it along and found it so.
                    return !WasApplied(outcome.Path);
                default:
                    // Why no refusal of a script a later reload took along: the script is as it was
                    // before, and only the scripts that are left out can have caused the refusal.
                    return !run.IsEditorNotReady && (_leftOut.Count == 0 || IsGiven(outcome.Path));
            }
        }

        private bool WasApplied(string path)
        {
            return _finished.Outcomes.Any(outcome =>
                outcome.Path == path && outcome.Kind == HotReloadOnSaveOutcomeKind.Applied);
        }

        private bool IsGiven(string path)
        {
            return _given.Any(source => source.Path == path);
        }

        // A reload that broke down is a refusal of everything it was given: it has to be said, and
        // it must not be repeated with every look.
        private HotReloadOnSaveRun ReadRun(Task<HotReloadOnSaveRun> reload)
        {
            if (reload.Status == TaskStatus.RanToCompletion)
            {
                return RefuseLeftOut(reload.Result);
            }

            Exception failure = HotReloadOnSaveFailure.Of(reload);
            _host.ReportFailure(failure);
            string reason = string.Format(
                CultureInfo.InvariantCulture,
                HotReloadOnSaveTexts.ReloadFailedFormat,
                failure.Message);
            return new HotReloadOnSaveRun(
                _given.Select(source => HotReloadOnSaveOutcome.NotLive(source.Path, null, reason)).ToArray(),
                Array.Empty<string>(),
                isEditorNotReady: false);
        }

        // Why checked: a script the reload says nothing about would count as not tried, and every
        // look after it would start the same reload again.
        private HotReloadOnSaveRun RefuseLeftOut(HotReloadOnSaveRun run)
        {
            string[] leftOut = _given
                .Select(source => source.Path)
                .Except(run.Outcomes.Select(outcome => outcome.Path), StringComparer.Ordinal)
                .ToArray();
            if (leftOut.Length == 0 || run.IsEditorNotReady)
            {
                return run;
            }

            _host.ReportFailure(new InvalidOperationException(
                "A reload must say what became of every script it was given: " + string.Join(", ", leftOut)));
            return new HotReloadOnSaveRun(
                run.Outcomes
                    .Concat(leftOut.Select(path =>
                        HotReloadOnSaveOutcome.NotLive(path, null, HotReloadOnSaveTexts.LeftOutReason)))
                    .ToArray(),
                run.Warnings,
                isEditorNotReady: false,
                run.OneTimeWarnings);
        }
    }
}
