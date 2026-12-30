using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// An Editor and a disk that a test moves by hand, for reload on save without either.
    /// </summary>
    internal sealed class HotReloadOnSaveFakeHost : IHotReloadOnSaveHost
    {
        internal const string HeldBackReason = "It waits for another one.";
        internal const string CompiledContent = "as compiled";

        private readonly SortedDictionary<string, SavedFile> _files =
            new SortedDictionary<string, SavedFile>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _refusals = new Dictionary<string, string>(StringComparer.Ordinal);
        private TaskCompletionSource<HotReloadSavedSources> _openLook;
        private TaskCompletionSource<HotReloadOnSaveRun> _openReload;
        private HotReloadOnSaveRun _openReloadRun;

        public bool IsOn { get; set; } = true;

        public bool IsToolEnabled { get; set; } = true;

        public bool IsPlaying { get; set; } = true;

        public bool IsTestRunActive
        {
            get
            {
                TestRunQuestions++;
                return HasTestRun;
            }
        }

        public bool IsCompiling { get; set; }

        public bool IsCompileHeldUntilPlayModeEnds { get; set; }

        public bool IsInUse { get; set; }

        public double Now { get; private set; } = 100;

        internal bool HasTestRun { get; set; }

        internal int TestRunQuestions { get; private set; }

        /// <summary>The tool whose recording or measurement goes on, or null.</summary>
        internal string ToolWithOpenSession { get; set; }

        /// <summary>Whether a look stays open until <see cref="FinishLook"/>.</summary>
        internal bool HoldsLooks { get; set; }

        /// <summary>Whether a reload stays open until <see cref="FinishReload"/>.</summary>
        internal bool HoldsReloads { get; set; }

        internal double LookSeconds { get; set; }

        /// <summary>What the next look ends with instead of a result; taken once.</summary>
        internal Exception NextLookFailure { get; set; }

        /// <summary>What the next reload ends with instead of a result; taken once.</summary>
        internal Exception NextReloadFailure { get; set; }

        /// <summary>What the next reload ends with instead of the usual result; taken once.</summary>
        internal HotReloadOnSaveRun NextRun { get; set; }

        /// <summary>What reloads the scripts in place of the made-up results below, or null.</summary>
        internal Func<IReadOnlyList<HotReloadSavedSource>, IReadOnlyCollection<string>, Task<HotReloadOnSaveRun>> ReloadsWith { get; set; }

        /// <summary>
        /// What a look finds of a script that <see cref="UndoReloadedEdit"/> put back, given its path, its
        /// content and its age; null when it does not name the script. By default every look finds that a
        /// change of it was live.
        /// </summary>
        internal Func<string, string, double, HotReloadSavedSource> FindsTakenBackWith { get; set; } =
            (path, content, secondsSinceWritten) =>
                HotReloadSavedSource.BackAtCompiled(path, content, secondsSinceWritten, hadLiveChange: true);

        internal bool RefusesAsNotReady { get; set; }

        /// <summary>
        /// Whether a refused script holds back the others of its reload, as one of the same assembly does.
        /// </summary>
        internal bool RefusesTogether { get; set; }

        /// <summary>The warnings of the next reload that ends with the usual result; taken once.</summary>
        internal IReadOnlyList<string> NextWarnings { get; set; } = Array.Empty<string>();

        /// <summary>What the next reload that ends with the usual result says has happened; taken once.</summary>
        internal IReadOnlyList<string> NextOneTimeWarnings { get; set; } = Array.Empty<string>();

        internal int LookCount { get; private set; }

        /// <summary>The scripts of each reload, joined in the order they were handed over.</summary>
        internal List<string> Reloads { get; } = new List<string>();

        /// <summary>The scripts each reload was told to leave out, joined like those of <see cref="Reloads"/>.</summary>
        internal List<string> LeftOut { get; } = new List<string>();

        /// <summary>The scripts to take along from now on, each with the content it was read with.</summary>
        internal List<string> TakenAlong { get; } = new List<string>();

        /// <summary>What is told about them as well, or null.</summary>
        internal Action<string, string> TakesAlongWith { get; set; }

        internal List<string> ConsoleWarnings { get; } = new List<string>();

        internal List<Exception> Failures { get; } = new List<Exception>();

        internal void Save(string path, string content)
        {
            _files[path] = new SavedFile(content, Now, isBackAtCompiled: false);
        }

        /// <summary>Saves with a write time the clock of the Editor never reaches, as a file server with a wrong clock does.</summary>
        internal void SaveInTheFuture(string path, string content)
        {
            _files[path] = new SavedFile(content, Now + 1_000_000, isBackAtCompiled: false);
        }

        /// <summary>
        /// Puts a script that was reloaded before back to what Unity compiled, which looks report until
        /// <see cref="RemoveFromLooks"/>.
        /// </summary>
        internal void UndoReloadedEdit(string path, string compiledContent)
        {
            _files[path] = new SavedFile(compiledContent, Now, isBackAtCompiled: true);
        }

        /// <summary>Makes a script the last compile holds as it is on disk, so no look reports it.</summary>
        internal void RemoveFromLooks(string path)
        {
            _files.Remove(path);
        }

        /// <summary>Makes every reload of this content of the script end without it.</summary>
        internal void Refuse(string content, string reason)
        {
            _refusals[content] = reason;
        }

        internal void Pass(double seconds)
        {
            Now += seconds;
        }

        internal void FinishLook()
        {
            TaskCompletionSource<HotReloadSavedSources> look = _openLook;
            _openLook = null;
            look.SetResult(DescribeFiles());
        }

        internal void FailLook(Exception failure)
        {
            TaskCompletionSource<HotReloadSavedSources> look = _openLook;
            _openLook = null;
            look.SetException(failure);
        }

        internal void FinishReload()
        {
            TaskCompletionSource<HotReloadOnSaveRun> reload = _openReload;
            _openReload = null;
            reload.SetResult(_openReloadRun);
        }

        public bool HasOpenSession(string toolName)
        {
            return toolName == ToolWithOpenSession;
        }

        public Task<HotReloadSavedSources> FindSavedSourcesAsync()
        {
            LookCount++;
            if (NextLookFailure != null)
            {
                Exception failure = NextLookFailure;
                NextLookFailure = null;
                return Task.FromException<HotReloadSavedSources>(failure);
            }

            if (HoldsLooks)
            {
                _openLook = new TaskCompletionSource<HotReloadSavedSources>();
                return _openLook.Task;
            }

            return Task.FromResult(DescribeFiles());
        }

        public Task<HotReloadOnSaveRun> ReloadAsync(
            IReadOnlyList<HotReloadSavedSource> sources,
            IReadOnlyCollection<string> leftOut)
        {
            Reloads.Add(string.Join(" ", sources.Select(source => source.Path)));
            LeftOut.Add(string.Join(" ", leftOut));
            if (ReloadsWith != null)
            {
                return ReloadsWith(sources, leftOut);
            }

            if (NextReloadFailure != null)
            {
                Exception failure = NextReloadFailure;
                NextReloadFailure = null;
                return Task.FromException<HotReloadOnSaveRun>(failure);
            }

            bool holdsBack = RefusesTogether && sources.Any(source => _refusals.ContainsKey(source.ContentId));
            HotReloadOnSaveRun run = NextRun;
            NextRun = null;
            if (run == null)
            {
                run = new HotReloadOnSaveRun(
                    sources.Select(source => Describe(source, holdsBack)).ToList(),
                    NextWarnings,
                    RefusesAsNotReady,
                    NextOneTimeWarnings);
                NextWarnings = Array.Empty<string>();
                NextOneTimeWarnings = Array.Empty<string>();
            }

            if (!HoldsReloads)
            {
                return Task.FromResult(run);
            }

            _openReload = new TaskCompletionSource<HotReloadOnSaveRun>();
            _openReloadRun = run;
            return _openReload.Task;
        }

        public void TakeAlongFromNowOn(string path, string contentHash)
        {
            TakenAlong.Add(path + " " + contentHash);
            TakesAlongWith?.Invoke(path, contentHash);
        }

        public void Warn(string message)
        {
            ConsoleWarnings.Add(message);
        }

        public void ReportFailure(Exception failure)
        {
            Failures.Add(failure);
        }

        private HotReloadSavedSources DescribeFiles()
        {
            List<HotReloadSavedSource> sources = new List<HotReloadSavedSource>();
            foreach (KeyValuePair<string, SavedFile> file in _files)
            {
                double secondsSinceWritten = Now - file.Value.WrittenAt;
                HotReloadSavedSource source = file.Value.IsBackAtCompiled
                    ? FindsTakenBackWith(file.Key, file.Value.Content, secondsSinceWritten)
                    : HotReloadSavedSource.Changed(file.Key, file.Value.Content, secondsSinceWritten);
                if (source != null)
                {
                    sources.Add(source);
                }
            }

            return new HotReloadSavedSources(sources, LookSeconds);
        }

        private HotReloadOnSaveOutcome Describe(HotReloadSavedSource source, bool holdsBack)
        {
            if (RefusesAsNotReady)
            {
                return HotReloadOnSaveOutcome.NotLive(source.Path, null, "Unity is compiling.");
            }

            if (_refusals.TryGetValue(source.ContentId, out string reason))
            {
                return HotReloadOnSaveOutcome.NotLive(source.Path, source.ContentId, reason);
            }

            if (holdsBack)
            {
                return HotReloadOnSaveOutcome.HeldBack(source.Path, null, HeldBackReason);
            }

            // Why nothing to apply in a script taken back: hot reload has no row for what it takes off.
            return source.IsBackAtCompiled
                ? HotReloadOnSaveOutcome.NothingToApply(source.Path, null)
                : HotReloadOnSaveOutcome.Applied(source.Path, null);
        }

        private readonly struct SavedFile
        {
            internal SavedFile(string content, double writtenAt, bool isBackAtCompiled)
            {
                Content = content;
                WrittenAt = writtenAt;
                IsBackAtCompiled = isBackAtCompiled;
            }

            internal string Content { get; }

            internal double WrittenAt { get; }

            internal bool IsBackAtCompiled { get; }
        }
    }
}
