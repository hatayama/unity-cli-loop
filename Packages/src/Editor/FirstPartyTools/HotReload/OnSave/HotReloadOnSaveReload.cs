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
        private IReadOnlyList<HotReloadSavedSource> _given;
        private Task<HotReloadOnSaveRun> _running;
        private HotReloadOnSaveRun _finished;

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
        /// null until then.
        /// </summary>
        /// <param name="mayStartAnother">Whether the held back scripts may still go live. If not, the reload ends with what it has.</param>
        internal HotReloadOnSaveRun Continue(bool mayStartAnother)
        {
            while (_running.IsCompleted)
            {
                HotReloadOnSaveRun run = ReadRun(_running);
                _finished = _finished == null ? run : JoinWithFinished(run);
                HotReloadSavedSource[] heldBack = SelectHeldBack(run);
                // Why not when it is all of them: the script they wait for is one the reload took along
                // by itself, so the next one would end the same way.
                if (!mayStartAnother || run.IsEditorNotReady || heldBack.Length == 0 || heldBack.Length == _given.Count)
                {
                    return _finished;
                }

                Start(heldBack);
            }

            return null;
        }

        private void Start(IReadOnlyList<HotReloadSavedSource> sources)
        {
            _given = sources;
            _running = _host.ReloadAsync(sources);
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

        // Why a reload Unity was not ready for leaves the whole set undecided: the scripts it was given
        // have to be tried again, and those before it lose nothing by going along.
        private HotReloadOnSaveRun JoinWithFinished(HotReloadOnSaveRun later)
        {
            HotReloadOnSaveOutcome[] decided = later.Outcomes.Where(IsDecision).ToArray();
            HashSet<string> decidedPaths = new HashSet<string>(
                decided.Select(outcome => outcome.Path),
                StringComparer.Ordinal);
            return new HotReloadOnSaveRun(
                _finished.Outcomes.Where(outcome => !decidedPaths.Contains(outcome.Path)).Concat(decided).ToArray(),
                _finished.Warnings.Union(later.Warnings, StringComparer.Ordinal).ToArray(),
                later.IsEditorNotReady);
        }

        // Whether the outcome replaces what an earlier reload made of the script. Why not always: a
        // reload takes scripts along that it was not given, and leaves some of them as they were.
        private bool IsDecision(HotReloadOnSaveOutcome outcome)
        {
            return outcome.Kind == HotReloadOnSaveOutcomeKind.Applied
                || outcome.Kind == HotReloadOnSaveOutcomeKind.NotLive
                || _given.Any(source => source.Path == outcome.Path);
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
                isEditorNotReady: false);
        }
    }
}
