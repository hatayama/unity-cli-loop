using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    public sealed class ToolExecutionSessionTests
    {
        [Test]
        public void Begin_WhenToolIsUnknown_ShouldThrowArgumentExceptionWithoutEnteringSession()
        {
            // Tests that unknown tool rejection preserves the exception message and leaves the session slot clean.
            ToolExecutionSession session = new ToolExecutionSession();
            UnityCliLoopToolRegistry registry = CreateRegistry(new InMemoryToolSettingsPort(), new IUnityCliLoopTool[0]);

            ArgumentException exception = Assert.Throws<ArgumentException>(() => session.Begin(registry, "missing-tool", CancellationToken.None));
            ToolExecutionSessionEnterResult enterResult = session.TryEnter("other-tool");

            Assert.That(exception.Message, Is.EqualTo("Unknown tool: missing-tool"));
            Assert.That(enterResult.IsEntered, Is.True);

            enterResult.Lease.Dispose();
        }

        [Test]
        public void Begin_WhenToolIsDisabled_ShouldThrowToolDisabledExceptionWithoutEnteringSession()
        {
            // Tests that disabled tool rejection happens before session entry and keeps the slot available.
            ToolExecutionSession session = new ToolExecutionSession();
            InMemoryToolSettingsPort settingsPort = new InMemoryToolSettingsPort();
            SessionTestTool disabledTool = new SessionTestTool("disabled-tool");
            settingsPort.SetToolEnabled(disabledTool.ToolName, false);
            UnityCliLoopToolRegistry registry = CreateRegistry(settingsPort, new IUnityCliLoopTool[] { disabledTool });

            ToolDisabledException exception = Assert.Throws<ToolDisabledException>(() => session.Begin(registry, disabledTool.ToolName, CancellationToken.None));
            ToolExecutionSessionEnterResult enterResult = session.TryEnter("other-tool");

            Assert.That(exception.Message, Is.EqualTo("Tool 'disabled-tool' is disabled"));
            Assert.That(exception.ToolName, Is.EqualTo(disabledTool.ToolName));
            Assert.That(enterResult.IsEntered, Is.True);

            enterResult.Lease.Dispose();
        }

        [Test]
        public void Begin_WhenToolIsBlockedBySecurity_ShouldThrowSecurityExceptionWithoutEnteringSession()
        {
            // Tests that security rejection preserves the reason string and leaves the session slot clean.
            ToolExecutionSession session = new ToolExecutionSession();
            SecurityBlockedSessionTestTool blockedTool = new SecurityBlockedSessionTestTool();
            UnityCliLoopToolRegistry registry = CreateRegistry(new InMemoryToolSettingsPort(), new IUnityCliLoopTool[] { blockedTool });

            UnityCliLoopSecurityException exception = Assert.Throws<UnityCliLoopSecurityException>(() => session.Begin(registry, blockedTool.ToolName, CancellationToken.None));
            ToolExecutionSessionEnterResult enterResult = session.TryEnter("other-tool");

            Assert.That(exception.SecurityReason, Is.EqualTo("Tool is blocked by security settings"));
            Assert.That(exception.ToolName, Is.EqualTo(blockedTool.ToolName));
            Assert.That(enterResult.IsEntered, Is.True);

            enterResult.Lease.Dispose();
        }

        [Test]
        public void Begin_WhenToolIsAllowed_ShouldReturnEnteredResultWithTool()
        {
            // Tests that a registered, enabled, allowed tool enters the session and carries the selected tool.
            ToolExecutionSession session = new ToolExecutionSession();
            SessionTestTool tool = new SessionTestTool("allowed-tool");
            UnityCliLoopToolRegistry registry = CreateRegistry(new InMemoryToolSettingsPort(), new IUnityCliLoopTool[] { tool });

            ToolExecutionSessionBeginResult result = session.Begin(registry, tool.ToolName, CancellationToken.None);

            Assert.That(result.IsEntered, Is.True);
            Assert.That(result.Tool, Is.SameAs(tool));
            Assert.That(result.RunningToolName, Is.Empty);

            result.Lease.Dispose();
        }

        [Test]
        public void Begin_WhenDifferentToolIsRunning_ShouldReturnBusyWithRunningToolName()
        {
            // Tests that admission returns busy after policy gates pass when another tool owns the slot.
            ToolExecutionSession session = new ToolExecutionSession();
            SessionTestTool requestedTool = new SessionTestTool("requested-tool");
            UnityCliLoopToolRegistry registry = CreateRegistry(new InMemoryToolSettingsPort(), new IUnityCliLoopTool[] { requestedTool });
            ToolExecutionLease runningLease = session.TryEnter("running-tool").Lease;

            ToolExecutionSessionBeginResult result = session.Begin(registry, requestedTool.ToolName, CancellationToken.None);

            Assert.That(result.IsEntered, Is.False);
            Assert.That(result.Tool, Is.Null);
            Assert.That(result.RunningToolName, Is.EqualTo("running-tool"));

            runningLease.Dispose();
        }

        [Test]
        public void TryEnter_WhenNoToolIsRunning_ShouldEnterAndAllowExitThenNextTool()
        {
            // Tests that an empty session admits a tool and releases the slot after exit.
            ToolExecutionSession session = new ToolExecutionSession();

            ToolExecutionSessionEnterResult firstResult = session.TryEnter("first-tool");
            firstResult.Lease.Dispose();
            ToolExecutionSessionEnterResult secondResult = session.TryEnter("second-tool");

            Assert.That(firstResult.IsEntered, Is.True);
            Assert.That(firstResult.RunningToolName, Is.Empty);
            Assert.That(secondResult.IsEntered, Is.True);

            secondResult.Lease.Dispose();
        }

        [Test]
        public void TryEnter_WhenDifferentToolIsRunning_ShouldReturnBusyWithRunningToolName()
        {
            // Tests that the single-flight gate reports the already running tool for rejected requests.
            ToolExecutionSession session = new ToolExecutionSession();

            ToolExecutionSessionEnterResult firstResult = session.TryEnter("running-tool");
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("requested-tool");

            Assert.That(firstResult.IsEntered, Is.True);
            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolName, Is.EqualTo("running-tool"));

            firstResult.Lease.Dispose();
        }

        /// <summary>
        /// Verifies a snippet is refused as busy while another snippet runs, so the CLI waits for it as for any
        /// other command.
        /// </summary>
        [Test]
        public void TryEnter_WhenAnotherSnippetRuns_ShouldReturnBusy()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease runningLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;

            ToolExecutionSessionEnterResult secondResult = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE);

            Assert.That(secondResult.IsEntered, Is.False);
            Assert.That(secondResult.RunningToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));

            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies only a snippet that does not itself yield gets in beside a yielding snippet, because only that
        /// one cancels it.
        /// </summary>
        [Test]
        public void TryEnter_WhenRunningSnippetYields_ShouldAdmitOnlyAForegroundSnippet()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease yieldingLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true).Lease;

            ToolExecutionSessionEnterResult otherTool = session.TryEnter("other-tool");
            ToolExecutionSessionEnterResult yieldingSnippet = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true);
            ToolExecutionSessionEnterResult foregroundSnippet = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE);
            ToolExecutionSessionEnterResult nextSnippet = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE);

            Assert.That(otherTool.IsEntered, Is.False);
            Assert.That(yieldingSnippet.IsEntered, Is.False);
            Assert.That(foregroundSnippet.IsEntered, Is.True);
            Assert.That(nextSnippet.IsEntered, Is.False);

            yieldingLease.Dispose();
            foregroundSnippet.Lease.Dispose();
        }

        /// <summary>
        /// Verifies a snippet takes the slot back from a cancelled snippet that outlived its grace period, as every
        /// other tool does.
        /// </summary>
        [Test]
        public void TryEnter_WhenCancelledSnippetIsPastGrace_ShouldLetTheNextSnippetEnter()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, holderCancellation.Token).Lease;
            holderCancellation.Cancel();

            ToolExecutionSessionEnterResult firstAttempt = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE);
            timestamp += GraceTicks;
            ToolExecutionSessionEnterResult lateAttempt = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE);

            Assert.That(firstAttempt.IsEntered, Is.False);
            Assert.That(lateAttempt.IsEntered, Is.True);

            holderLease.Dispose();
            lateAttempt.Lease.Dispose();
        }

        [Test]
        public void Exit_WhenTwoSharedDynamicCodeExecutionsEntered_ShouldKeepSlotBusyUntilBothExit()
        {
            // Tests that shared execute-dynamic-code entries keep the session busy until every entry exits.
            ToolExecutionSession session = new ToolExecutionSession();

            ToolExecutionLease firstLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true).Lease;
            ToolExecutionLease secondLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;

            ToolExecutionSessionEnterResult busyBeforeExit = session.TryEnter("other-tool");
            firstLease.Dispose();
            ToolExecutionSessionEnterResult busyAfterOneExit = session.TryEnter("other-tool");
            secondLease.Dispose();
            ToolExecutionSessionEnterResult enteredAfterBothExit = session.TryEnter("other-tool");

            Assert.That(busyBeforeExit.IsEntered, Is.False);
            Assert.That(busyBeforeExit.RunningToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));
            Assert.That(busyAfterOneExit.IsEntered, Is.False);
            Assert.That(busyAfterOneExit.RunningToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));
            Assert.That(enteredAfterBothExit.IsEntered, Is.True);

            enteredAfterBothExit.Lease.Dispose();
        }

        /// <summary>
        /// Verifies a shared-slot second enter does not overwrite the first start timestamp.
        /// </summary>
        [Test]
        public void TryEnter_WhenSharedSlotSecondEnter_ShouldKeepFirstStartTimestamp()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);

            ToolExecutionLease firstLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true).Lease;
            timestamp += 3 * Stopwatch.Frequency;
            ToolExecutionLease secondLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;
            timestamp += 4 * Stopwatch.Frequency;
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("other-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));
            Assert.That(busyResult.RunningToolElapsedSeconds, Is.EqualTo(7));

            firstLease.Dispose();
            secondLease.Dispose();
        }

        /// <summary>
        /// Verifies one shared-slot exit keeps the original start timestamp for the remaining execution.
        /// </summary>
        [Test]
        public void Exit_WhenOneSharedExecutionRemains_ShouldKeepOriginalStartTimestamp()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);

            ToolExecutionLease firstLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true).Lease;
            ToolExecutionLease secondLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;
            timestamp += 5 * Stopwatch.Frequency;
            firstLease.Dispose();
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("other-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolElapsedSeconds, Is.EqualTo(5));

            secondLease.Dispose();
        }

        /// <summary>
        /// Verifies the start timestamp is cleared when the last execution exits.
        /// </summary>
        [Test]
        public void Exit_WhenLastExecutionExits_ShouldClearStartTimestamp()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);

            ToolExecutionLease firstLease = session.TryEnter("first-tool").Lease;
            timestamp += 10 * Stopwatch.Frequency;
            firstLease.Dispose();
            ToolExecutionLease secondLease = session.TryEnter("second-tool").Lease;
            timestamp += 2 * Stopwatch.Frequency;
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("other-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolName, Is.EqualTo("second-tool"));
            Assert.That(busyResult.RunningToolElapsedSeconds, Is.EqualTo(2));

            secondLease.Dispose();
        }

        /// <summary>
        /// Verifies a busy decision reports the holder as executing while it is not waiting for the main thread.
        /// </summary>
        [Test]
        public void TryEnter_WhenHolderIsNotWaitingForMainThread_ShouldReportExecutingPhase()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease runningLease = session.TryEnter("running-tool").Lease;

            ToolExecutionSessionEnterResult busyResult = session.TryEnter("requested-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.Executing));

            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies a busy decision reports the holder as waiting for the main thread until every
        /// overlapping wait of that holder has ended.
        /// </summary>
        [Test]
        public void TryEnter_WhenHolderWaitsForMainThread_ShouldReportWaitingUntilLastWaitEnds()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease runningLease = session.TryEnter("running-tool").Lease;

            runningLease.MarkMainThreadWaitStarted();
            runningLease.MarkMainThreadWaitStarted();
            ToolExecutionSessionEnterResult whileBothWait = session.TryEnter("requested-tool");
            runningLease.MarkMainThreadWaitEnded();
            ToolExecutionSessionEnterResult whileOneWaits = session.TryEnter("requested-tool");
            runningLease.MarkMainThreadWaitEnded();
            ToolExecutionSessionEnterResult afterWaitsEnd = session.TryEnter("requested-tool");

            Assert.That(whileBothWait.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.WaitingForMainThread));
            Assert.That(whileOneWaits.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.WaitingForMainThread));
            Assert.That(afterWaitsEnd.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.Executing));

            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies a shared execution slot is reported as waiting for the main thread only when
        /// every lease in it is waiting, because one executing lease means tool code is running.
        /// </summary>
        [Test]
        public void TryEnter_WhenSharedSlotLeasesWait_ShouldReportWaitingOnlyWhenAllWait()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease firstLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true).Lease;
            ToolExecutionLease secondLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;

            firstLease.MarkMainThreadWaitStarted();
            ToolExecutionSessionEnterResult whileOneWaits = session.TryEnter("other-tool");
            secondLease.MarkMainThreadWaitStarted();
            ToolExecutionSessionEnterResult whileAllWait = session.TryEnter("other-tool");

            Assert.That(whileOneWaits.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.Executing));
            Assert.That(whileAllWait.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.WaitingForMainThread));

            firstLease.Dispose();
            secondLease.Dispose();
        }

        /// <summary>
        /// Verifies Begin busy results carry the holder phase from the same snapshot as TryEnter.
        /// </summary>
        [Test]
        public void Begin_WhenHolderWaitsForMainThread_ShouldReturnBusyWithWaitingPhase()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            SessionTestTool requestedTool = new SessionTestTool("requested-tool");
            UnityCliLoopToolRegistry registry = CreateRegistry(new InMemoryToolSettingsPort(), new IUnityCliLoopTool[] { requestedTool });
            ToolExecutionLease runningLease = session.TryEnter("running-tool").Lease;
            runningLease.MarkMainThreadWaitStarted();

            ToolExecutionSessionBeginResult result = session.Begin(registry, requestedTool.ToolName, CancellationToken.None);

            Assert.That(result.IsEntered, Is.False);
            Assert.That(result.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.WaitingForMainThread));

            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies a busy decision returns the running tool name and elapsed seconds from one snapshot.
        /// </summary>
        [Test]
        public void TryEnter_WhenBusy_ShouldReturnNameAndElapsedFromSameSnapshot()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);

            ToolExecutionLease runningLease = session.TryEnter("running-tool").Lease;
            timestamp += 4 * Stopwatch.Frequency + (Stopwatch.Frequency - 1);
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("requested-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolName, Is.EqualTo("running-tool"));
            Assert.That(busyResult.RunningToolElapsedSeconds, Is.EqualTo(4));

            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies Begin busy results carry the same elapsed snapshot as TryEnter.
        /// </summary>
        [Test]
        public void Begin_WhenDifferentToolIsRunning_ShouldReturnBusyWithElapsedSeconds()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            SessionTestTool requestedTool = new SessionTestTool("requested-tool");
            UnityCliLoopToolRegistry registry = CreateRegistry(new InMemoryToolSettingsPort(), new IUnityCliLoopTool[] { requestedTool });
            ToolExecutionLease runningLease = session.TryEnter("running-tool").Lease;
            timestamp += 6 * Stopwatch.Frequency;

            ToolExecutionSessionBeginResult result = session.Begin(registry, requestedTool.ToolName, CancellationToken.None);

            Assert.That(result.IsEntered, Is.False);
            Assert.That(result.RunningToolName, Is.EqualTo("running-tool"));
            Assert.That(result.RunningToolElapsedSeconds, Is.EqualTo(6));

            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies a second Dispose of a returned lease does not release the slot a later tool holds.
        /// </summary>
        [Test]
        public void Dispose_WhenLeaseIsDisposedTwice_ShouldKeepLaterHolderSlot()
        {
            ToolExecutionSession session = new ToolExecutionSession();

            ToolExecutionLease firstLease = session.TryEnter("first-tool").Lease;
            firstLease.Dispose();
            ToolExecutionLease secondLease = session.TryEnter("second-tool").Lease;
            firstLease.Dispose();
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("other-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolName, Is.EqualTo("second-tool"));

            secondLease.Dispose();
        }

        /// <summary>
        /// Verifies disposing one shared execute-dynamic-code lease twice keeps the other shared holder's slot.
        /// </summary>
        [Test]
        public void Dispose_WhenOneSharedLeaseIsDisposedTwice_ShouldKeepSlotBusyForOtherSharedHolder()
        {
            ToolExecutionSession session = new ToolExecutionSession();

            ToolExecutionLease firstLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true).Lease;
            ToolExecutionLease secondLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;
            firstLease.Dispose();
            firstLease.Dispose();
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("other-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));

            secondLease.Dispose();
        }

        /// <summary>
        /// Verifies a cancelled execute-dynamic-code holder still keeps other tools busy while its grace period runs.
        /// </summary>
        [Test]
        public void TryEnter_WhenDynamicCodeHolderIsCancelledWithinGrace_ShouldStayBusy()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                holderCancellation.Token).Lease;
            holderCancellation.Cancel();

            ToolExecutionSessionEnterResult firstAttempt = session.TryEnter("other-tool");
            timestamp += GraceTicks - 1;
            ToolExecutionSessionEnterResult secondAttempt = session.TryEnter("other-tool");

            Assert.That(firstAttempt.IsEntered, Is.False);
            Assert.That(secondAttempt.IsEntered, Is.False);
            Assert.That(secondAttempt.RunningToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));

            holderLease.Dispose();
        }

        /// <summary>
        /// Verifies another tool enters once a cancelled execute-dynamic-code holder has outlived its grace period.
        /// </summary>
        [Test]
        public void TryEnter_WhenDynamicCodeHolderIsCancelledPastGrace_ShouldLetOtherToolEnter()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                holderCancellation.Token).Lease;
            holderCancellation.Cancel();

            ToolExecutionSessionEnterResult firstAttempt = session.TryEnter("other-tool");
            timestamp += GraceTicks;
            ToolExecutionSessionEnterResult secondAttempt = session.TryEnter("other-tool");

            Assert.That(firstAttempt.IsEntered, Is.False);
            Assert.That(secondAttempt.IsEntered, Is.True);

            secondAttempt.Lease.Dispose();
            holderLease.Dispose();
        }

        /// <summary>
        /// Verifies repeated busy retries do not restart the grace period, so the holder is revoked a grace period after the first retry saw the cancellation.
        /// </summary>
        [Test]
        public void TryEnter_WhenBusyRetriesRepeatDuringGrace_ShouldMeasureGraceFromFirstObservation()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                holderCancellation.Token).Lease;
            holderCancellation.Cancel();

            for (int second = 0; second < ToolExecutionSession.CancelledLeaseGraceSeconds; second++)
            {
                ToolExecutionSessionEnterResult retry = session.TryEnter("other-tool");
                Assert.That(retry.IsEntered, Is.False, $"retry at {second}s must stay busy");
                timestamp += Stopwatch.Frequency;
            }

            ToolExecutionSessionEnterResult lateAttempt = session.TryEnter("other-tool");

            Assert.That(timestamp, Is.EqualTo(GraceTicks));
            Assert.That(lateAttempt.IsEntered, Is.True);

            lateAttempt.Lease.Dispose();
            holderLease.Dispose();
        }

        /// <summary>
        /// Verifies the grace period starts when a retry first sees the cancellation, not when the lease was issued or when an earlier retry saw it still live.
        /// </summary>
        [Test]
        public void TryEnter_WhenHolderIsCancelledLongAfterIssue_ShouldStartGraceAtFirstObservedCancellation()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                holderCancellation.Token).Lease;

            ToolExecutionSessionEnterResult liveAttempt = session.TryEnter("other-tool");
            timestamp += 10 * GraceTicks;
            holderCancellation.Cancel();
            ToolExecutionSessionEnterResult firstCancelledAttempt = session.TryEnter("other-tool");
            timestamp += GraceTicks - 1;
            ToolExecutionSessionEnterResult withinGraceAttempt = session.TryEnter("other-tool");
            timestamp += 1;
            ToolExecutionSessionEnterResult lateAttempt = session.TryEnter("other-tool");

            Assert.That(liveAttempt.IsEntered, Is.False);
            Assert.That(firstCancelledAttempt.IsEntered, Is.False);
            Assert.That(withinGraceAttempt.IsEntered, Is.False);
            Assert.That(lateAttempt.IsEntered, Is.True);

            lateAttempt.Lease.Dispose();
            holderLease.Dispose();
        }

        /// <summary>
        /// Verifies an execute-dynamic-code holder that was never cancelled keeps the slot however long it runs.
        /// </summary>
        [Test]
        public void TryEnter_WhenDynamicCodeHolderIsNotCancelled_ShouldStayBusyRegardlessOfElapsedTime()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                holderCancellation.Token).Lease;

            session.TryEnter("other-tool");
            timestamp += 100 * GraceTicks;
            ToolExecutionSessionEnterResult lateAttempt = session.TryEnter("other-tool");

            Assert.That(lateAttempt.IsEntered, Is.False);

            holderLease.Dispose();
        }

        /// <summary>
        /// Verifies disposing a revoked lease late does not release the slot of the holder that entered after it.
        /// </summary>
        [Test]
        public void Dispose_WhenRevokedLeaseIsDisposedLate_ShouldKeepNewHolderSlot()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease revokedLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                holderCancellation.Token).Lease;
            holderCancellation.Cancel();
            session.TryEnter("new-tool");
            timestamp += GraceTicks;
            ToolExecutionLease newLease = session.TryEnter("new-tool").Lease;

            revokedLease.Dispose();
            ToolExecutionSessionEnterResult busyResult = session.TryEnter("other-tool");

            Assert.That(busyResult.IsEntered, Is.False);
            Assert.That(busyResult.RunningToolName, Is.EqualTo("new-tool"));

            newLease.Dispose();
        }

        /// <summary>
        /// Verifies revoking a stale cancelled shared lease keeps the slot busy while another shared lease is live.
        /// </summary>
        [Test]
        public void TryEnter_WhenOnlyOneSharedDynamicCodeLeaseIsCancelledPastGrace_ShouldStayBusy()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource staleCancellation = new CancellationTokenSource();
            ToolExecutionLease staleLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                staleCancellation.Token,
                yieldsToForeground: true).Lease;
            ToolExecutionLease liveLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                CancellationToken.None).Lease;
            staleCancellation.Cancel();

            session.TryEnter("other-tool");
            timestamp += GraceTicks;
            ToolExecutionSessionEnterResult lateAttempt = session.TryEnter("other-tool");

            Assert.That(lateAttempt.IsEntered, Is.False);
            Assert.That(lateAttempt.RunningToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));

            staleLease.Dispose();
            liveLease.Dispose();
        }

        /// <summary>
        /// Verifies a cancelled holder of a tool other than execute-dynamic-code is never revoked, since run-tests keeps cleaning up after a cancel.
        /// </summary>
        [Test]
        public void TryEnter_WhenNonDynamicCodeHolderIsCancelledPastGrace_ShouldStayBusy()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource holderCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter("run-tests", holderCancellation.Token).Lease;
            holderCancellation.Cancel();

            session.TryEnter("other-tool");
            timestamp += 100 * GraceTicks;
            ToolExecutionSessionEnterResult lateAttempt = session.TryEnter("other-tool");

            Assert.That(lateAttempt.IsEntered, Is.False);
            Assert.That(lateAttempt.RunningToolName, Is.EqualTo("run-tests"));

            holderLease.Dispose();
        }

        /// <summary>
        /// Verifies a snapshot of a session nobody has entered reports it idle.
        /// </summary>
        [Test]
        public void GetSnapshot_WhenNothingRuns_ShouldReportIdle()
        {
            ToolExecutionSession session = new ToolExecutionSession();

            ToolExecutionSessionSnapshot snapshot = session.GetSnapshot();

            Assert.That(snapshot.IsBusy, Is.False);
        }

        /// <summary>
        /// Verifies a snapshot of a held slot reports the holder's name, elapsed seconds, and executing phase.
        /// </summary>
        [Test]
        public void GetSnapshot_WhenToolHoldsSlot_ShouldReportNameElapsedAndExecutingPhase()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            ToolExecutionLease runningLease = session.TryEnter("run-tests").Lease;
            timestamp += 3 * Stopwatch.Frequency;

            ToolExecutionSessionSnapshot snapshot = session.GetSnapshot();

            Assert.That(snapshot.IsBusy, Is.True);
            Assert.That(snapshot.RunningToolName, Is.EqualTo("run-tests"));
            Assert.That(snapshot.RunningToolElapsedSeconds, Is.EqualTo(3));
            Assert.That(snapshot.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.Executing));

            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies a snapshot reports the holder as waiting once it waits for the main thread.
        /// </summary>
        [Test]
        public void GetSnapshot_WhenHolderWaitsForMainThread_ShouldReportWaitingPhase()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease runningLease = session.TryEnter("run-tests").Lease;
            runningLease.MarkMainThreadWaitStarted();

            ToolExecutionSessionSnapshot snapshot = session.GetSnapshot();

            Assert.That(snapshot.IsBusy, Is.True);
            Assert.That(snapshot.RunningToolPhase, Is.EqualTo(ToolExecutionPhase.WaitingForMainThread));

            runningLease.MarkMainThreadWaitEnded();
            runningLease.Dispose();
        }

        /// <summary>
        /// Verifies a snapshot does not count as seeing a cancelled execute-dynamic-code holder, so the
        /// grace period still starts at the first busy retry after it; a snapshot that started it would
        /// let that retry enter.
        /// </summary>
        [Test]
        public void GetSnapshot_WhenDynamicCodeHolderIsCancelled_ShouldNotStartGracePeriod()
        {
            long timestamp = 0;
            long pastGraceTicks = (ToolExecutionSession.CancelledLeaseGraceSeconds + 1) * Stopwatch.Frequency;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            using CancellationTokenSource requestCancellation = new CancellationTokenSource();
            ToolExecutionLease holderLease = session.TryEnter(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                requestCancellation.Token).Lease;
            requestCancellation.Cancel();

            session.GetSnapshot();
            timestamp += pastGraceTicks;
            ToolExecutionSessionEnterResult firstObservingAttempt = session.TryEnter("run-tests");
            timestamp += pastGraceTicks;
            ToolExecutionSessionEnterResult lateAttempt = session.TryEnter("run-tests");

            Assert.That(firstObservingAttempt.IsEntered, Is.False);
            Assert.That(lateAttempt.IsEntered, Is.True);

            lateAttempt.Lease.Dispose();
            holderLease.Dispose();
        }

        /// <summary>
        /// Verifies a snapshot reports the session idle again once the holder returns its lease.
        /// </summary>
        [Test]
        public void GetSnapshot_AfterHolderDisposesLease_ShouldReportIdle()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease runningLease = session.TryEnter("run-tests").Lease;
            runningLease.Dispose();

            ToolExecutionSessionSnapshot snapshot = session.GetSnapshot();

            Assert.That(snapshot.IsBusy, Is.False);
        }

        /// <summary>
        /// Verifies cancelling with nothing in the slot reports NothingRunning without a running tool.
        /// </summary>
        [Test]
        public void CancelRunning_WhenIdle_ReportsNothingRunning()
        {
            ToolExecutionSession session = new ToolExecutionSession();

            ToolCancelRequestResult result = session.CancelRunning();

            Assert.That(result.Outcome, Is.EqualTo(ToolCancelRequestOutcome.NothingRunning));
            Assert.That(result.RunningToolName, Is.Null);
            Assert.That(result.RunningToolElapsedSeconds, Is.Null);
        }

        /// <summary>
        /// Verifies cancelling a cancellable holder fires its execution token, marks it as cancelled
        /// by the user, and reports the running tool with its elapsed seconds.
        /// </summary>
        [Test]
        public void CancelRunning_WhenCancellableLeaseRuns_FiresExecutionTokenAndReportsCancelled()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            ToolExecutionLease lease = session.TryEnter("run-tests").Lease;
            timestamp += 3 * Stopwatch.Frequency;

            ToolCancelRequestResult result = session.CancelRunning();

            Assert.That(result.Outcome, Is.EqualTo(ToolCancelRequestOutcome.Cancelled));
            Assert.That(result.RunningToolName, Is.EqualTo("run-tests"));
            Assert.That(result.RunningToolElapsedSeconds, Is.EqualTo(3));
            Assert.That(lease.ExecutionToken.IsCancellationRequested, Is.True);
            Assert.That(lease.WasCancelledByUser, Is.True);

            lease.Dispose();
        }

        /// <summary>
        /// Verifies a holder whose request must not be cancelled is left running: the outcome is
        /// NotCancellable and its execution token does not fire.
        /// </summary>
        [Test]
        public void CancelRunning_WhenOnlyNonCancellableLease_DoesNotCancel()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("compile", cancellableByUser: false).Lease;

            ToolCancelRequestResult result = session.CancelRunning();

            Assert.That(result.Outcome, Is.EqualTo(ToolCancelRequestOutcome.NotCancellable));
            Assert.That(result.RunningToolName, Is.EqualTo("compile"));
            Assert.That(result.RunningToolElapsedSeconds, Is.Not.Null);
            Assert.That(lease.ExecutionToken.IsCancellationRequested, Is.False);
            Assert.That(lease.WasCancelledByUser, Is.False);

            lease.Dispose();
        }

        /// <summary>
        /// Verifies cancelling a shared execute-dynamic-code slot fires every lease that holds it.
        /// </summary>
        [Test]
        public void CancelRunning_WithTwoSharedLeases_CancelsBoth()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease firstLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, yieldsToForeground: true).Lease;
            ToolExecutionLease secondLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;

            ToolCancelRequestResult result = session.CancelRunning();

            Assert.That(result.Outcome, Is.EqualTo(ToolCancelRequestOutcome.Cancelled));
            Assert.That(firstLease.ExecutionToken.IsCancellationRequested, Is.True);
            Assert.That(secondLease.ExecutionToken.IsCancellationRequested, Is.True);

            firstLease.Dispose();
            secondLease.Dispose();
        }

        /// <summary>
        /// Verifies a lease's execution token also fires when only its request token is cancelled,
        /// without marking it as cancelled by the user.
        /// </summary>
        [Test]
        public void ExecutionToken_WhenRequestTokenIsCancelled_FiresWithoutUserCancellation()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            using CancellationTokenSource requestCancellation = new CancellationTokenSource();
            ToolExecutionLease lease = session.TryEnter("run-tests", requestCancellation.Token).Lease;

            requestCancellation.Cancel();

            Assert.That(lease.ExecutionToken.IsCancellationRequested, Is.True);
            Assert.That(lease.WasCancelledByUser, Is.False);

            lease.Dispose();
        }

        /// <summary>
        /// Verifies a uloop cancel that races the holder's release does not throw on the released lease.
        /// </summary>
        [Test]
        public void CancelByUser_AfterLeaseIsDisposed_DoesNotThrow()
        {
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("run-tests").Lease;
            lease.Dispose();

            Assert.DoesNotThrow(() => lease.CancelByUser());
        }

        /// <summary>
        /// Verifies an execute-dynamic-code holder cancelled only by uloop cancel is taken back once
        /// it outlives the grace period, the same as one whose client disconnected.
        /// </summary>
        [Test]
        public void TryEnter_WhenDynamicCodeHolderIsCancelledByUserPastGrace_ShouldLetOtherToolEnter()
        {
            long timestamp = 0;
            ToolExecutionSession session = new ToolExecutionSession(() => timestamp);
            ToolExecutionLease holderLease = session.TryEnter(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE).Lease;
            session.CancelRunning();

            ToolExecutionSessionEnterResult firstAttempt = session.TryEnter("other-tool");
            timestamp += GraceTicks;
            ToolExecutionSessionEnterResult secondAttempt = session.TryEnter("other-tool");

            Assert.That(firstAttempt.IsEntered, Is.False);
            Assert.That(secondAttempt.IsEntered, Is.True);

            secondAttempt.Lease.Dispose();
            holderLease.Dispose();
        }

        [Test]
        public void TryCancelForBlockedMainThread_WhileWaiting_CancelsExecutionTokenAndRecordsStall()
        {
            // Tests that a blocked-main-thread cancel before tool entry cancels the token and is not reported as a user cancel.
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("tool").Lease;

            bool cancelled = lease.TryCancelForBlockedMainThread(45);

            Assert.That(cancelled, Is.True);
            Assert.That(lease.ExecutionToken.IsCancellationRequested, Is.True);
            Assert.That(lease.WasCancelledForBlockedMainThread, Is.True);
            Assert.That(lease.WasCancelledByUser, Is.False);
            Assert.That(lease.BlockedMainThreadStallSeconds, Is.EqualTo(45));

            lease.Dispose();
        }

        [Test]
        public void TryCancelForBlockedMainThread_AfterToolEntered_ReturnsFalseAndLeavesTokenAlive()
        {
            // Tests that once the tool entered, the blocked-main-thread cancel loses and leaves the running tool alone.
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("tool").Lease;

            bool entered = lease.MarkToolEntered();
            bool cancelled = lease.TryCancelForBlockedMainThread(45);

            Assert.That(entered, Is.True);
            Assert.That(cancelled, Is.False);
            Assert.That(lease.ExecutionToken.IsCancellationRequested, Is.False);
            Assert.That(lease.WasCancelledForBlockedMainThread, Is.False);

            lease.Dispose();
        }

        [Test]
        public void TryCancelForBlockedMainThread_AfterUserCancel_ReturnsFalseAndKeepsUserReason()
        {
            // Tests that a uloop cancel recorded first keeps its reason when the blocked-main-thread cancel comes later.
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("tool").Lease;

            lease.CancelByUser();
            bool cancelled = lease.TryCancelForBlockedMainThread(45);

            Assert.That(cancelled, Is.False);
            Assert.That(lease.WasCancelledByUser, Is.True);
            Assert.That(lease.WasCancelledForBlockedMainThread, Is.False);

            lease.Dispose();
        }

        [Test]
        public void CancelByUser_AfterBlockedCancel_KeepsBlockedReason()
        {
            // Tests that a uloop cancel arriving after the blocked-main-thread cancel does not overwrite the blocked reason.
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("tool").Lease;

            lease.TryCancelForBlockedMainThread(45);
            lease.CancelByUser();

            Assert.That(lease.WasCancelledByUser, Is.False);
            Assert.That(lease.WasCancelledForBlockedMainThread, Is.True);

            lease.Dispose();
        }

        [Test]
        public void CancelByUser_AfterToolEntered_ReportsUserCancel()
        {
            // Tests that uloop cancel on a running tool is still reported as a user cancel.
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("tool").Lease;

            lease.MarkToolEntered();
            lease.CancelByUser();

            Assert.That(lease.WasCancelledByUser, Is.True);

            lease.Dispose();
        }

        [Test]
        public void MarkToolEntered_AfterBlockedClaim_ReturnsFalseBeforeTheTokenIsCancelled()
        {
            // Tests that a claimed lease refuses tool entry even in the moment before the claimer cancels the token.
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("tool").Lease;

            bool claimed = lease.TryClaimBlockedMainThread(45);
            bool entered = lease.MarkToolEntered();

            Assert.That(claimed, Is.True);
            Assert.That(entered, Is.False);
            Assert.That(lease.ExecutionToken.IsCancellationRequested, Is.False);
            Assert.That(lease.WasCancelledForBlockedMainThread, Is.True);
            Assert.That(lease.BlockedMainThreadStallSeconds, Is.EqualTo(45));

            lease.Dispose();
        }

        [Test]
        public void MarkToolEntered_Twice_ReturnsFalseTheSecondTime()
        {
            // Tests that tool entry is claimed once and a second claim does not change the entered state.
            ToolExecutionSession session = new ToolExecutionSession();
            ToolExecutionLease lease = session.TryEnter("tool").Lease;

            bool first = lease.MarkToolEntered();
            bool second = lease.MarkToolEntered();

            Assert.That(first, Is.True);
            Assert.That(second, Is.False);
            Assert.That(lease.WasCancelledByUser, Is.False);

            lease.Dispose();
        }

        private static long GraceTicks => ToolExecutionSession.CancelledLeaseGraceSeconds * Stopwatch.Frequency;

        private static UnityCliLoopToolRegistry CreateRegistry(InMemoryToolSettingsPort settingsPort, IUnityCliLoopTool[] tools)
        {
            UnityCliLoopToolRegistry registry = new UnityCliLoopToolRegistry(
                settingsPort,
                internalToolNameProvider: null,
                toolDiscovery: null);

            foreach (IUnityCliLoopTool tool in tools)
            {
                registry.RegisterTool(tool);
            }

            return registry;
        }

        private sealed class SessionTestTool : IUnityCliLoopTool
        {
            public SessionTestTool(string toolName)
            {
                ToolName = toolName;
            }

            public string ToolName { get; }

            public ToolParameterSchema ParameterSchema => new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(new SessionTestResponse());
            }
        }

        // The enum currently has only None, so an undefined value is the only way to exercise security-blocked handling.
        [UnityCliLoopTool(RequiredSecuritySetting = (UnityCliLoopSecuritySetting)999)]
        private sealed class SecurityBlockedSessionTestTool : IUnityCliLoopTool
        {
            public string ToolName => "security-blocked-session-test";

            public ToolParameterSchema ParameterSchema => new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(new SessionTestResponse());
            }
        }

        private sealed class InMemoryToolSettingsPort : IToolSettingsPort
        {
            private readonly HashSet<string> _disabledTools = new();

            public bool IsToolEnabled(string toolName)
            {
                return !_disabledTools.Contains(toolName);
            }

            public void SetToolEnabled(string toolName, bool enabled)
            {
                if (enabled)
                {
                    _disabledTools.Remove(toolName);
                    return;
                }

                _disabledTools.Add(toolName);
            }

            public string[] GetDisabledTools()
            {
                string[] disabledTools = new string[_disabledTools.Count];
                _disabledTools.CopyTo(disabledTools);
                return disabledTools;
            }

            public void InvalidateCache()
            {
            }
        }

        private sealed class SessionTestResponse : UnityCliLoopToolResponse
        {
        }
    }
}
