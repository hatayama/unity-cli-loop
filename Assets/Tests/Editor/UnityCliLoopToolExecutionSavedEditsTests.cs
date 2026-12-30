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
    /// How a command runs on the scripts as they were saved last, and how its response says what
    /// became of them.
    /// </summary>
    public sealed class UnityCliLoopToolExecutionSavedEditsTests
    {
        private ISavedEditsGate _editorGate;
        private SynchronizationContext _editorContext;
        private QueueingDispatcher _dispatcher;
        private FakeGate _gate;
        private RecordingTool _tool;
        private UnityCliLoopToolRegistry _registry;
        private UnityCliLoopToolExecutionService _service;

        [SetUp]
        public void SetUp()
        {
            _editorGate = SavedEditsCoordination.Gate;
            _gate = new FakeGate();
            SavedEditsCoordination.Gate = _gate;
            _dispatcher = new QueueingDispatcher();
            MainThreadSwitcher.RegisterService(_dispatcher);
            // Why no context: every continuation then runs on the thread that completes the wait, so
            // each step is visible right after it.
            _editorContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            _tool = new RecordingTool();
            _registry = ToolRegistryTestFactory.Create();
            _registry.RegisterTool(_tool);
            _service = new UnityCliLoopToolExecutionService(new NoOpEditorRuntimeStatePort());
        }

        [TearDown]
        public void TearDown()
        {
            SynchronizationContext.SetSynchronizationContext(_editorContext);
            EditorMainThreadDispatcher dispatcher = new EditorMainThreadDispatcher();
            MainThreadSwitcher.RegisterService(dispatcher);
            dispatcher.Initialize();
            SavedEditsCoordination.Gate = _editorGate;
        }

        /// <summary>
        /// Verifies that the tool code waits for the saved edits and then runs on the main thread.
        /// </summary>
        [Test]
        public void ExecuteToolAsync_WhileSavedEditsAreBroughtLive_RunsTheToolAfterThem()
        {
            Task<UnityCliLoopToolResponse> execution = Execute(CancellationToken.None);
            _dispatcher.RunQueued();

            Assert.That(_gate.AskedFor, Is.EqualTo(new[] { RecordingTool.Name }));
            Assert.That(_tool.HasRun, Is.False, "before the edits are live");

            _gate.Finish();
            Assert.That(_tool.HasRun, Is.False, "before the main thread is reached again");

            _dispatcher.RunQueued();

            Assert.That(_tool.HasRun, Is.True);
            Assert.That(execution.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        /// <summary>
        /// Verifies that the response carries what became of the saved edits, asked for after the
        /// tool has run so that nothing from its own time is missing.
        /// </summary>
        [Test]
        public void ExecuteToolAsync_WhenThereIsAReport_PutsItIntoTheResponse()
        {
            SavedEditsReport report = new SavedEditsReport { Applied = new[] { "Assets/Player.cs" } };
            _tool.Running = () => _gate.Report = report;

            Task<UnityCliLoopToolResponse> execution = ExecuteToTheEnd();

            Assert.That(execution.Result.SavedEdits, Is.SameAs(report));
        }

        /// <summary>
        /// Verifies that a command cancelled while it waits for saved edits ends without running
        /// the tool.
        /// </summary>
        [Test]
        public void ExecuteToolAsync_WhenCancelledWhileItWaits_DoesNotRunTheTool()
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            Task<UnityCliLoopToolResponse> execution = Execute(cancellation.Token);
            _dispatcher.RunQueued();

            cancellation.Cancel();
            _dispatcher.RunQueued();

            Assert.That(execution.Status, Is.EqualTo(TaskStatus.Canceled));
            Assert.That(_tool.HasRun, Is.False);
        }

        /// <summary>
        /// Verifies that a command runs as before when the hot-reload tool has set up nothing.
        /// </summary>
        [Test]
        public void ExecuteToolAsync_WithoutAGate_RunsTheTool()
        {
            SavedEditsCoordination.Gate = null;

            Task<UnityCliLoopToolResponse> execution = Execute(CancellationToken.None);
            _dispatcher.RunQueued();

            Assert.That(execution.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(execution.Result.SavedEdits, Is.Null);
        }

        /// <summary>
        /// Verifies that a response without anything to say about saved edits looks as it did
        /// before, and that a report leaves out its empty parts.
        /// </summary>
        [Test]
        public void SavedEdits_InTheResponseJson_LeavesOutWhatIsEmpty()
        {
            RecordingResponse silent = new RecordingResponse();
            RecordingResponse telling = new RecordingResponse
            {
                SavedEdits = new SavedEditsReport
                {
                    NotLive = new[] { new SavedEditNotLive { File = "Assets/Player.cs", Reason = "CS1002" } },
                    NotLiveTotal = 1
                }
            };

            Assert.That(ToJson(silent), Is.EqualTo("{\"Success\":true}"));
            Assert.That(
                ToJson(telling),
                Is.EqualTo("{\"SavedEdits\":{\"NotLive\":[{\"File\":\"Assets/Player.cs\",\"Reason\":\"CS1002\"}]},\"Success\":true}"));
        }

        /// <summary>
        /// Verifies that the totals are written when the lists do not name every file.
        /// </summary>
        [Test]
        public void SavedEdits_InTheResponseJson_NamesTheTotalOfAShortenedList()
        {
            RecordingResponse response = new RecordingResponse
            {
                SavedEdits = new SavedEditsReport
                {
                    Applied = new[] { "Assets/A.cs" },
                    AppliedTotal = 12,
                    NotLive = new[] { new SavedEditNotLive { File = "Assets/B.cs", Reason = "CS1002" } },
                    NotLiveTotal = 13,
                    Warnings = new[] { "Awake has run already." },
                    Message = "Run 'uloop compile'."
                }
            };

            JToken report = JObject.Parse(ToJson(response))["SavedEdits"];

            Assert.That((int)report["AppliedTotal"], Is.EqualTo(12));
            Assert.That((int)report["NotLiveTotal"], Is.EqualTo(13));
            Assert.That((string)report["Warnings"][0], Is.EqualTo("Awake has run already."));
            Assert.That((string)report["Message"], Is.EqualTo("Run 'uloop compile'."));
        }

        private Task<UnityCliLoopToolResponse> Execute(CancellationToken ct)
        {
            return _service.ExecuteToolAsync(_registry, RecordingTool.Name, null, ct);
        }

        private Task<UnityCliLoopToolResponse> ExecuteToTheEnd()
        {
            Task<UnityCliLoopToolResponse> execution = Execute(CancellationToken.None);
            _dispatcher.RunQueued();
            _gate.Finish();
            _dispatcher.RunQueued();
            Assert.That(execution.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            return execution;
        }

        private static string ToJson(UnityCliLoopToolResponse response)
        {
            return Newtonsoft.Json.JsonConvert.SerializeObject(
                response,
                UnityCliLoopJsonResponseSerializerSettings.Settings);
        }

        // Runs continuations only when the test lets the main thread turn.
        private sealed class QueueingDispatcher : IMainThreadDispatcher
        {
            private readonly Queue<Action> _queued = new Queue<Action>();
            private bool _isTurning;

            public bool IsMainThread => _isTurning;

            public void Initialize()
            {
            }

            public void AddContinuation(Action continuation)
            {
                _queued.Enqueue(continuation);
            }

            internal void RunQueued()
            {
                _isTurning = true;
                while (_queued.Count > 0)
                {
                    _queued.Dequeue()();
                }

                _isTurning = false;
            }
        }

        private sealed class FakeGate : ISavedEditsGate
        {
            private readonly TaskCompletionSource<bool> _live = new TaskCompletionSource<bool>();

            internal List<string> AskedFor { get; } = new List<string>();

            internal SavedEditsReport Report { get; set; }

            internal void Finish()
            {
                _live.SetResult(true);
            }

            public Task BringSavedEditsLiveAsync(string toolName, CancellationToken ct)
            {
                AskedFor.Add(toolName);
                ct.Register(() => _live.TrySetCanceled(ct));
                return _live.Task;
            }

            public SavedEditsReport TakeReport(string toolName)
            {
                return Report;
            }
        }

        private sealed class RecordingTool : IUnityCliLoopTool
        {
            internal const string Name = "saved-edits-recording-tool";

            public string ToolName => Name;

            public ToolParameterSchema ParameterSchema => new ToolParameterSchema();

            internal bool HasRun { get; private set; }

            internal Action Running { get; set; }

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                Assert.That(MainThreadSwitcher.IsMainThread, Is.True, "tool code belongs to the main thread");
                HasRun = true;
                Running?.Invoke();
                return Task.FromResult<UnityCliLoopToolResponse>(new RecordingResponse());
            }
        }

        private sealed class RecordingResponse : UnityCliLoopToolResponse
        {
        }
    }
}
