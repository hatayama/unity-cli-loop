#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System;
using System.Collections;
using System.Text.RegularExpressions;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace io.github.hatayama.UnityCliLoop.Tests.PlayMode
{
    /// <summary>
    /// Which input updates apply a write queued for the next player input update, and when.
    /// </summary>
    public class InputSystemPlayerUpdateQueueTests : InputTestFixture
    {
        private const int FramesToWait = 5;
        private const string FailingWriteMessage = "Simulated failure of a queued write.";
        private float _originalTimeScale;

        public override void Setup()
        {
            base.Setup();
            _originalTimeScale = Time.timeScale;
        }

        public override void TearDown()
        {
            // Why before base.TearDown: a failed test can leave writes queued for this test's Input System, and the
            // queue must stop listening to it before it is replaced.
            InputSystemUpdateHelper.DropQueuedPlayerUpdateWritesForTests();
            InputSystemUpdateHelper.ResetPauseProviderForTests();
            Time.timeScale = _originalTimeScale;
            base.TearDown();
        }

        /// <summary>
        /// Verifies that an explicit update run while gameplay's input updates run in the player loop leaves a queued
        /// write for the next player update, whose step gameplay reads.
        /// </summary>
        [UnityTest]
        public IEnumerator ExplicitUpdate_WhenInputUpdatesRunInPlayerLoop_LeavesQueuedWriteForNextPlayerUpdate()
        {
            yield return null;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            int applied = 0;
            InputUpdateType explicitUpdateType = InputUpdateType.None;
            Action probe = () => explicitUpdateType = InputState.currentUpdateType;

            InputSystemUpdateHelper.ApplyOnNextPlayerUpdate(mouse, () => applied++);
            InputSystem.onBeforeUpdate += probe;
            InputSystemUpdateHelper.RunExplicitUpdate(InputUpdateTypeResolver.Resolve());
            InputSystem.onBeforeUpdate -= probe;

            Assert.AreEqual(InputUpdateType.Dynamic, explicitUpdateType, "The explicit update must run as a player update for this check to mean anything.");
            Assert.AreEqual(0, applied, "An explicit update must not apply a write queued for the next player update.");
            yield return WaitUntilApplied(() => applied);
            Assert.AreEqual(1, applied, "The next player update must apply the queued write once.");
        }

        /// <summary>
        /// Verifies that in Manual update mode a queued write waits while Play Mode is paused and is applied once the
        /// pause ends, although gameplay runs no input update of its own.
        /// </summary>
        [UnityTest]
        public IEnumerator QueuedWrite_InManualUpdateMode_IsAppliedOncePauseEnds()
        {
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            yield return AssertQueuedWriteWaitsForPauseToEnd();
        }

        /// <summary>
        /// Verifies that in Fixed update mode at a time scale of zero, where no fixed step runs, a queued write waits
        /// while Play Mode is paused and is applied once the pause ends.
        /// </summary>
        [UnityTest]
        public IEnumerator QueuedWrite_InFixedUpdateModeAtTimeScaleZero_IsAppliedOncePauseEnds()
        {
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInFixedUpdate;
            Time.timeScale = 0f;
            yield return AssertQueuedWriteWaitsForPauseToEnd();
        }

        /// <summary>
        /// Verifies that a write queued for a device that leaves the Input System before the next player update is
        /// dropped, while a write queued behind it for a device still present is applied.
        /// </summary>
        [UnityTest]
        public IEnumerator QueuedWrite_ForDeviceRemovedBeforeNextPlayerUpdate_IsDropped()
        {
            yield return null;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            int removedDeviceWrites = 0;
            int presentDeviceWrites = 0;

            InputSystemUpdateHelper.ApplyOnNextPlayerUpdate(mouse, () => removedDeviceWrites++);
            InputSystemUpdateHelper.ApplyOnNextPlayerUpdate(keyboard, () => presentDeviceWrites++);
            InputSystem.RemoveDevice(mouse);
            yield return WaitUntilApplied(() => presentDeviceWrites);

            Assert.AreEqual(1, presentDeviceWrites, "The write for the device still present must be applied.");
            Assert.AreEqual(0, removedDeviceWrites, "A write for a device that left the Input System must be dropped.");
        }

        /// <summary>
        /// Verifies that when a queued write throws in the explicit update run once the pause ends, the write queued
        /// behind it waits for the next input update instead of being forced through between updates.
        /// </summary>
        [UnityTest]
        public IEnumerator QueuedWrite_BehindWriteThatThrowsInManualUpdateMode_IsAppliedInNextInputUpdate()
        {
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            yield return null;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            InputUpdateBracket bracket = new InputUpdateBracket();
            try
            {
                int applied = 0;
                bool appliedInsideUpdate = false;
                InputSystemUpdateHelper.ConfigurePauseProviderForTests(() => true);
                InputSystemUpdateHelper.ApplyOnNextPlayerUpdate(mouse, () => throw new InvalidOperationException(FailingWriteMessage));
                InputSystemUpdateHelper.ApplyOnNextPlayerUpdate(mouse, () =>
                {
                    applied++;
                    appliedInsideUpdate = bracket.InsideUpdate;
                });
                LogAssert.Expect(LogType.Exception, new Regex(Regex.Escape(FailingWriteMessage)));
                LogAssert.Expect(LogType.Error, new Regex("InvalidOperationException while executing"));

                InputSystemUpdateHelper.ResetPauseProviderForTests();
                yield return WaitUntilApplied(() => applied);

                Assert.AreEqual(1, applied, "The write behind the one that threw must still be applied.");
                Assert.IsTrue(appliedInsideUpdate, "The write behind the one that threw must wait for an input update, not be forced through between updates.");
            }
            finally
            {
                bracket.Dispose();
            }
        }

        private static IEnumerator AssertQueuedWriteWaitsForPauseToEnd()
        {
            yield return null;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            InputUpdateBracket bracket = new InputUpdateBracket();
            try
            {
                int applied = 0;
                bool appliedInsideUpdate = false;
                InputSystemUpdateHelper.ConfigurePauseProviderForTests(() => true);
                InputSystemUpdateHelper.ApplyOnNextPlayerUpdate(mouse, () =>
                {
                    applied++;
                    appliedInsideUpdate = bracket.InsideUpdate;
                });
                for (int frame = 0; frame < FramesToWait; frame++)
                {
                    yield return null;
                }

                Assert.AreEqual(0, applied, "A queued write must wait while Play Mode is paused.");

                InputSystemUpdateHelper.ResetPauseProviderForTests();
                yield return WaitUntilApplied(() => applied);
                Assert.AreEqual(1, applied, "The queued write must be applied once the pause ends.");
                Assert.IsTrue(appliedInsideUpdate, "The queued write must be applied at the start of an input update, not between updates.");
            }
            finally
            {
                bracket.Dispose();
            }
        }

        private static IEnumerator WaitUntilApplied(Func<int> appliedCount)
        {
            for (int frame = 0; frame < FramesToWait && appliedCount() == 0; frame++)
            {
                yield return null;
            }
        }

        /// <summary>
        /// Test support type that tells whether code runs between the start and the end of an input update.
        /// </summary>
        // Why created before the write is queued: the queue registers its own callback when a write is queued, so
        // this one runs first and the flag is already set when the write is applied.
        private sealed class InputUpdateBracket : IDisposable
        {
            public InputUpdateBracket()
            {
                InputSystem.onBeforeUpdate += OnBeforeUpdate;
                InputSystem.onAfterUpdate += OnAfterUpdate;
            }

            public bool InsideUpdate { get; private set; }

            public void Dispose()
            {
                InputSystem.onBeforeUpdate -= OnBeforeUpdate;
                InputSystem.onAfterUpdate -= OnAfterUpdate;
            }

            private void OnBeforeUpdate()
            {
                InsideUpdate = true;
            }

            private void OnAfterUpdate()
            {
                InsideUpdate = false;
            }
        }
    }
}
#endif
