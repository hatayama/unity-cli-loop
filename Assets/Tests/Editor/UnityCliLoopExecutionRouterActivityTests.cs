using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the execution router holds an operating-system activity for exactly the length of each
    /// tool or internal bridge command, and never for the editor status or cancel answers.
    /// </summary>
    public sealed class UnityCliLoopExecutionRouterActivityTests
    {
        [TearDown]
        public void TearDown()
        {
            UnityCliLoopEditorStateSnapshot.ClearForTesting();
        }

        /// <summary>
        /// Verifies the activity stays held while a tool's task is still pending, and ends only once the
        /// tool completes, so an asynchronous command is covered for its whole length.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_Tool_HoldsTheActivityWhileTheToolIsPending_AndReleasesItWhenItCompletes()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            PendingTool tool = new PendingTool(api);
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker(), tool);

            Task<UnityCliLoopToolResponse> run = router.ExecuteAsync(
                PendingTool.Name,
                new JObject(),
                CancellationToken.None);
            try
            {
                // Why these are read before the tool completes: a router that released the hold before
                // awaiting the tool would already show the activity as ended here. A tool that completes
                // synchronously cannot tell the two apart, because the whole call finishes before it returns.
                Assert.That(run.IsCompleted, Is.False);
                Assert.That(tool.LiveCountWhileRunning, Is.EqualTo(1));
                Assert.That(api.LiveCount, Is.EqualTo(1));
                Assert.That(api.EndedTokens, Is.Empty);
            }
            finally
            {
                // Why in finally: a failed assertion must not leave the tool's task pending.
                tool.Complete(new ActivityTestResponse());
            }

            UnityCliLoopToolResponse response = await run;

            Assert.That(response, Is.InstanceOf<ActivityTestResponse>());
            Assert.That(api.BeginCount, Is.EqualTo(1));
            Assert.That(api.EndedTokens.Count, Is.EqualTo(1));
            Assert.That(api.LiveCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies a tool does not start until the domain's tools cache write ends, while the editor status
        /// answer does not wait for it and reports no Editor state until the write ends, because the CLI
        /// reads that cache from disk for its next command.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_Tool_WaitsForTheToolsCacheWrite_WhileEditorStatusDoesNot()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            PendingTool tool = new PendingTool(api);
            TaskCompletionSource<bool> backgroundWrite = new TaskCompletionSource<bool>();
            ToolCatalogCachePublisher publisher = new ToolCatalogCachePublisher(_ => backgroundWrite.Task);
            publisher.StartWrite(Array.Empty<ToolInfo>(), () => new HashSet<string>(), "unused-tools.json");
            UnityCliLoopExecutionRouter router = CreateRouterWaitingFor(
                publisher,
                api,
                new EditorDialogTracker(),
                tool);
            UnityCliLoopEditorStateSnapshot.SetPlayStateForTesting(isPlaying: false, isPaused: false);
            UnityCliLoopEditorStateSnapshot.SetCompileStateForTesting(isCompiling: false, isCompileHeldUntilPlayModeEnds: false, isUpdating: false);

            Task<UnityCliLoopToolResponse> run = router.ExecuteAsync(
                PendingTool.Name,
                new JObject(),
                CancellationToken.None);
            try
            {
                Task<UnityCliLoopToolResponse> statusWhileWriting = router.ExecuteAsync(
                    UnityCliLoopConstants.COMMAND_NAME_GET_EDITOR_STATUS,
                    new JObject(),
                    CancellationToken.None);

                // Why check completion before awaiting: a status answer that waited for the write would
                // otherwise hang here, before the finally below can release the write.
                Assert.That(statusWhileWriting.IsCompleted, Is.True);
                GetEditorStatusResponse status = await statusWhileWriting as GetEditorStatusResponse;
                Assert.That(status, Is.Not.Null);
                Assert.That(status.HasEditorState, Is.False);
                Assert.That(run.IsCompleted, Is.False);
                Assert.That(tool.LiveCountWhileRunning, Is.Null);
            }
            finally
            {
                // Why in finally: a failed assertion must not leave the gate or the tool pending.
                backgroundWrite.SetResult(true);
                tool.Complete(new ActivityTestResponse());
            }

            UnityCliLoopToolResponse response = await run;
            GetEditorStatusResponse statusAfterWrite = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_GET_EDITOR_STATUS,
                new JObject(),
                CancellationToken.None) as GetEditorStatusResponse;

            Assert.That(response, Is.InstanceOf<ActivityTestResponse>());
            Assert.That(tool.LiveCountWhileRunning, Is.Not.Null);
            Assert.That(statusAfterWrite.HasEditorState, Is.True);
        }

        /// <summary>
        /// Verifies a tool request canceled while the tools cache is still being written ends at once as
        /// canceled, without starting the tool, instead of staying pending until the write ends.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_Tool_WhenCanceledWhileWaitingForTheToolsCacheWrite_EndsWithoutWaiting()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            PendingTool tool = new PendingTool(api);
            TaskCompletionSource<bool> backgroundWrite = new TaskCompletionSource<bool>();
            ToolCatalogCachePublisher publisher = new ToolCatalogCachePublisher(_ => backgroundWrite.Task);
            publisher.StartWrite(Array.Empty<ToolInfo>(), () => new HashSet<string>(), "unused-tools.json");
            UnityCliLoopExecutionRouter router = CreateRouterWaitingFor(
                publisher,
                api,
                new EditorDialogTracker(),
                tool);
            CancellationTokenSource cancellation = new CancellationTokenSource();

            Task<UnityCliLoopToolResponse> run = router.ExecuteAsync(
                PendingTool.Name,
                new JObject(),
                cancellation.Token);
            bool endedBeforeTheWrite;
            try
            {
                cancellation.Cancel();
                // Why yield once: the router resumes through the main-thread queue, so its cancellation
                // runs before this test resumes.
                await Task.Yield();
                endedBeforeTheWrite = run.IsCompleted;
            }
            finally
            {
                // Why in finally: a router that ignored the cancellation must not stay pending forever.
                backgroundWrite.SetResult(true);
                tool.Complete(new ActivityTestResponse());
                cancellation.Dispose();
            }

            Assert.That(endedBeforeTheWrite, Is.True);
            Assert.That(run.IsCanceled, Is.True);
            Assert.That(tool.LiveCountWhileRunning, Is.Null);
        }

        /// <summary>
        /// Verifies a tool that throws still releases its activity, and the caller sees the tool's exception.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_ToolThrows_ReleasesTheActivity_AndRethrows()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker(), new ThrowingTool());

            Exception caught = null;
            try
            {
                await router.ExecuteAsync(ThrowingTool.Name, new JObject(), CancellationToken.None);
            }
            catch (Exception exception)
            {
                caught = exception;
            }

            Assert.That(caught, Is.InstanceOf<InvalidOperationException>());
            Assert.That(caught.Message, Is.EqualTo(ThrowingTool.FailureMessage));
            Assert.That(api.BeginCount, Is.EqualTo(1));
            Assert.That(api.EndedTokens.Count, Is.EqualTo(1));
            Assert.That(api.LiveCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies an internal bridge command canceled before it starts releases its activity, and the
        /// caller still sees the cancellation.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_InternalCommandCanceledBeforeItStarts_ReleasesTheActivity()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker());

            // Why the exception is caught into a variable: a test that ends Canceled is recorded as passed.
            Exception caught = null;
            try
            {
                await router.ExecuteAsync(
                    UnityCliLoopConstants.COMMAND_NAME_GET_VERSION,
                    new JObject(),
                    new CancellationToken(true));
            }
            catch (Exception exception)
            {
                caught = exception;
            }

            Assert.That(caught, Is.InstanceOf<OperationCanceledException>());
            Assert.That(api.BeginCount, Is.EqualTo(1));
            Assert.That(api.EndedTokens.Count, Is.EqualTo(1));
            Assert.That(api.LiveCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies the editor status answer starts no activity, because it must answer even while the
        /// Editor main thread is blocked and so stays free of anything that can block or fail.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_EditorStatus_DoesNotBeginAnActivity()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker());

            UnityCliLoopToolResponse response = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_GET_EDITOR_STATUS,
                new JObject(),
                CancellationToken.None);

            Assert.That(response, Is.InstanceOf<GetEditorStatusResponse>());
            Assert.That(api.BeginCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies the editor status answer carries the dialogs the tracker recorded as open, with each
        /// dialog's title, message, and buttons, so uloop status can name the dialog that blocks Unity.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_EditorStatus_ReturnsTheDialogsTheTrackerRecordedAsOpen()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            EditorDialogTracker dialogTracker = new EditorDialogTracker();
            dialogTracker.RecordShown(1, "Save scene?", "Your changes will be lost.", new[] { "Save", "Cancel" });
            UnityCliLoopExecutionRouter router = CreateRouter(api, dialogTracker);

            UnityCliLoopToolResponse response = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_GET_EDITOR_STATUS,
                new JObject(),
                CancellationToken.None);

            GetEditorStatusResponse status = (GetEditorStatusResponse)response;
            Assert.That(status.OpenDialogs.Length, Is.EqualTo(1));
            Assert.That(status.OpenDialogs[0].Title, Is.EqualTo("Save scene?"));
            Assert.That(status.OpenDialogs[0].Message, Is.EqualTo("Your changes will be lost."));
            Assert.That(status.OpenDialogs[0].Buttons, Is.EqualTo(new[] { "Save", "Cancel" }));
        }

        /// <summary>
        /// Verifies the editor status answer carries this Editor's own process ID, so uloop status can
        /// read its windows without searching the process list.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_EditorStatus_ReportsTheEditorProcessId()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker());

            UnityCliLoopToolResponse response = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_GET_EDITOR_STATUS,
                new JObject(),
                CancellationToken.None);

            GetEditorStatusResponse status = (GetEditorStatusResponse)response;
            using (System.Diagnostics.Process editorProcess = System.Diagnostics.Process.GetCurrentProcess())
            {
                Assert.That(status.ProcessId, Is.EqualTo(editorProcess.Id));
            }
        }

        /// <summary>
        /// Verifies the cancel-running-tool answer starts no activity, because it must answer while a
        /// tool blocks the Editor main thread.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_CancelRunningTool_DoesNotBeginAnActivity()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker());

            UnityCliLoopToolResponse response = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_CANCEL_RUNNING_TOOL,
                new JObject(),
                CancellationToken.None);

            Assert.That(response, Is.InstanceOf<CancelRunningToolResponse>());
            Assert.That(api.BeginCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies the report-blocking-dialog answer starts no activity, because it must answer while a
        /// dialog holds the Editor main thread.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_ReportBlockingDialog_DoesNotBeginAnActivity()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker());

            UnityCliLoopToolResponse response = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_REPORT_BLOCKING_DIALOG,
                new JObject(),
                CancellationToken.None);

            Assert.That(response, Is.InstanceOf<ReportBlockingDialogResponse>());
            Assert.That(api.BeginCount, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies the report-blocking-dialog answer reaches the main-thread watchdog once, through the
        /// registrar and the execution service, with the command name the CLI sent. Without it Unity
        /// silently keeps its 30-second answer.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_ReportBlockingDialog_TellsTheWatchdogOnce()
        {
            CountingWatchdog watchdog = new CountingWatchdog();
            UnityCliLoopToolRegistrarService registrarService = new UnityCliLoopToolRegistrarService(
                new EmptyInternalToolNameProvider(),
                new AlwaysEnabledToolSettingsPort(),
                new UnityCliLoopToolExecutionService(new NoOpEditorRuntimeStatePort(), null, watchdog),
                () => Array.Empty<IUnityCliLoopTool>());
            UnityCliLoopExecutionRouter router = new UnityCliLoopExecutionRouter(
                registrarService,
                new EditorExecutionActivity(new RecordingProcessActivityApi()),
                new EditorDialogTracker(),
                ToolCatalogCachePublisher.CreateForEditor());

            await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_REPORT_BLOCKING_DIALOG,
                new JObject { ["ToolName"] = "get-logs" },
                CancellationToken.None);

            Assert.That(watchdog.ReportCount, Is.EqualTo(1));
            Assert.That(watchdog.LastToolName, Is.EqualTo("get-logs"));
        }

        /// <summary>
        /// Verifies a report whose params are not an object is taken as a report without a name instead
        /// of failing, so the CLI keeps reporting and no request is failed early.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_ReportBlockingDialogWithNonObjectParams_IsTakenWithoutAName()
        {
            CountingWatchdog watchdog = new CountingWatchdog();
            UnityCliLoopToolRegistrarService registrarService = new UnityCliLoopToolRegistrarService(
                new EmptyInternalToolNameProvider(),
                new AlwaysEnabledToolSettingsPort(),
                new UnityCliLoopToolExecutionService(new NoOpEditorRuntimeStatePort(), null, watchdog),
                () => Array.Empty<IUnityCliLoopTool>());
            UnityCliLoopExecutionRouter router = new UnityCliLoopExecutionRouter(
                registrarService,
                new EditorExecutionActivity(new RecordingProcessActivityApi()),
                new EditorDialogTracker(),
                ToolCatalogCachePublisher.CreateForEditor());

            UnityCliLoopToolResponse response = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_REPORT_BLOCKING_DIALOG,
                new JArray("get-logs"),
                CancellationToken.None);

            Assert.That(response, Is.InstanceOf<ReportBlockingDialogResponse>());
            Assert.That(watchdog.LastToolName, Is.Empty);
        }

        /// <summary>
        /// Verifies an internal bridge command holds one activity and ends it when the command returns.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_InternalCommand_HoldsAndReleasesAnActivity()
        {
            RecordingProcessActivityApi api = new RecordingProcessActivityApi();
            UnityCliLoopExecutionRouter router = CreateRouter(api, new EditorDialogTracker());

            UnityCliLoopToolResponse response = await router.ExecuteAsync(
                UnityCliLoopConstants.COMMAND_NAME_GET_VERSION,
                new JObject(),
                CancellationToken.None);

            Assert.That(response, Is.InstanceOf<GetVersionResponse>());
            Assert.That(api.BeginCount, Is.EqualTo(1));
            Assert.That(api.EndedTokens.Count, Is.EqualTo(1));
            Assert.That(api.LiveCount, Is.EqualTo(0));
        }

        private static UnityCliLoopExecutionRouter CreateRouter(
            RecordingProcessActivityApi api,
            EditorDialogTracker dialogTracker,
            params IUnityCliLoopTool[] tools)
        {
            return CreateRouterWaitingFor(
                ToolCatalogCachePublisher.CreateForEditor(),
                api,
                dialogTracker,
                tools);
        }

        private static UnityCliLoopExecutionRouter CreateRouterWaitingFor(
            ToolCatalogCachePublisher toolCatalogCachePublisher,
            RecordingProcessActivityApi api,
            EditorDialogTracker dialogTracker,
            params IUnityCliLoopTool[] tools)
        {
            UnityCliLoopToolRegistrarService registrarService = new UnityCliLoopToolRegistrarService(
                new EmptyInternalToolNameProvider(),
                new AlwaysEnabledToolSettingsPort(),
                new UnityCliLoopToolExecutionService(new NoOpEditorRuntimeStatePort()),
                () => tools);
            return new UnityCliLoopExecutionRouter(
                registrarService,
                new EditorExecutionActivity(api),
                dialogTracker,
                toolCatalogCachePublisher);
        }

        /// <summary>
        /// Watchdog that only counts the dialog reports it receives and keeps the last reported name.
        /// </summary>
        private sealed class CountingWatchdog : IMainThreadEntryWatchdog
        {
            public int ReportCount { get; private set; }

            public string LastToolName { get; private set; }

            public Task GuardAsync(ToolExecutionLease lease, CancellationToken stop)
            {
                return Task.CompletedTask;
            }

            public void ReportBlockingDialog(string toolName)
            {
                ReportCount++;
                LastToolName = toolName;
            }
        }

        /// <summary>
        /// Tool whose task stays pending until the test completes it, and that records how many
        /// activities were live when it started.
        /// </summary>
        private sealed class PendingTool : IUnityCliLoopTool
        {
            public const string Name = "activity-pending-test";

            private readonly RecordingProcessActivityApi _api;
            private readonly TaskCompletionSource<UnityCliLoopToolResponse> _completion =
                new TaskCompletionSource<UnityCliLoopToolResponse>();

            public PendingTool(RecordingProcessActivityApi api)
            {
                _api = api;
            }

            public int? LiveCountWhileRunning { get; private set; }

            public string ToolName => Name;

            public ToolParameterSchema ParameterSchema => new ToolParameterSchema();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                LiveCountWhileRunning = _api.LiveCount;
                return _completion.Task;
            }

            public void Complete(UnityCliLoopToolResponse response)
            {
                _completion.TrySetResult(response);
            }
        }

        /// <summary>
        /// Tool whose execution fails.
        /// </summary>
        private sealed class ThrowingTool : IUnityCliLoopTool
        {
            public const string Name = "activity-throwing-test";
            public const string FailureMessage = "tool failed in this test";

            public string ToolName => Name;

            public ToolParameterSchema ParameterSchema => new ToolParameterSchema();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromException<UnityCliLoopToolResponse>(new InvalidOperationException(FailureMessage));
            }
        }

        /// <summary>
        /// Response returned by the test tools.
        /// </summary>
        private sealed class ActivityTestResponse : UnityCliLoopToolResponse
        {
        }
    }
}
