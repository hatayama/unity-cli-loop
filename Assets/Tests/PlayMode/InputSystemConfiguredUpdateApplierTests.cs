#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Writes that the input tools apply on the next configured Input System update.
    /// </summary>
    public class InputSystemConfiguredUpdateApplierTests : InputTestFixture
    {
        private const float WaitTimeoutSeconds = 5f;

        /// <summary>
        /// Verifies that a write that was applied reports Completed even when the caller's token is canceled right
        /// after the write, so a canceled Press still releases the key it pressed.
        /// </summary>
        [UnityTest]
        public IEnumerator ApplyOnNextConfiguredUpdate_CanceledRightAfterTheWrite_ReportsCompleted()
        {
            yield return null;
            CancellationTokenSource cts = new();
            bool applied = false;

            Task<InputSimulationWaitOutcome> task = InputSystemUpdateHelper.ApplyOnNextConfiguredUpdate(
                () =>
                {
                    applied = true;
                    cts.Cancel();
                },
                cts.Token);
            float timeoutAt = Time.realtimeSinceStartup + WaitTimeoutSeconds;
            yield return new WaitUntil(() => task.IsCompleted || Time.realtimeSinceStartup >= timeoutAt);

            Assert.IsTrue(applied, "The write must run on the next configured update.");
            Assert.IsTrue(task.IsCompleted, "The apply wait must finish once the write ran.");
            Assert.AreEqual(TaskStatus.RanToCompletion, task.Status, $"An applied write must not end canceled: {task.Exception}");
            Assert.AreEqual(InputSimulationWaitOutcome.Completed, task.Result);
            cts.Dispose();
        }

        /// <summary>
        /// Verifies that a token canceled before the next configured update ends the wait canceled without running
        /// the write.
        /// </summary>
        [UnityTest]
        public IEnumerator ApplyOnNextConfiguredUpdate_CanceledBeforeTheUpdate_EndsCanceledWithoutWriting()
        {
            yield return null;
            CancellationTokenSource cts = new();
            bool applied = false;

            Task<InputSimulationWaitOutcome> task = InputSystemUpdateHelper.ApplyOnNextConfiguredUpdate(
                () => applied = true,
                cts.Token);
            cts.Cancel();
            float timeoutAt = Time.realtimeSinceStartup + WaitTimeoutSeconds;
            yield return new WaitUntil(() => task.IsCompleted || Time.realtimeSinceStartup >= timeoutAt);
            yield return null;

            Assert.IsTrue(task.IsCanceled, $"A wait canceled before the update must end canceled: {task.Status}");
            Assert.IsFalse(applied, "A canceled wait must not run the write.");
            cts.Dispose();
        }
    }
}
#endif
