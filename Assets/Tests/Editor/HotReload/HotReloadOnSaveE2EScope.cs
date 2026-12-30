using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Reload on save put together with the real hot reload, which reads edited copies in place of the
    /// test scripts. Play Mode, the clock and the looks at the disk stay those of a fake Editor.
    /// </summary>
    internal sealed class HotReloadOnSaveE2EScope : IDisposable
    {
        private const string ScriptDirectory = "Assets/Tests/Editor/HotReload/";
        private const string AnyTool = "screenshot";
        private const double UpdateSeconds = 0.02;
        private const double MaxSecondsPerSave = 60;

        private readonly HotReloadDomainTestScope _domain = new HotReloadDomainTestScope();
        private readonly Dictionary<string, string> _editedCopyByPath = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly IDisposable _stagesScope;
        private readonly IDisposable _orchestratorScope;
        private readonly HotReloadOnSave _onSave;
        private int _copies;
        private string _takenBackDuringNextReload;
        private Action _beforeNextCommit;

        internal HotReloadOnSaveE2EScope()
        {
            HotReloadAutoRefreshHold.SyncToActiveChanges();
            _stagesScope = HotReloadServicesTestScope.BeginWithDependencies(collaborators =>
                HotReloadServicesTestScope.CreateDependenciesWithActionBeforeCommit(collaborators, RunBeforeNextCommit));
            IHotReloadOrchestrator hotReload = HotReloadCompositionRoot.Services.Orchestrator;
            HotReloadStubOrchestrator readingCopies = null;
            readingCopies = new HotReloadStubOrchestrator(async (files, ct) =>
            {
                if (_takenBackDuringNextReload != null)
                {
                    UndoEdit(_takenBackDuringNextReload);
                    _takenBackDuringNextReload = null;
                }

                HotReloadOrchestratorResult result = await hotReload.RunAsync(
                    files,
                    contentPathOverride: null,
                    ct,
                    _editedCopyByPath,
                    isDefaultSelection: true,
                    readingCopies.ReceivedExcludedSiblingPaths);
                Results.Add(result);
                return result;
            });
            _orchestratorScope = HotReloadServicesTestScope.BeginWithOrchestrator(readingCopies);
            HotReloadOnSaveEditorHost editor = new HotReloadOnSaveEditorHost(
                new HotReloadOnSavePorts(
                    () => true,
                    isOn => { },
                    () => false,
                    () => false,
                    () => false,
                    Array.Empty<HotReloadOnSaveSession>(),
                    () => new NoHold()),
                toolName => true,
                () => HotReloadCompositionRoot.Services,
                () => Task.FromResult(new HotReloadSavedSources(Array.Empty<HotReloadSavedSource>(), 0)));
            Host = new HotReloadOnSaveFakeHost
            {
                ReloadsWith = editor.ReloadAsync,
                TakesAlongWith = editor.TakeAlongFromNowOn,
                FindsTakenBackWith = FindTakenBack
            };
            _onSave = new HotReloadOnSave(Host);
        }

        internal HotReloadOnSaveFakeHost Host { get; }

        internal List<HotReloadOrchestratorResult> Results { get; } = new List<HotReloadOrchestratorResult>();

        internal static string PathOf(string fileName)
        {
            return ScriptDirectory + fileName;
        }

        /// <summary>The compiled source of a test script, with the line ends the tests write.</summary>
        internal static string ReadSource(string fileName)
        {
            return File.ReadAllText(PathOf(fileName)).Replace("\r\n", "\n");
        }

        /// <summary>Saves the scripts at once and returns what the next command would say about them.</summary>
        internal Task<SavedEditsReport> SaveAsync(params (string FileName, string Source)[] scripts)
        {
            foreach ((string fileName, string source) in scripts)
            {
                Host.Save(PathOf(fileName), WriteCopy(fileName, source));
            }

            return AnswerNextCommandAsync();
        }

        /// <summary>
        /// Saves what Unity compiled over an edit, together with other scripts, and returns what the next
        /// command would say.
        /// </summary>
        internal Task<SavedEditsReport> TakeBackAsync(
            string fileName,
            params (string FileName, string Source)[] savedWithIt)
        {
            UndoEdit(fileName);
            return SaveAsync(savedWithIt);
        }

        /// <summary>
        /// Saves what Unity compiled over an edit when the next reload has begun, so that neither the look
        /// before it nor what was given to it knows of that.
        /// </summary>
        internal void TakeBackDuringNextReload(string fileName)
        {
            _takenBackDuringNextReload = fileName;
        }

        /// <summary>
        /// Saves a script once the next reload has read and compiled it, so that the reload finds before it
        /// applies anything that it is about to apply an older one.
        /// </summary>
        internal void SaveBeforeNextCommit(string fileName, string source)
        {
            _beforeNextCommit = () =>
            {
                string copy = _editedCopyByPath[PathOf(fileName)];
                File.WriteAllText(copy, source);
                Host.Save(PathOf(fileName), HashOf(copy));
            };
        }

        private void RunBeforeNextCommit()
        {
            Action action = _beforeNextCommit;
            _beforeNextCommit = null;
            action?.Invoke();
        }

        private void UndoEdit(string fileName)
        {
            Host.UndoReloadedEdit(PathOf(fileName), WriteCopy(fileName, File.ReadAllText(PathOf(fileName))));
        }

        // As the looks at the disk decide it, which know what hot reload goes by.
        private static HotReloadSavedSource FindTakenBack(string path, string contentHash, double secondsSinceWritten)
        {
            HotReloadRememberedScripts remembered =
                HotReloadRememberedScripts.Of(HotReloadCompositionRoot.Services.Domain);
            return remembered.GoesByOtherContent(path, contentHash)
                ? HotReloadSavedSource.BackAtCompiled(
                    path,
                    contentHash,
                    secondsSinceWritten,
                    remembered.HasLiveChangeOf(path))
                : null;
        }

        // Returns the hash of what the copy holds.
        private string WriteCopy(string fileName, string source)
        {
            _copies++;
            string copy = HotReloadTestSourceWriter.WriteEditedSource("OnSave" + _copies + fileName, source);
            _editedCopyByPath[PathOf(fileName)] = copy;
            return HashOf(copy);
        }

        private static string HashOf(string copy)
        {
            return new HotReloadSourceContentHasher().ComputeContentHash(File.ReadAllBytes(copy));
        }

        private async Task<SavedEditsReport> AnswerNextCommandAsync()
        {
            Task live = _onSave.BringSavedEditsLiveAsync(AnyTool, CancellationToken.None);
            DateTime limit = DateTime.UtcNow.AddSeconds(MaxSecondsPerSave);
            while (!live.IsCompleted)
            {
                Assert.That(DateTime.UtcNow, Is.LessThan(limit), "The save must have been answered by now.");
                await Task.Yield();
                Host.Pass(UpdateSeconds);
                _onSave.Tick();
            }

            Assert.That(live.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(Host.Failures, Is.Empty);
            return _onSave.TakeReport(AnyTool) ?? new SavedEditsReport();
        }

        public void Dispose()
        {
            _orchestratorScope.Dispose();
            _stagesScope.Dispose();
            _domain.Dispose();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        private sealed class NoHold : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
