using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using DynamicExecutionContext = io.github.hatayama.UnityCliLoop.FirstPartyTools.ExecutionContext;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.DynamicCodeToolTests
{
    /// <summary>
    /// Test fixture that verifies what CommandRunner does with the scene changes of a command, with and without --undoable.
    /// </summary>
    [TestFixture]
    public class CommandRunnerSceneChangesTests
    {
        private static readonly TimeSpan CancellationPropagationTimeout = TimeSpan.FromSeconds(10);

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            WrappedDynamicCommandState.ChangeSceneInNextCommand(null);
            WrappedDynamicCommandState.CompleteBlockingCommand();
            UloopDynamicCodePartialResults.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// What: an undoable command that throws leaves nothing in the scene, and the result says so.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenAnUndoableCommandThrows_PutsTheSceneBack()
        {
            WrappedDynamicCommandState.PrepareThrowingCommand(string.Empty, null);
            WrappedDynamicCommandState.ChangeSceneInNextCommand(() => new GameObject("Created"));

            ExecutionResult result = await new CommandRunner().ExecuteAsync(CreateContext(undoable: true));

            Assert.That(result.ErrorMessage, Is.EqualTo("planned failure"));
            Assert.That(result.SceneChanges, Does.StartWith(UndoableSceneChanges.TakenBackMessage));
            Assert.That(GameObject.Find("Created"), Is.Null);
        }

        /// <summary>
        /// What: an undoable command that succeeds keeps its changes until one Undo takes them back.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenAnUndoableCommandSucceeds_OneUndoTakesItBack()
        {
            WrappedDynamicCommandState.PrepareReturningCommand("ready");
            WrappedDynamicCommandState.ChangeSceneInNextCommand(() =>
            {
                new GameObject("First");
                new GameObject("Second");
            });

            ExecutionResult result = await new CommandRunner().ExecuteAsync(CreateContext(undoable: true));

            Assert.That(result.SceneChanges, Does.StartWith(UndoableSceneChanges.OneStepMessage));
            Assert.That(GameObject.Find("First") != null && GameObject.Find("Second") != null, Is.True);
            Undo.PerformUndo();
            Assert.That(GameObject.Find("First") == null && GameObject.Find("Second") == null, Is.True);
        }

        /// <summary>
        /// What: an edit recorded right before an undoable command survives its failure and stays an Undo step of its own.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenAnUndoableCommandThrows_KeepsTheEditBeforeIt()
        {
            GameObject edited = new("Edited");
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(edited.transform, "Move");
            edited.transform.position = Vector3.one;
            Undo.FlushUndoRecordObjects();
            WrappedDynamicCommandState.PrepareThrowingCommand(string.Empty, null);
            WrappedDynamicCommandState.ChangeSceneInNextCommand(() => edited.transform.position = Vector3.one * 9f);

            await new CommandRunner().ExecuteAsync(CreateContext(undoable: true));

            Assert.That(edited.transform.position, Is.EqualTo(Vector3.one));
            Undo.PerformUndo();
            Assert.That(edited.transform.position, Is.EqualTo(Vector3.zero));
        }

        /// <summary>
        /// What: an ordinary command that throws leaves its objects, and the result names them.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenACommandThrows_NamesWhatItLeft()
        {
            WrappedDynamicCommandState.PrepareThrowingCommand(string.Empty, null);
            WrappedDynamicCommandState.ChangeSceneInNextCommand(() => new GameObject("Created"));

            ExecutionResult result = await new CommandRunner().ExecuteAsync(CreateContext(undoable: false));

            Assert.That(result.SceneChanges, Does.Contain("Created").And.Contain("--undoable"));
            Assert.That(GameObject.Find("Created") != null, Is.True);
        }

        /// <summary>
        /// What: an ordinary command that succeeds has nothing to tell, and does not mark the scene as changed.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenACommandSucceeds_SaysNothingAboutTheScene()
        {
            WrappedDynamicCommandState.PrepareReturningCommand("ready");

            ExecutionResult result = await new CommandRunner().ExecuteAsync(CreateContext(undoable: false));

            Assert.That(result.SceneChanges, Is.Null);
            Assert.That(EditorSceneManager.GetActiveScene().isDirty, Is.False);
        }

        /// <summary>
        /// What: an undoable command that ignores its cancellation is taken back at once, with a warning that it goes on.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenAnUndoableCommandIgnoresCancellation_TakesItBackAndWarns()
        {
            WrappedDynamicCommandState.PrepareBlockingCommand();
            WrappedDynamicCommandState.ChangeSceneInNextCommand(() => new GameObject("Created"));

            ExecutionResult result = await ExecuteUndoableAndCancelAsync();

            Assert.That(result.SceneChanges, Does.EndWith(UndoableSceneChanges.StillRunningMessage));
            Assert.That(GameObject.Find("Created"), Is.Null);
        }

        /// <summary>
        /// What: an undoable command that stops on cancellation is taken back together with its own cleanup.
        /// </summary>
        [Test]
        public async Task ExecuteAsync_WhenAnUndoableCommandStopsOnCancellation_TakesBackItsCleanupToo()
        {
            WrappedDynamicCommandState.PrepareCancellableCommand(() => new GameObject("CreatedByCleanup"));
            WrappedDynamicCommandState.ChangeSceneInNextCommand(() => new GameObject("Created"));

            ExecutionResult result = await ExecuteUndoableAndCancelAsync();

            Assert.That(result.SceneChanges, Does.StartWith(UndoableSceneChanges.TakenBackMessage));
            Assert.That(result.SceneChanges, Does.Not.Contain(UndoableSceneChanges.StillRunningMessage));
            Assert.That(EditorSceneManager.GetActiveScene().rootCount, Is.Zero);
        }

        private static async Task<ExecutionResult> ExecuteUndoableAndCancelAsync()
        {
            using CancellationTokenSource cancellationTokenSource = new();
            DynamicExecutionContext context = CreateContext(undoable: true);
            context.CancellationToken = cancellationTokenSource.Token;

            Task<ExecutionResult> execution = new CommandRunner().ExecuteAsync(context);
            Assert.That(WrappedDynamicCommandState.StartedTask.IsCompleted, Is.True, "the command starts right away");
            cancellationTokenSource.Cancel();
            Task finished = await Task.WhenAny(execution, Task.Delay(CancellationPropagationTimeout));

            Assert.That(finished, Is.SameAs(execution), "the cancelled command has to return");
            return await execution;
        }

        private static DynamicExecutionContext CreateContext(bool undoable)
        {
            return new DynamicExecutionContext
            {
                CompiledAssembly = typeof(global::UnityCliLoop.Dynamic.DynamicCommand).Assembly,
                Undoable = undoable,
                CancellationToken = CancellationToken.None
            };
        }
    }
}
