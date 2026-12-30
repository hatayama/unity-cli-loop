using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reload on save: brings saved scripts live in the running game by itself, lets a command run
    /// only after the save before it is live, and knows which saved edits the game does not run.
    /// </summary>
    /// <remarks>
    /// It compares what the scripts hold with what it tried last, again and again, instead of
    /// reacting to single saves: whatever was missed or refused shows up in the next comparison, so
    /// no lost event can leave the game on old code without anybody knowing.
    /// Call every member except <see cref="TakeReport"/> on the Unity main thread. Its state
    /// changes only there, and only the look at the files and parts of a reload leave that thread.
    /// </remarks>
    public sealed class HotReloadOnSave : ISavedEditsGate
    {
        /// <summary>
        /// The most scripts one reload takes. Above this hot reload itself stops comparing every
        /// changed script of an assembly, so its results get incomplete; and so many changes at once
        /// are a branch switch or a merge, which a compile brings in whole.
        /// </summary>
        public const int MaxFilesPerReload = HotReloadOnSaveLimits.MaxFilesPerReload;

        private readonly IHotReloadOnSaveHost _host;
        private readonly HotReloadOnSaveRecord _record = new HotReloadOnSaveRecord();
        private readonly HotReloadOnSaveReport _report = new HotReloadOnSaveReport();
        private readonly HotReloadOnSaveWaiters _waiters = new HotReloadOnSaveWaiters();

        private bool _isUp;
        private bool? _isPlayModeOfTestRun;
        private bool _leavesChangesToCompile;
        private double _nextLookAt;
        private double _lookStartedAt;
        private Task<HotReloadSavedSources> _look;
        private Task<HotReloadOnSaveRun> _reload;
        private IReadOnlyList<HotReloadSavedSource> _reloading;
        private IReadOnlyList<HotReloadSavedSource> _untriedAtLastLook = Array.Empty<HotReloadSavedSource>();
        private bool _isTooMany;
        private string _message = string.Empty;
        private FinishedReload _lastReload;

        public HotReloadOnSave(IHotReloadOnSaveHost host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
        }

        /// <summary>
        /// Takes the work one step further. Call it on every update of the Editor; while saves do
        /// not go live by themselves it does nothing.
        /// </summary>
        public void Tick()
        {
            bool isActive = FollowHost();
            FinishReload(isActive);
            FinishLook(isActive);
            if (!isActive || _reload != null || _look != null)
            {
                return;
            }

            if (_host.IsCompiling)
            {
                NoteEditorNotReady();
                // Why let go: a compile can last longer than a command may take, and the reload
                // would be refused until it ends.
                _waiters.ReleaseAll();
                return;
            }

            bool isDue = _host.Now >= _nextLookAt && !_host.IsInUse;
            if (isDue || _waiters.HasUnanswered)
            {
                _waiters.AnswerAll();
                _lookStartedAt = _host.Now;
                _look = _host.FindSavedSourcesAsync();
            }
        }

        public Task BringSavedEditsLiveAsync(string toolName, CancellationToken ct)
        {
            // Why not before the command that ends a recording or a measurement: it would contain the
            // reload itself and a last moment of other code.
            return ReadsSavedScriptsItself(toolName) || _host.HasOpenSession(toolName)
                ? WaitForRunningReload(ct)
                : BringEverythingLive(ct);
        }

        public SavedEditsReport TakeReport(string toolName)
        {
            return _report.Take(includesState: !ReadsSavedScriptsItself(toolName));
        }

        /// <summary>
        /// Announces a reload that somebody asked for. Its changes are meant to stay, as they do
        /// without reload on save, so Unity leaves changed scripts alone from now on, even after a
        /// Play Mode whose changes were left to a compile.
        /// </summary>
        public void ExpectRequestedReload()
        {
            FollowHost();
            _leavesChangesToCompile = false;
        }

        /// <summary>
        /// Takes over what a reload that somebody asked for made of the saved scripts, so that the
        /// same content is not tried a second time.
        /// </summary>
        public void RecordRequestedReload(HotReloadOnSaveRun run)
        {
            if (run == null)
            {
                throw new ArgumentNullException(nameof(run));
            }

            if (!FollowHost() || run.IsEditorNotReady)
            {
                return;
            }

            TakeOutcomes(run, Array.Empty<HotReloadSavedSource>(), warnsInConsole: false);
            PublishState();
        }

        /// <summary>
        /// Completes once what was saved before is live or refused, so that --revert-all takes all of
        /// it off.
        /// </summary>
        public Task PrepareRevertAllAsync(CancellationToken ct)
        {
            return BringEverythingLive(ct);
        }

        /// <summary>
        /// Keeps the changes that --revert-all has just taken off from coming back by themselves.
        /// They come back with the next save, as they do with the next hot-reload.
        /// </summary>
        public void RecordRevertAll()
        {
            if (!FollowHost())
            {
                return;
            }

            _record.RefuseAll(HotReloadOnSaveTexts.TakenOffReason);
            _report.Clear();
            PublishState();
        }

        /// <summary>
        /// Whether Unity has to leave changed scripts alone now, instead of compiling them when its
        /// window gets the focus.
        /// </summary>
        /// <param name="hasActiveChanges">Whether hot reload has changed code that a compile would take off.</param>
        public bool HoldsAutoRefresh(bool hasActiveChanges)
        {
            if (FollowHost())
            {
                return true;
            }

            return hasActiveChanges && !_leavesChangesToCompile;
        }

        /// <summary>
        /// Switches the mode on or off for the project and says where it stands then. Scripts saved
        /// before it was switched on go live as if they were saved now.
        /// </summary>
        public HotReloadOnSaveState Switch(bool isOn)
        {
            _host.IsOn = isOn;
            return Describe();
        }

        public HotReloadOnSaveState Describe()
        {
            bool isActive = FollowHost();
            return new HotReloadOnSaveState(
                _host.IsOn,
                isActive,
                _lastReload?.Describe(_host.Now),
                _record.DescribeRefused(),
                _message);
        }

        private Task BringEverythingLive(CancellationToken ct)
        {
            if (!FollowHost())
            {
                return WaitForRunningReload(ct);
            }

            if (_host.IsCompiling)
            {
                NoteEditorNotReady();
                return WaitForRunningReload(ct);
            }

            Task live = _waiters.Add(isAnsweredByRunningWork: false, ct);
            // Why here: the next update of an Editor in the background can be a tenth of a second
            // away, which every command would then take longer.
            Tick();
            return live;
        }

        // Why every command does at least this: the reload would change the code under it, and a
        // requested reload or a compile would work beside it on the same records.
        private Task WaitForRunningReload(CancellationToken ct)
        {
            return _reload == null
                ? Task.CompletedTask
                : _waiters.Add(isAnsweredByRunningWork: true, ct);
        }

        // Why these two: hot-reload applies the saved scripts and compile replaces them, so bringing
        // them live first would do the work twice, and their own responses say what is not live.
        private static bool ReadsSavedScriptsItself(string toolName)
        {
            return toolName == UnityCliLoopConstants.TOOL_NAME_HOT_RELOAD
                || toolName == UnityCliLoopConstants.TOOL_NAME_COMPILE;
        }

        // Starts and ends with the host, whichever member notices it first. Returns whether saves go
        // live by themselves now.
        private bool FollowHost()
        {
            bool isPlaying = _host.IsPlaying;
            if (!isPlaying)
            {
                _isPlayModeOfTestRun = null;
            }

            bool isActive = isPlaying && _host.IsOn && _host.IsToolEnabled && !IsPlayModeOfTestRun();
            if (isActive == _isUp)
            {
                return isActive;
            }

            _isUp = isActive;
            // Why only when Play Mode ends: Unity compiles the scripts then, as it does without
            // reload on save, although the changes of the Play Mode are still active. Switching the
            // mode off in Play Mode keeps them, like the changes of any other hot-reload.
            _leavesChangesToCompile = !isPlaying;
            _nextLookAt = _host.Now;
            if (!isActive)
            {
                ForgetEverything();
            }

            return isActive;
        }

        // Why asked once per Play Mode: a test run starts the Play Mode it needs, which stays its own
        // until it ends, and the answer takes the Editor a search.
        private bool IsPlayModeOfTestRun()
        {
            _isPlayModeOfTestRun ??= _host.IsTestRunActive;
            return _isPlayModeOfTestRun.Value;
        }

        private void ForgetEverything()
        {
            _record.Clear();
            _report.Clear();
            _waiters.AnswerAll();
            // Why not while a reload runs: no command may run beside it. Its end lets them go.
            if (_reload == null)
            {
                _waiters.ReleaseAnswered();
            }

            _untriedAtLastLook = Array.Empty<HotReloadSavedSource>();
            _isTooMany = false;
            _message = string.Empty;
            _lastReload = null;
        }

        private void FinishLook(bool isActive)
        {
            if (_look == null || !_look.IsCompleted)
            {
                return;
            }

            Task<HotReloadSavedSources> look = _look;
            _look = null;
            if (!isActive)
            {
                return;
            }

            if (look.Status == TaskStatus.RanToCompletion)
            {
                TakeLook(look.Result);
                return;
            }

            // Why from the start of the look and not by its own measure: it has none when it fails.
            _nextLookAt = _host.Now + Math.Max(
                HotReloadOnSaveLimits.MinRestAfterFailedLookSeconds,
                (_host.Now - _lookStartedAt) * HotReloadOnSaveLimits.RestPerLookSecond);
            Exception failure = ReadFailure(look);
            string message = string.Format(
                CultureInfo.InvariantCulture,
                HotReloadOnSaveTexts.LookFailedFormat,
                failure.Message);
            // Why once: the cause usually lasts, and every look after it would write the same.
            if (message != _message)
            {
                _host.ReportFailure(failure);
            }

            _message = message;
            PublishState();
            _waiters.ReleaseAnswered();
        }

        private void TakeLook(HotReloadSavedSources found)
        {
            _nextLookAt = _host.Now + Math.Max(
                HotReloadOnSaveLimits.MinRestSeconds,
                found.LookSeconds * HotReloadOnSaveLimits.RestPerLookSecond);
            _record.KeepOnly(found.Sources);
            IReadOnlyList<HotReloadSavedSource> untried = _record.SelectUntried(found.Sources);
            IReadOnlyList<HotReloadSavedSource> notLive = _record.SelectNotLive(found.Sources);
            NoteCount(notLive.Count);
            PublishState();
            if (untried.Count == 0 || _isTooMany)
            {
                _untriedAtLastLook = untried;
                _waiters.ReleaseAnswered();
                return;
            }

            // Why a command skips the moment of quiet: whoever sent it is done with saving.
            bool startsNow = _waiters.HasAnswered || (!_host.IsInUse && HasSettled(untried));
            _untriedAtLastLook = untried;
            if (!startsNow)
            {
                _nextLookAt = _host.Now + HotReloadOnSaveLimits.SettleSeconds;
                return;
            }

            // Why the refused ones too: the script saved now can be what they were missing, such as a
            // method they call.
            _reloading = notLive;
            _reload = _host.ReloadAsync(notLive);
        }

        // Whether nothing was written for a moment, so that the files of one save go live together
        // and no half-written file is read.
        private bool HasSettled(IReadOnlyList<HotReloadSavedSource> untried)
        {
            if (untried.All(source => source.SecondsSinceWritten >= HotReloadOnSaveLimits.SettleSeconds))
            {
                return true;
            }

            // Why the comparison as well: a write time from another clock can lie in the future and
            // would never get old.
            return untried.Count == _untriedAtLastLook.Count
                && untried.Zip(
                    _untriedAtLastLook,
                    (now, before) => now.Path == before.Path && now.ContentId == before.ContentId).All(isSame => isSame);
        }

        // Says in the responses, and once in the Console, that so many scripts are left to a compile.
        private void NoteCount(int notLiveCount)
        {
            bool wasTooMany = _isTooMany;
            _isTooMany = notLiveCount > MaxFilesPerReload;
            _message = _isTooMany
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    HotReloadOnSaveTexts.TooManyFormat,
                    notLiveCount,
                    MaxFilesPerReload)
                : string.Empty;
            if (_isTooMany && !wasTooMany)
            {
                _host.Warn(_message);
            }
        }

        // Says in the responses that saved edits have to wait, whether there are any or not: nobody
        // can look while Unity is not ready. The next look that works takes it back.
        private void NoteEditorNotReady()
        {
            string message = _host.IsCompiling && _host.IsCompileHeldUntilPlayModeEnds
                ? HotReloadOnSaveTexts.CompileHeldMessage
                : HotReloadOnSaveTexts.CompilingMessage;
            // Why only when it changes: a compile that Unity holds back lasts for the whole Play Mode,
            // and this runs with every update of the Editor.
            if (message == _message)
            {
                return;
            }

            _message = message;
            PublishState();
        }

        private void FinishReload(bool isActive)
        {
            if (_reload == null || !_reload.IsCompleted)
            {
                return;
            }

            Task<HotReloadOnSaveRun> reload = _reload;
            IReadOnlyList<HotReloadSavedSource> reloaded = _reloading;
            _reload = null;
            _reloading = null;
            // Why at once: a script can have been saved while the reload ran.
            _nextLookAt = _host.Now;
            HotReloadOnSaveRun run = ReadRun(reload, reloaded);
            if (isActive && run.IsEditorNotReady)
            {
                NoteEditorNotReady();
                _nextLookAt = _host.Now + HotReloadOnSaveLimits.SecondsUntilEditorIsReady;
            }
            else if (isActive)
            {
                TakeOutcomes(run, reloaded, warnsInConsole: true);
                PublishState();
            }

            _waiters.ReleaseAnswered();
        }

        // A reload that broke down is a refusal of everything it was given: it has to be said, and
        // it must not be repeated with every look.
        private HotReloadOnSaveRun ReadRun(
            Task<HotReloadOnSaveRun> reload,
            IReadOnlyList<HotReloadSavedSource> reloaded)
        {
            if (reload.Status == TaskStatus.RanToCompletion)
            {
                return RefuseLeftOut(reload.Result, reloaded);
            }

            Exception failure = ReadFailure(reload);
            _host.ReportFailure(failure);
            string reason = string.Format(
                CultureInfo.InvariantCulture,
                HotReloadOnSaveTexts.ReloadFailedFormat,
                failure.Message);
            return new HotReloadOnSaveRun(
                reloaded.Select(source => HotReloadOnSaveOutcome.NotLive(source.Path, null, reason)).ToList(),
                Array.Empty<string>(),
                isEditorNotReady: false);
        }

        // Why checked: a script the reload says nothing about would count as not tried, and every
        // look after it would start the same reload again.
        private HotReloadOnSaveRun RefuseLeftOut(
            HotReloadOnSaveRun run,
            IReadOnlyList<HotReloadSavedSource> reloaded)
        {
            string[] leftOut = reloaded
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
                    .ToList(),
                run.Warnings,
                isEditorNotReady: false);
        }

        private void TakeOutcomes(
            HotReloadOnSaveRun run,
            IReadOnlyList<HotReloadSavedSource> reloaded,
            bool warnsInConsole)
        {
            // Why the content of the look and not that of the reload: when a script changed between
            // the two, the next look then finds it new and tries it again, which costs little, while
            // the other way round a look could take the same content for new for ever.
            Dictionary<string, string> contentIdByPath =
                reloaded.ToDictionary(source => source.Path, source => source.ContentId, StringComparer.Ordinal);
            List<string> applied = new List<string>();
            List<string> notLive = new List<string>();
            foreach (HotReloadOnSaveOutcome outcome in run.Outcomes)
            {
                bool wasGiven = contentIdByPath.TryGetValue(outcome.Path, out string looked);
                string contentId = wasGiven ? looked : outcome.ContentHash;
                if (string.IsNullOrEmpty(contentId))
                {
                    TakeUnknownContent(outcome);
                    continue;
                }

                if (outcome.Kind == HotReloadOnSaveOutcomeKind.NotLive)
                {
                    notLive.Add(outcome.Path);
                    TakeRefusal(outcome, contentId, warnsInConsole);
                    continue;
                }

                _record.TakeAsLive(outcome.Path, contentId);
                // Why only a script it was given: a reload takes scripts of the same assembly along
                // unchanged, and nobody has saved those.
                if (wasGiven && outcome.Kind == HotReloadOnSaveOutcomeKind.Applied)
                {
                    applied.Add(outcome.Path);
                }
            }

            if (reloaded.Count > 0)
            {
                _lastReload = new FinishedReload(_host.Now, applied, notLive, run.Warnings);
                _report.AddReload(applied, run.Warnings);
            }
        }

        // Nobody knows which content the outcome is about, so the next look decides afresh. Why a
        // refusal is forgotten first: it took off what the script had live, and the look would
        // otherwise find the same content and take it for live still. Why not one that is known
        // already: the script is as it was, and forgetting it would only start another reload.
        private void TakeUnknownContent(HotReloadOnSaveOutcome outcome)
        {
            if (outcome.Kind == HotReloadOnSaveOutcomeKind.NotLive
                && !_record.IsRefusedFor(outcome.Path, outcome.Reason))
            {
                _record.Forget(outcome.Path);
            }
        }

        private void TakeRefusal(HotReloadOnSaveOutcome outcome, string contentId, bool warnsInConsole)
        {
            bool isNews = _record.TakeAsRefused(outcome.Path, contentId, outcome.Reason);
            if (isNews && warnsInConsole)
            {
                _host.Warn(string.Format(
                    CultureInfo.InvariantCulture,
                    HotReloadOnSaveTexts.NotLiveFormat,
                    outcome.Path,
                    outcome.Reason));
            }
        }

        private void PublishState()
        {
            _report.SetState(_record.DescribeRefused(), _message);
        }

        private static Exception ReadFailure(Task task)
        {
            return task.Exception?.GetBaseException() ?? new OperationCanceledException();
        }

        private sealed class FinishedReload
        {
            private readonly double _finishedAt;
            private readonly IReadOnlyList<string> _applied;
            private readonly IReadOnlyList<string> _notLive;
            private readonly IReadOnlyList<string> _warnings;

            internal FinishedReload(
                double finishedAt,
                IReadOnlyList<string> applied,
                IReadOnlyList<string> notLive,
                IReadOnlyList<string> warnings)
            {
                _finishedAt = finishedAt;
                _applied = applied;
                _notLive = notLive;
                _warnings = warnings;
            }

            internal HotReloadOnSaveLastReload Describe(double now)
            {
                return new HotReloadOnSaveLastReload(now - _finishedAt, _applied, _notLive, _warnings);
            }
        }
    }
}
