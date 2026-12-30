using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Connects reload on save to this Editor and to its hot-reload tool.
    /// </summary>
    internal sealed class HotReloadOnSaveEditorHost : IHotReloadOnSaveHost
    {
        private readonly HotReloadOnSavePorts _ports;
        private readonly Func<string, bool> _isToolEnabled;
        private readonly Func<HotReloadServices> _getServices;
        private readonly Func<Task<HotReloadSavedSources>> _findSavedSources;
        private bool _isModeUnreadable;

        internal HotReloadOnSaveEditorHost(
            HotReloadOnSavePorts ports,
            Func<string, bool> isToolEnabled,
            Func<HotReloadServices> getServices,
            Func<Task<HotReloadSavedSources>> findSavedSources)
        {
            _ports = ports ?? throw new ArgumentNullException(nameof(ports));
            _isToolEnabled = isToolEnabled ?? throw new ArgumentNullException(nameof(isToolEnabled));
            _getServices = getServices ?? throw new ArgumentNullException(nameof(getServices));
            _findSavedSources = findSavedSources ?? throw new ArgumentNullException(nameof(findSavedSources));
        }

        public bool IsOn
        {
            get => !_isModeUnreadable && ReadMode();
            set
            {
                _ports.StoreMode(value);
                _isModeUnreadable = false;
            }
        }

        public bool IsToolEnabled => _isToolEnabled(UnityCliLoopConstants.TOOL_NAME_HOT_RELOAD);

        // Why both: isPlaying stays true for a moment after somebody has asked to stop.
        public bool IsPlaying => EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode;

        public bool IsTestRunActive => _ports.IsTestRunActive();

        public bool IsCompiling => EditorApplication.isCompiling || EditorApplication.isUpdating;

        public bool IsCompileHeldUntilPlayModeEnds => _ports.IsCompileHeldUntilPlayModeEnds();

        public bool IsInUse => _ports.IsCommandRunning() || IsAnySessionOpen();

        public double Now => EditorApplication.timeSinceStartup;

        public bool HasOpenSession(string toolName)
        {
            return _ports.Sessions.Any(session => session.ToolName == toolName && session.IsOpen());
        }

        public Task<HotReloadSavedSources> FindSavedSourcesAsync()
        {
            return _findSavedSources();
        }

        public async Task<HotReloadOnSaveRun> ReloadAsync(
            IReadOnlyList<HotReloadSavedSource> sources,
            IReadOnlyCollection<string> leftOut)
        {
            HotReloadServices services = _getServices();
            string[] files = sources.Select(source => source.Path).ToArray();
            // Why asked before the run, which takes the changes off, and why only for scripts with one: of a
            // script that was only read, such as one with a constant nobody uses, there is nothing to take off.
            HotReloadRememberedScripts remembered = HotReloadRememberedScripts.Of(services.Domain);
            string[] backAtCompiled = sources
                .Where(source => source.IsBackAtCompiled && remembered.HasChangeOf(source.Path))
                .Select(source => source.Path)
                .ToArray();
            // Why held here: nothing else does while no command runs, and macOS slows down an Editor
            // that is behind the window somebody saves in.
            using (_ports.HoldFullSpeed())
            {
                HotReloadApplyRun run = await HotReloadApplyRunner.RunAsync(
                    services,
                    files,
                    isDefaultSelection: true,
                    leftOut,
                    CancellationToken.None);
                return HotReloadOnSaveRunReader.Read(
                    run.Result,
                    backAtCompiled,
                    isAnyLeftOut: leftOut.Count > 0,
                    HotReloadApplyWarningsAssembler.CollectNeedsCallerAction(
                        run.Result,
                        run.RewireFields,
                        run.UnrestoredWiredValues,
                        EditorApplication.isPlaying,
                        EditorApplication.isPaused),
                    path => HotReloadPatchTargetSupport.ToProjectRelativeScriptPath(services.PackageRootCapture, path));
            }
        }

        public void TakeAlongFromNowOn(string path, string contentHash)
        {
            HotReloadDomain domain = _getServices().Domain;
            // Why not a script hot reload has a record of with this content: it takes the script along for
            // the changes the record stands for, and once they are taken off it must not come back by
            // itself. Why that is not asked of the changes: it has no record of a script of which only a
            // new type is live, and does not take that one along.
            if (domain.AppliedSources.TryGetAppliedSource(path)?.Hash != contentHash)
            {
                domain.CompanionSources.Record(path, contentHash);
            }
        }

        public void Warn(string message)
        {
            // Why without a stack trace: it would name this tool, and the message is about a script.
            Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}", "[UnityCliLoop] " + message);
        }

        public void ReportFailure(Exception failure)
        {
            Debug.LogException(failure);
        }

        // Why an unreadable setting is remembered: the mode is asked for on every update of the Editor,
        // the settings fail the same way each time, and an exception there also keeps the update
        // handlers after this one from running.
        private bool ReadMode()
        {
            try
            {
                return _ports.ReadMode();
            }
            catch (InvalidOperationException exception)
            {
                _isModeUnreadable = true;
                ReportFailure(exception);
                return false;
            }
        }

        // Why by index: it is asked on every update while a session goes on, and a measurement of
        // garbage must not find the enumerator of this tool.
        private bool IsAnySessionOpen()
        {
            for (int index = 0; index < _ports.Sessions.Count; index++)
            {
                if (_ports.Sessions[index].IsOpen())
                {
                    return true;
                }
            }

            return false;
        }
    }
}
